#include <DotNativePlugins.hpp>
#include "SecureStorageService.hpp"
#include <dlfcn.h>
#include <cstdint>
#include <cstring>
#include <memory>
#include <string>
namespace {
using namespace dotnative_secure_storage;

// Secret Service through libsecret's synchronous API (libsecret-1.so.0 over glib). The library is
// loaded on first use, so the plugin builds without libsecret headers and a missing library is
// reported as secure_storage_unavailable rather than failing the app at start. Items use the
// schema "org.dotnative.SecureStorage" with the attributes application and key in the default
// collection: the layout the managed desktop implementation (SystemSecureStorage) uses.
//
// The prototypes below are the stable libsecret and glib ABI with their glib types spelled as
// plain C types (gboolean int, gsize size_t, pointers void*).
struct GError { uint32_t domain; int code; char* message; };
struct GList { void* data; GList* next; GList* prev; };
struct SchemaAttribute { const char* name; int type; };
struct Schema { // SecretSchema
  const char* name; int flags; SchemaAttribute attributes[32];
  int reserved; void *r1, *r2, *r3, *r4, *r5, *r6, *r7;
};
constexpr unsigned kSearchAll = 2, kSearchUnlock = 4, kSearchLoadSecrets = 8; // SecretSearchFlags

struct Api {
  void* (*hash_new)(void*, void*, void*, void*);
  void (*hash_insert)(void*, void*, void*);
  void* (*hash_lookup)(void*, const void*);
  void (*hash_unref)(void*);
  void (*error_free)(GError*);
  void (*list_free_full)(GList*, void*);
  char* (*strdup)(const char*);
  void* str_hash; void* str_equal; void* free_fn; void* object_unref;
  char* (*lookup)(const Schema*, void*, void*, GError**);
  int (*store)(const Schema*, void*, const char*, const char*, const char*, void*, GError**);
  int (*clear)(const Schema*, void*, void*, GError**);
  GList* (*search)(const Schema*, void*, unsigned, void*, GError**);
  void (*password_free)(char*);
  void* (*item_attributes)(void*);
  void* (*item_secret)(void*);
  const char* (*value_get)(void*, size_t*);
  void (*value_unref)(void*);
};

template <class T> void Bind(void* library, const char* name, T& target) {
  target = reinterpret_cast<T>(dlsym(library, name));
  if (!target) throw Unavailable(std::string("Secret Service library is missing ") + name + ".");
}
template <class T> void BindData(void* library, const char* name, T& target) {
  target = reinterpret_cast<T>(dlsym(library, name));
  if (!target) throw Unavailable(std::string("Secret Service library is missing ") + name + ".");
}

const Api& Load() {
  static Api api;
  static std::string failure;
  static bool loaded = [] {
    try {
      void* glib = dlopen("libglib-2.0.so.0", RTLD_NOW | RTLD_GLOBAL);
      void* gobject = dlopen("libgobject-2.0.so.0", RTLD_NOW | RTLD_GLOBAL);
      void* secret = dlopen("libsecret-1.so.0", RTLD_NOW | RTLD_GLOBAL);
      if (!glib || !gobject || !secret)
        throw Unavailable("libsecret-1 is not installed, so the Secret Service cannot be used.");
      Bind(glib, "g_hash_table_new_full", api.hash_new);
      Bind(glib, "g_hash_table_insert", api.hash_insert);
      Bind(glib, "g_hash_table_lookup", api.hash_lookup);
      Bind(glib, "g_hash_table_unref", api.hash_unref);
      Bind(glib, "g_error_free", api.error_free);
      Bind(glib, "g_list_free_full", api.list_free_full);
      Bind(glib, "g_strdup", api.strdup);
      BindData(glib, "g_str_hash", api.str_hash);
      BindData(glib, "g_str_equal", api.str_equal);
      BindData(glib, "g_free", api.free_fn);
      BindData(gobject, "g_object_unref", api.object_unref);
      Bind(secret, "secret_password_lookupv_sync", api.lookup);
      Bind(secret, "secret_password_storev_sync", api.store);
      Bind(secret, "secret_password_clearv_sync", api.clear);
      Bind(secret, "secret_password_searchv_sync", api.search);
      Bind(secret, "secret_password_free", api.password_free);
      Bind(secret, "secret_item_get_attributes", api.item_attributes);
      Bind(secret, "secret_item_get_secret", api.item_secret);
      Bind(secret, "secret_value_get", api.value_get);
      Bind(secret, "secret_value_unref", api.value_unref);
    } catch (const std::exception& error) {
      failure = error.what();
      return false;
    }
    return true;
  }();
  if (!loaded) throw Unavailable(failure);
  return api;
}

const Schema& StorageSchema() {
  static const Schema schema = [] {
    Schema s{};
    s.name = "org.dotnative.SecureStorage";
    s.flags = 0; // SECRET_SCHEMA_NONE
    s.attributes[0] = {"application", 0}; // SECRET_SCHEMA_ATTRIBUTE_STRING
    s.attributes[1] = {"key", 0};
    return s;
  }();
  return schema;
}

// A GHashTable of attribute name to value, freed on scope exit.
class Attributes {
  const Api& api_;
  void* table_;
public:
  Attributes(const Api& api, const std::string& app, const std::string* key) : api_(api) {
    table_ = api.hash_new(api.str_hash, api.str_equal, api.free_fn, api.free_fn);
    api.hash_insert(table_, api.strdup("application"), api.strdup(app.c_str()));
    if (key) api.hash_insert(table_, api.strdup("key"), api.strdup(key->c_str()));
  }
  ~Attributes() { api_.hash_unref(table_); }
  Attributes(const Attributes&) = delete;
  Attributes& operator=(const Attributes&) = delete;
  void* get() const { return table_; }
};

// Throws Unavailable for a set GError (and frees it).
void Check(const Api& api, GError* error, const char* operation) {
  if (!error) return;
  std::string message = error->message ? error->message : "unknown Secret Service error";
  api.error_free(error);
  throw Unavailable(std::string(operation) + " failed: " + message + ".");
}

class SecretServiceBackend final : public Backend {
public:
  std::optional<std::string> Read(const std::string& app, const std::string& key) override {
    const Api& api = Load();
    Attributes attributes(api, app, &key);
    GError* error = nullptr;
    char* secret = api.lookup(&StorageSchema(), attributes.get(), nullptr, &error);
    Check(api, error, "Secret Service read");
    if (!secret) return std::nullopt;
    std::string value = secret;
    api.password_free(secret);
    return value;
  }
  void Write(const std::string& app, const std::string& key, const std::string& value) override {
    if (value.find('\0') != std::string::npos)
      throw InvalidArgument("Secret cannot contain NUL on the Linux Secret Service API.");
    const Api& api = Load();
    Attributes attributes(api, app, &key);
    GError* error = nullptr;
    int ok = api.store(&StorageSchema(), attributes.get(), "default", "DotNative secret",
                       value.c_str(), nullptr, &error);
    Check(api, error, "Secret Service write");
    if (!ok) throw Unavailable("Secret Service write failed; secret was not stored.");
  }
  void Delete(const std::string& app, const std::string& key) override {
    const Api& api = Load();
    Attributes attributes(api, app, &key);
    GError* error = nullptr;
    int removed = api.clear(&StorageSchema(), attributes.get(), nullptr, &error);
    Check(api, error, "Secret Service delete");
    if (removed) return;
    // Nothing was removed: either the item never existed or the store refused to delete it.
    char* remaining = api.lookup(&StorageSchema(), attributes.get(), nullptr, &error);
    Check(api, error, "Secret Service delete verification");
    if (remaining) {
      api.password_free(remaining);
      throw Unavailable("Secret Service could not delete the matching secret.");
    }
  }
  std::map<std::string, std::string> ReadAll(const std::string& app) override {
    const Api& api = Load();
    Attributes attributes(api, app, nullptr);
    GError* error = nullptr;
    GList* list = api.search(&StorageSchema(), attributes.get(),
                             kSearchAll | kSearchUnlock | kSearchLoadSecrets, nullptr, &error);
    Check(api, error, "Secret Service enumerate");
    std::map<std::string, std::string> output;
    try {
      for (GList* node = list; node; node = node->next) {
        void* itemAttributes = api.item_attributes(node->data);
        void* secret = api.item_secret(node->data);
        const char* key = itemAttributes ? static_cast<const char*>(api.hash_lookup(itemAttributes, "key")) : nullptr;
        if (key && secret) {
          size_t length = 0;
          const char* bytes = api.value_get(secret, &length);
          std::string value(bytes ? bytes : "", bytes ? length : 0);
          output[key] = std::move(value);
        }
        if (secret) api.value_unref(secret);
        if (itemAttributes) api.hash_unref(itemAttributes);
      }
    } catch (...) {
      if (list) api.list_free_full(list, api.object_unref);
      throw;
    }
    if (list) api.list_free_full(list, api.object_unref);
    for (const auto& item : output)
      if (!ValidUtf8(item.second))
        throw Unavailable("Secret Service returned a secret that is not valid UTF-8.");
    return output;
  }
  void DeleteAll(const std::string& app) override {
    for (const auto& item : ReadAll(app)) Delete(app, item.first);
  }
};
}
void SecureStoragePlugin(const dotnative::PluginRegistrar& registrar) {
  Register(registrar, std::make_shared<SecretServiceBackend>());
}
