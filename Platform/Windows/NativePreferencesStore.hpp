#pragma once
// JSON preference store behind the generated PreferencesApi (desktop: Windows and Linux).
//   Windows: %LOCALAPPDATA%\<application>\preferences.json
//   Linux:   $XDG_CONFIG_HOME/<application>/preferences.json (default ~/.config)
// The file is one JSON object. Strings, booleans, numbers and string arrays are the supported
// values; every other entry is kept verbatim. Integers are written without a fraction and
// doubles always with one, so the stored type survives a round trip. Writes replace the file
// atomically under an exclusive lock (<file>.lock), shared with the managed FilePreferences.
// Platform/Windows and Platform/Linux hold identical copies of this file.
#include <DotNativeContracts.hpp>

#include <cctype>
#include <cerrno>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <iterator>
#include <map>
#include <mutex>
#include <optional>
#include <string>
#include <vector>

#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#else
#include <fcntl.h>
#include <sys/file.h>
#include <sys/stat.h>
#include <unistd.h>
#endif

namespace dotnative_preferences {

constexpr size_t kMaxFile = 4u * 1024u * 1024u;

[[noreturn]] inline void Fail(const char *code, const char *message) {
  throw dotnative::ChannelError(code, message);
}

inline bool ValidNamespace(const std::string &value) {
  if (value.empty() || value.size() > 128 || value == "." || value == "..")
    return false;
  for (unsigned char c : value)
    if (!std::isalnum(c) && c != '.' && c != '-' && c != '_')
      return false;
  return true;
}

inline std::string ProcessName() {
#ifdef _WIN32
  wchar_t buffer[MAX_PATH];
  const DWORD n = GetModuleFileNameW(nullptr, buffer, MAX_PATH);
  if (n == 0 || n >= MAX_PATH)
    return {};
  return std::filesystem::path(std::wstring(buffer, n)).stem().string();
#else
  std::error_code ec;
  auto exe = std::filesystem::read_symlink("/proc/self/exe", ec);
  if (!ec)
    return exe.filename().string();
#if defined(__APPLE__) || defined(__FreeBSD__)
  if (const char *name = getprogname())
    return name;
#endif
  return {};
#endif
}

inline std::filesystem::path BaseDirectory() {
#ifdef _WIN32
  for (const wchar_t *name : {L"LOCALAPPDATA", L"USERPROFILE"}) {
    wchar_t buffer[MAX_PATH];
    const DWORD n = GetEnvironmentVariableW(name, buffer, MAX_PATH);
    if (n > 0 && n < MAX_PATH)
      return name[0] == L'L' ? std::filesystem::path(std::wstring(buffer, n))
                             : std::filesystem::path(std::wstring(buffer, n)) / L"AppData" / L"Local";
  }
#else
  if (const char *xdg = std::getenv("XDG_CONFIG_HOME");
      xdg && *xdg && std::filesystem::path(xdg).is_absolute())
    return xdg;
  if (const char *home = std::getenv("HOME"); home && *home)
    return std::filesystem::path(home) / ".config";
#endif
  Fail("preferences_failed", "Application data directory is unavailable");
}

// --- minimal JSON ---------------------------------------------------------------------------

inline void AppendUtf8(std::string &out, uint32_t cp) {
  if (cp < 0x80)
    out += char(cp);
  else if (cp < 0x800) {
    out += char(0xc0 | (cp >> 6));
    out += char(0x80 | (cp & 63));
  } else if (cp < 0x10000) {
    out += char(0xe0 | (cp >> 12));
    out += char(0x80 | ((cp >> 6) & 63));
    out += char(0x80 | (cp & 63));
  } else {
    out += char(0xf0 | (cp >> 18));
    out += char(0x80 | ((cp >> 12) & 63));
    out += char(0x80 | ((cp >> 6) & 63));
    out += char(0x80 | (cp & 63));
  }
}

[[noreturn]] inline void Corrupt() {
  Fail("invalid_value", "Invalid preference value");
}

class Cursor {
  const std::string &s_;
  size_t i_ = 0;

public:
  explicit Cursor(const std::string &s, size_t start = 0) : s_(s), i_(start) {}
  size_t Position() const { return i_; }
  void Space() {
    while (i_ < s_.size() &&
           (s_[i_] == ' ' || s_[i_] == '\t' || s_[i_] == '\n' || s_[i_] == '\r'))
      ++i_;
  }
  bool Done() const { return i_ >= s_.size(); }
  char Peek() const { return i_ < s_.size() ? s_[i_] : '\0'; }
  void Expect(char c) {
    Space();
    if (Peek() != c)
      Corrupt();
    ++i_;
  }
  uint32_t Hex4() {
    if (i_ + 4 > s_.size())
      Corrupt();
    uint32_t v = 0;
    for (int k = 0; k < 4; ++k) {
      const char c = s_[i_++];
      v <<= 4;
      if (c >= '0' && c <= '9')
        v |= uint32_t(c - '0');
      else if (c >= 'a' && c <= 'f')
        v |= uint32_t(c - 'a' + 10);
      else if (c >= 'A' && c <= 'F')
        v |= uint32_t(c - 'A' + 10);
      else
        Corrupt();
    }
    return v;
  }
  std::string String() {
    Space();
    if (Peek() != '"')
      Corrupt();
    ++i_;
    std::string out;
    while (true) {
      if (i_ >= s_.size())
        Corrupt();
      const unsigned char c = static_cast<unsigned char>(s_[i_++]);
      if (c == '"')
        return out;
      if (c < 0x20)
        Corrupt();
      if (c != '\\') {
        out += char(c);
        continue;
      }
      if (i_ >= s_.size())
        Corrupt();
      switch (s_[i_++]) {
      case '"': out += '"'; break;
      case '\\': out += '\\'; break;
      case '/': out += '/'; break;
      case 'b': out += '\b'; break;
      case 'f': out += '\f'; break;
      case 'n': out += '\n'; break;
      case 'r': out += '\r'; break;
      case 't': out += '\t'; break;
      case 'u': {
        uint32_t cp = Hex4();
        if (cp >= 0xd800 && cp <= 0xdbff) {
          if (i_ + 2 > s_.size() || s_[i_] != '\\' || s_[i_ + 1] != 'u')
            Corrupt();
          i_ += 2;
          const uint32_t low = Hex4();
          if (low < 0xdc00 || low > 0xdfff)
            Corrupt();
          cp = 0x10000 + ((cp - 0xd800) << 10) + (low - 0xdc00);
        } else if (cp >= 0xdc00 && cp <= 0xdfff) {
          Corrupt();
        }
        AppendUtf8(out, cp);
        break;
      }
      default: Corrupt();
      }
    }
  }
  // Returns the raw text of one JSON value and advances past it.
  std::string Raw(int depth = 0) {
    if (depth > 64)
      Corrupt();
    Space();
    const size_t start = i_;
    const char c = Peek();
    if (c == '"') {
      String();
    } else if (c == '{' || c == '[') {
      const char close = c == '{' ? '}' : ']';
      ++i_;
      Space();
      if (Peek() == close) {
        ++i_;
      } else {
        while (true) {
          if (c == '{') {
            String();
            Expect(':');
          }
          Raw(depth + 1);
          Space();
          if (Peek() == ',') {
            ++i_;
            continue;
          }
          if (Peek() != close)
            Corrupt();
          ++i_;
          break;
        }
      }
    } else {
      while (i_ < s_.size() && (std::isalnum(static_cast<unsigned char>(s_[i_])) ||
                                s_[i_] == '+' || s_[i_] == '-' || s_[i_] == '.'))
        ++i_;
      if (i_ == start)
        Corrupt();
    }
    return s_.substr(start, i_ - start);
  }
};

inline std::string Quote(const std::string &value) {
  std::string out = "\"";
  for (unsigned char c : value) {
    switch (c) {
    case '"': out += "\\\""; break;
    case '\\': out += "\\\\"; break;
    case '\n': out += "\\n"; break;
    case '\r': out += "\\r"; break;
    case '\t': out += "\\t"; break;
    default:
      if (c < 0x20) {
        char buffer[8];
        std::snprintf(buffer, sizeof buffer, "\\u%04x", c);
        out += buffer;
      } else {
        out += char(c);
      }
    }
  }
  return out + '"';
}

// --- typed values ---------------------------------------------------------------------------

enum class Kind { String, Bool, Integer, Double, List, Other };

inline Kind KindOf(const std::string &raw) {
  if (raw.empty())
    return Kind::Other;
  if (raw[0] == '"')
    return Kind::String;
  if (raw[0] == '[')
    return Kind::List;
  if (raw == "true" || raw == "false")
    return Kind::Bool;
  if (raw[0] == '-' || (raw[0] >= '0' && raw[0] <= '9')) {
    if (raw.find_first_of(".eE") != std::string::npos)
      return Kind::Double;
    errno = 0;
    char *end = nullptr;
    std::strtoll(raw.c_str(), &end, 10);
    return errno == ERANGE ? Kind::Double : Kind::Integer;
  }
  return Kind::Other;
}

[[noreturn]] inline void Mismatch() {
  throw DotNative::Preferences::PreferenceTypeMismatchException("Preference type mismatch");
}

inline void Require(const std::string &raw, Kind expected) {
  const Kind kind = KindOf(raw);
  if (kind == Kind::Other)
    Corrupt();
  // A whole-number double is written by the managed FilePreferences without a fraction.
  if (kind != expected && !(expected == Kind::Double && kind == Kind::Integer))
    Mismatch();
}

inline std::string EncodeDouble(double value) {
  if (!std::isfinite(value))
    Fail("invalid_value", "Unsupported preference type");
  char buffer[40];
  std::snprintf(buffer, sizeof buffer, "%.17g", value);
  std::string text = buffer;
  if (text.find_first_of(".eE") == std::string::npos)
    text += ".0";
  return text;
}

// --- storage --------------------------------------------------------------------------------

using Entries = std::map<std::string, std::string>;

class Store {
  std::filesystem::path directory_;
  std::filesystem::path file_;
  std::mutex &gate() const {
    static std::mutex mutex;
    return mutex;
  }

public:
  explicit Store(const std::string &application) {
    if (!ValidNamespace(application))
      Fail("invalid_arguments", "Invalid preference namespace");
    directory_ = BaseDirectory() / application;
    file_ = directory_ / "preferences.json";
  }

  // Runs `work` on a consistent snapshot of the entries.
  template <class F> auto Read(F &&work) {
    std::lock_guard<std::mutex> guard(gate());
    std::error_code ec;
    if (!std::filesystem::exists(file_, ec)) {
      Entries empty;
      return work(empty);
    }
    FileLock lock(directory_ / "preferences.json.lock");
    Entries entries = Load();
    return work(entries);
  }

  // Runs `work` on the entries and replaces the file with the result, atomically.
  template <class F> void Write(F &&work) {
    std::lock_guard<std::mutex> guard(gate());
    std::error_code ec;
    std::filesystem::create_directories(directory_, ec);
    if (ec)
      Fail("preferences_failed", "Could not create the preference directory");
    FileLock lock(directory_ / "preferences.json.lock");
    Entries entries = Load();
    work(entries);
    Save(entries);
  }

  Entries Load() const {
    std::error_code ec;
    if (!std::filesystem::exists(file_, ec))
      return {};
    const auto size = std::filesystem::file_size(file_, ec);
    if (ec)
      Fail("preferences_failed", "Could not read preferences");
    if (size > kMaxFile)
      Fail("invalid_value", "Preference file exceeds 4 MiB");
    std::ifstream in(file_, std::ios::binary);
    std::string text((std::istreambuf_iterator<char>(in)), std::istreambuf_iterator<char>());
    if (!in.eof() && in.fail())
      Fail("preferences_failed", "Could not read preferences");
    Cursor cursor(text);
    cursor.Expect('{');
    Entries entries;
    cursor.Space();
    if (cursor.Peek() == '}') {
      cursor.Expect('}');
    } else {
      while (true) {
        std::string key = cursor.String();
        cursor.Expect(':');
        std::string raw = cursor.Raw();
        if (!entries.emplace(std::move(key), std::move(raw)).second)
          Fail("invalid_value", "Duplicate preference key");
        cursor.Space();
        if (cursor.Peek() == ',') {
          cursor.Expect(',');
          continue;
        }
        cursor.Expect('}');
        break;
      }
    }
    cursor.Space();
    if (!cursor.Done())
      Corrupt();
    return entries;
  }

  void Save(const Entries &entries) const {
    std::string text = "{";
    bool first = true;
    for (const auto &[key, raw] : entries) {
      if (!first)
        text += ',';
      first = false;
      text += Quote(key) + ':' + raw;
    }
    text += '}';
    if (text.size() > kMaxFile)
      Fail("invalid_value", "Preferences exceed 4 MiB");
    WriteAtomically(text);
  }

private:
  class FileLock {
#ifdef _WIN32
    HANDLE handle_ = INVALID_HANDLE_VALUE;
#else
    int fd_ = -1;
#endif
  public:
    explicit FileLock(const std::filesystem::path &path) {
#ifdef _WIN32
      // Share mode none is the exclusive lock; the OS releases it if the process dies.
      for (int attempt = 0; attempt < 400; ++attempt) {
        handle_ = CreateFileW(path.c_str(), GENERIC_READ | GENERIC_WRITE, 0, nullptr,
                              OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (handle_ != INVALID_HANDLE_VALUE)
          return;
        const DWORD error = GetLastError();
        if (error != ERROR_SHARING_VIOLATION && error != ERROR_LOCK_VIOLATION)
          break;
        Sleep(25);
      }
      Fail("preferences_failed", "Could not lock the preference file");
#else
      fd_ = ::open(path.c_str(), O_RDWR | O_CREAT | O_CLOEXEC, 0600);
      if (fd_ < 0 || ::flock(fd_, LOCK_EX) != 0) {
        if (fd_ >= 0)
          ::close(fd_);
        Fail("preferences_failed", "Could not lock the preference file");
      }
#endif
    }
    FileLock(const FileLock &) = delete;
    FileLock &operator=(const FileLock &) = delete;
    ~FileLock() {
#ifdef _WIN32
      if (handle_ != INVALID_HANDLE_VALUE)
        CloseHandle(handle_);
#else
      if (fd_ >= 0)
        ::close(fd_);
#endif
    }
  };

  void WriteAtomically(const std::string &text) const {
    auto temporary = file_;
    temporary += ".tmp";
#ifdef _WIN32
    HANDLE out = CreateFileW(temporary.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS,
                             FILE_ATTRIBUTE_NORMAL, nullptr);
    if (out == INVALID_HANDLE_VALUE)
      Fail("preferences_failed", "Could not persist preferences");
    DWORD written = 0;
    const bool ok = WriteFile(out, text.data(), DWORD(text.size()), &written, nullptr) &&
                    written == text.size() && FlushFileBuffers(out);
    CloseHandle(out);
    if (!ok || !MoveFileExW(temporary.c_str(), file_.c_str(),
                            MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH)) {
      DeleteFileW(temporary.c_str());
      Fail("preferences_failed", "Could not persist preferences");
    }
#else
    const int fd = ::open(temporary.c_str(), O_WRONLY | O_CREAT | O_TRUNC | O_CLOEXEC, 0600);
    if (fd < 0)
      Fail("preferences_failed", "Could not persist preferences");
    size_t offset = 0;
    bool ok = true;
    while (ok && offset < text.size()) {
      const ssize_t n = ::write(fd, text.data() + offset, text.size() - offset);
      if (n < 0 && errno == EINTR)
        continue;
      ok = n > 0;
      if (ok)
        offset += size_t(n);
    }
    ok = ok && ::fsync(fd) == 0;
    ::close(fd);
    if (!ok || ::rename(temporary.c_str(), file_.c_str()) != 0) {
      ::unlink(temporary.c_str());
      Fail("preferences_failed", "Could not persist preferences");
    }
#endif
  }
};

inline std::string ResolveNamespace(const std::optional<std::string> &applicationId) {
  if (applicationId && !applicationId->empty())
    return *applicationId;
  return ProcessName();
}

} // namespace dotnative_preferences
