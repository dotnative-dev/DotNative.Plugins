#include <DotNativePlugins.hpp>

#include "DotNative.Preferences.Contracts.g.hpp"
#include "NativePreferencesStore.hpp"

#include <memory>
#include <string>

namespace {
using namespace dotnative_preferences;

// Implements the generated PreferencesApi (DotNative.Preferences.Contracts.g.hpp, generated from
// PreferencesContract.cs). Reads are synchronous lookups; writes replace the file atomically
// (NativePreferencesStore.hpp) and complete before returning.
class Preferences final : public DotNative::Preferences::PreferencesApi {
  static std::string Key(const std::string &key) {
    if (key.empty() || key.size() > 1024 || key.find('\0') != std::string::npos ||
        key.find_first_not_of(" \t\n\r") == std::string::npos)
      Fail("invalid_arguments", "Invalid preference key");
    return key;
  }

  static Store Open(const std::optional<std::string> &applicationId) {
    return Store(ResolveNamespace(applicationId));
  }

  template <class T, class Decode>
  static std::optional<T> Get(const std::string &key, const std::optional<std::string> &applicationId,
                              Kind kind, Decode decode) {
    auto store = Open(applicationId);
    const std::string name = Key(key);
    return store.Read([&](Entries &entries) -> std::optional<T> {
      auto it = entries.find(name);
      if (it == entries.end())
        return std::nullopt;
      Require(it->second, kind);
      return decode(it->second);
    });
  }

  static void Set(const std::string &key, const std::optional<std::string> &applicationId,
                  const dotnative::Completer<void> &result, std::string raw) {
    try {
      auto store = Open(applicationId);
      const std::string name = Key(key);
      store.Write([&](Entries &entries) { entries[name] = std::move(raw); });
      result.Success();
    } catch (...) {
      result.Failure(std::current_exception());
    }
  }

public:
  std::optional<std::string> getString(const std::string &key,
                                       const std::optional<std::string> &applicationId) override {
    return Get<std::string>(key, applicationId, Kind::String, [](const std::string &raw) {
      Cursor cursor(raw);
      return cursor.String();
    });
  }

  std::optional<bool> getBool(const std::string &key,
                              const std::optional<std::string> &applicationId) override {
    return Get<bool>(key, applicationId, Kind::Bool,
                     [](const std::string &raw) { return raw == "true"; });
  }

  std::optional<int64_t> getInteger(const std::string &key,
                                    const std::optional<std::string> &applicationId) override {
    return Get<int64_t>(key, applicationId, Kind::Integer, [](const std::string &raw) {
      return int64_t(std::strtoll(raw.c_str(), nullptr, 10));
    });
  }

  std::optional<double> getDouble(const std::string &key,
                                  const std::optional<std::string> &applicationId) override {
    return Get<double>(key, applicationId, Kind::Double, [](const std::string &raw) {
      return std::strtod(raw.c_str(), nullptr);
    });
  }

  std::optional<std::vector<std::string>>
  getStringList(const std::string &key, const std::optional<std::string> &applicationId) override {
    return Get<std::vector<std::string>>(key, applicationId, Kind::List, [](const std::string &raw) {
      Cursor cursor(raw);
      cursor.Expect('[');
      std::vector<std::string> items;
      cursor.Space();
      if (cursor.Peek() == ']')
        return items;
      while (true) {
        items.push_back(cursor.String());
        cursor.Space();
        if (cursor.Peek() == ',') {
          cursor.Expect(',');
          continue;
        }
        cursor.Expect(']');
        return items;
      }
    });
  }

  bool contains(const std::string &key, const std::optional<std::string> &applicationId) override {
    auto store = Open(applicationId);
    const std::string name = Key(key);
    return store.Read([&](Entries &entries) { return entries.count(name) > 0; });
  }

  void setString(const std::string &key, const std::string &value,
                 const std::optional<std::string> &applicationId,
                 dotnative::Completer<void> result) override {
    Set(key, applicationId, result, Quote(value));
  }

  void setBool(const std::string &key, bool value, const std::optional<std::string> &applicationId,
               dotnative::Completer<void> result) override {
    Set(key, applicationId, result, value ? "true" : "false");
  }

  void setInteger(const std::string &key, int64_t value,
                  const std::optional<std::string> &applicationId,
                  dotnative::Completer<void> result) override {
    Set(key, applicationId, result, std::to_string(value));
  }

  void setDouble(const std::string &key, double value,
                 const std::optional<std::string> &applicationId,
                 dotnative::Completer<void> result) override {
    try {
      Set(key, applicationId, result, EncodeDouble(value));
    } catch (...) {
      result.Failure(std::current_exception());
    }
  }

  void setStringList(const std::string &key, const std::vector<std::string> &value,
                     const std::optional<std::string> &applicationId,
                     dotnative::Completer<void> result) override {
    std::string raw = "[";
    for (size_t i = 0; i < value.size(); ++i)
      raw += (i ? "," : "") + Quote(value[i]);
    Set(key, applicationId, result, raw + "]");
  }

  void remove(const std::string &key, const std::optional<std::string> &applicationId,
              dotnative::Completer<void> result) override {
    try {
      auto store = Open(applicationId);
      const std::string name = Key(key);
      store.Write([&](Entries &entries) { entries.erase(name); });
      result.Success();
    } catch (...) {
      result.Failure(std::current_exception());
    }
  }

  void clear(const std::optional<std::string> &applicationId,
             dotnative::Completer<void> result) override {
    try {
      auto store = Open(applicationId);
      store.Write([](Entries &entries) { entries.clear(); });
      result.Success();
    } catch (...) {
      result.Failure(std::current_exception());
    }
  }
};
} // namespace

void PreferencesPlugin(const dotnative::PluginRegistrar &registrar) {
  static auto implementation = std::make_shared<Preferences>();
  DotNative::Preferences::RegisterPreferencesApi(registrar, implementation);
}
