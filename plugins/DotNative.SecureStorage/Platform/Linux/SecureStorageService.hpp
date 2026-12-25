// Shared by Platform/Windows and Platform/Linux (the two files are identical): the generated
// SecureStorageApi on top of a small synchronous Backend. Validation and error mapping live
// here; the Backend talks to the OS credential store.
#pragma once
#include "DotNative.SecureStorage.Contracts.g.hpp"
#include <condition_variable>
#include <deque>
#include <functional>
#include <map>
#include <memory>
#include <mutex>
#include <optional>
#include <stdexcept>
#include <string>
#include <thread>

namespace dotnative_secure_storage {

// A request the backend refuses (replied as invalid_argument).
struct InvalidArgument : std::runtime_error { using std::runtime_error::runtime_error; };
// The protected store is not reachable or failed (replied as secure_storage_unavailable).
struct Unavailable : std::runtime_error { using std::runtime_error::runtime_error; };

class Backend {
public:
  virtual ~Backend() = default;
  virtual std::optional<std::string> Read(const std::string &app, const std::string &key) = 0;
  virtual void Write(const std::string &app, const std::string &key, const std::string &value) = 0;
  virtual void Delete(const std::string &app, const std::string &key) = 0;
  virtual std::map<std::string, std::string> ReadAll(const std::string &app) = 0;
  virtual void DeleteAll(const std::string &app) = 0;
};

// True when the bytes are strictly valid UTF-8 (no overlongs, surrogates or values above U+10FFFF).
inline bool ValidUtf8(const std::string &text) {
  const auto *p = reinterpret_cast<const unsigned char *>(text.data());
  const size_t n = text.size();
  size_t i = 0;
  while (i < n) {
    const unsigned c = p[i];
    if (c < 0x80) { ++i; continue; }
    size_t extra;
    if (c >= 0xC2 && c <= 0xDF) extra = 1;
    else if (c >= 0xE0 && c <= 0xEF) extra = 2;
    else if (c >= 0xF0 && c <= 0xF4) extra = 3;
    else return false;
    if (extra >= n - i) return false;
    unsigned cp = c & (0x3Fu >> extra);
    for (size_t k = 1; k <= extra; ++k) {
      if ((p[i + k] & 0xC0) != 0x80) return false;
      cp = (cp << 6) | (p[i + k] & 0x3Fu);
    }
    if ((extra == 2 && cp < 0x800) || (extra == 3 && cp < 0x10000) || cp > 0x10FFFF ||
        (cp >= 0xD800 && cp <= 0xDFFF))
      return false;
    i += extra + 1;
  }
  return true;
}

// Length in UTF-16 code units, the unit the managed API and the other platforms limit.
inline size_t Utf16Length(const std::string &text) {
  size_t units = 0;
  for (unsigned char c : text) {
    if ((c & 0xC0) == 0x80) continue;
    units += c >= 0xF0 ? 2 : 1;
  }
  return units;
}

// One worker thread serializes the (possibly blocking) store calls and keeps them off the UI thread.
class Worker {
  struct Shared {
    std::mutex mutex;
    std::condition_variable wake;
    std::deque<std::function<void()>> jobs;
    bool started = false;
  };
  std::shared_ptr<Shared> shared_ = std::make_shared<Shared>();

public:
  void Post(std::function<void()> job) {
    auto shared = shared_;
    std::lock_guard<std::mutex> lock(shared->mutex);
    shared->jobs.push_back(std::move(job));
    if (!shared->started) {
      shared->started = true;
      // Detached: a call blocked in the OS store must not hold up process exit.
      std::thread([shared] {
        for (;;) {
          std::function<void()> next;
          {
            std::unique_lock<std::mutex> lock(shared->mutex);
            shared->wake.wait(lock, [&] { return !shared->jobs.empty(); });
            next = std::move(shared->jobs.front());
            shared->jobs.pop_front();
          }
          try { next(); } catch (...) {}
        }
      }).detach();
    }
    shared->wake.notify_one();
  }
};

class Service final : public DotNative::SecureStorage::SecureStorageApi {
  std::shared_ptr<Backend> backend_;
  std::shared_ptr<Worker> worker_ = std::make_shared<Worker>();

  // Application ID rules of the contract: 1 to 128 ASCII letters, digits, '.', '-' or '_', not "." or "..".
  static std::string Namespace(const std::optional<std::string> &id) {
    if (!id || id->empty() || id->size() > 128 || *id == "." || *id == "..")
      throw InvalidArgument("Invalid application identifier");
    for (unsigned char c : *id)
      if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '_'))
        throw InvalidArgument("Invalid application identifier");
    return *id;
  }
  static void CheckKey(const std::string &key) {
    bool blank = true;
    for (unsigned char c : key)
      if (!(c == ' ' || (c >= '\t' && c <= '\r'))) { blank = false; break; }
    if (blank || Utf16Length(key) > 1024 || key.find('\0') != std::string::npos)
      throw InvalidArgument("Invalid secure-storage key");
  }

  // Validates on the calling thread, runs `work` on the worker thread and completes `result` from there.
  template <class T, class Work>
  void Run(dotnative::Completer<T> result, const std::optional<std::string> &applicationId,
           const std::string *key, Work work) {
    std::string app;
    try {
      app = Namespace(applicationId);
      if (key) CheckKey(*key);
    } catch (const InvalidArgument &error) {
      result.Failure("invalid_argument", error.what());
      return;
    }
    auto backend = backend_;
    worker_->Post([backend, result, app, work]() mutable {
      // A call cancelled before it was dispatched never reaches the store.
      if (result.IsCancelled()) return;
      try {
        if constexpr (std::is_void_v<T>) {
          work(*backend, app);
          result.Success();
        } else {
          result.Success(work(*backend, app));
        }
      } catch (const InvalidArgument &error) {
        result.Failure("invalid_argument", error.what());
      } catch (const std::exception &error) {
        result.Failure("secure_storage_unavailable",
                       std::string(error.what()) + " No plaintext fallback was used.");
      }
    });
  }

public:
  explicit Service(std::shared_ptr<Backend> backend) : backend_(std::move(backend)) {}

  void read(const std::string &key, const std::optional<std::string> &applicationId,
            dotnative::Completer<std::optional<std::string>> result) override {
    Run<std::optional<std::string>>(result, applicationId, &key,
        [key](Backend &b, const std::string &app) { return b.Read(app, key); });
  }
  void write(const std::string &key, const std::string &value,
             const std::optional<std::string> &applicationId,
             dotnative::Completer<void> result) override {
    if (Utf16Length(value) > 4u * 1024 * 1024) {
      result.Failure("invalid_argument", "Invalid secure-storage value");
      return;
    }
    Run<void>(result, applicationId, &key,
        [key, value](Backend &b, const std::string &app) { b.Write(app, key, value); });
  }
  void delete_(const std::string &key, const std::optional<std::string> &applicationId,
               dotnative::Completer<void> result) override {
    Run<void>(result, applicationId, &key,
        [key](Backend &b, const std::string &app) { b.Delete(app, key); });
  }
  void readAll(const std::optional<std::string> &applicationId,
               dotnative::Completer<std::map<std::string, std::string>> result) override {
    Run<std::map<std::string, std::string>>(result, applicationId, nullptr,
        [](Backend &b, const std::string &app) { return b.ReadAll(app); });
  }
  void deleteAll(const std::optional<std::string> &applicationId,
                 dotnative::Completer<void> result) override {
    Run<void>(result, applicationId, nullptr,
        [](Backend &b, const std::string &app) { b.DeleteAll(app); });
  }
};

inline void Register(const dotnative::PluginRegistrar &registrar, std::shared_ptr<Backend> backend) {
  DotNative::SecureStorage::RegisterSecureStorageApi(registrar, std::make_shared<Service>(std::move(backend)));
}

} // namespace dotnative_secure_storage
