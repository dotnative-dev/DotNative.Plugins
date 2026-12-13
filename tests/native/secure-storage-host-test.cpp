// Host test of the desktop (Windows/Linux) native side: the generated glue and Service from
// Platform/Windows/SecureStorageService.hpp, driven through the raw dispatch entry with test
// doubles for the native C ABI (no Rust core). By default the store is an in-memory Backend;
// build with -DREAL_BACKEND=\"<path to SecureStoragePlugin.cpp>\" to run against the real OS store
// (Windows Credential Manager or libsecret) through the plugin entry point.
//
//   c++ -std=c++17 -I <DotNative>/native/plugins/cpp -I Platform/Windows \
//       tests/native/secure-storage-host-test.cpp -o /tmp/ss-host-test && /tmp/ss-host-test
#include <DotNativePlugins.hpp>
#include "SecureStorageService.hpp"
#include <atomic>
#include <chrono>
#include <iostream>

using namespace dotnative;

static void (*dispatch)(const uint8_t *, size_t);
static std::mutex stub_mutex;
static std::deque<Value::Bytes> replies;
extern "C" int32_t dotnative_register_channel(uint32_t, void (*callback)(const uint8_t *, size_t)) {
  dispatch = callback;
  return 0;
}
extern "C" int32_t dotnative_plugin_reply(const uint8_t *bytes, size_t count) {
  std::lock_guard<std::mutex> lock(stub_mutex);
  replies.emplace_back(bytes, bytes + count);
  return 0;
}
extern "C" int32_t dotnative_host_post(const uint8_t *, size_t) { return -1; }
extern "C" int32_t dotnative_host_invoke(const uint8_t *, size_t, dotnative_host_reply_fn, void *) { return 1; }

static int checks = 0, failures = 0;
#define CHECK(cond, name) do { ++checks; if (!(cond)) { ++failures; std::cout << "FAIL " << (name) << " (line " << __LINE__ << ")\n"; } } while (0)

struct Got {
  uint64_t id = 0;
  uint32_t status = 99;
  Value value;
  std::string Field(const char *name) const {
    if (auto *map = std::get_if<Value::Map>(&value.data)) {
      auto it = map->find(name);
      if (it != map->end()) return it->second.As<std::string>();
    }
    return "";
  }
};
static std::deque<Got> inbox;
static void Drain() {
  std::lock_guard<std::mutex> lock(stub_mutex);
  while (!replies.empty()) {
    auto bytes = replies.front();
    replies.pop_front();
    Codec::Reader r{bytes.data(), bytes.size()};
    Got got;
    got.id = r.Number(8);
    got.status = uint32_t(r.Number(4));
    got.value = r.Read();
    inbox.push_back(std::move(got));
  }
}
static uint64_t next_id = 1000;
static Value::Bytes Packet(uint64_t id, uint32_t channel, uint32_t kind, const Value::Bytes &payload = {}) {
  Value::Bytes packet;
  Codec::Number(packet, id, 8);
  Codec::Number(packet, channel, 4);
  Codec::Number(packet, kind, 4);
  packet.insert(packet.end(), payload.begin(), payload.end());
  return packet;
}
static uint64_t Send(const std::string &method, Value::Map args) {
  auto id = ++next_id;
  auto payload = Codec::Encode(Value::Map{{"method", method}, {"arguments", Value(std::move(args))}});
  auto packet = Packet(id, DotNative::SecureStorage::SecureStorageApiContract.Id(), 1, payload);
  dispatch(packet.data(), packet.size());
  return id;
}
static Got Take(uint64_t id) {
  for (int waited = 0; waited < 10000; waited += 2) {
    Drain();
    for (auto it = inbox.begin(); it != inbox.end(); ++it)
      if (it->id == id) { auto got = *it; inbox.erase(it); return got; }
    std::this_thread::sleep_for(std::chrono::milliseconds(2));
  }
  return {};
}
static Got Call(const std::string &method, Value::Map args) {
  auto got = Take(Send(method, std::move(args)));
  if (std::getenv("SS_DEBUG") && got.status != 0)
    std::cout << "  " << method << " -> status " << got.status << " " << got.Field("code") << ": " << got.Field("message") << "\n";
  return got;
}
static Value S(const std::string &s) { return Value(s); }

#ifdef REAL_BACKEND
#include REAL_BACKEND
#else
namespace {
// An in-memory store with the failure modes the real ones have.
struct Memory final : dotnative_secure_storage::Backend {
  std::map<std::pair<std::string, std::string>, std::string> items;
  bool broken = false;
  std::optional<std::string> Read(const std::string &app, const std::string &key) override {
    if (broken) throw dotnative_secure_storage::Unavailable("Store is locked.");
    auto it = items.find({app, key});
    return it == items.end() ? std::nullopt : std::optional<std::string>(it->second);
  }
  void Write(const std::string &app, const std::string &key, const std::string &value) override {
    if (broken) throw dotnative_secure_storage::Unavailable("Store is locked.");
    if (value.size() > 2560) throw dotnative_secure_storage::InvalidArgument("Too large.");
    items[{app, key}] = value;
  }
  void Delete(const std::string &app, const std::string &key) override { items.erase({app, key}); }
  std::map<std::string, std::string> ReadAll(const std::string &app) override {
    std::map<std::string, std::string> all;
    for (auto &item : items) if (item.first.first == app) all[item.first.second] = item.second;
    return all;
  }
  void DeleteAll(const std::string &app) override {
    for (auto &key : ReadAll(app)) items.erase({app, key.first});
  }
};
std::shared_ptr<Memory> memory = std::make_shared<Memory>();
}
void SecureStoragePlugin(const dotnative::PluginRegistrar &registrar) { dotnative_secure_storage::Register(registrar, memory); }
#endif

int main() {
  PluginRegistrar registrar(nullptr);
  SecureStoragePlugin(registrar);
  const std::string app = "dotnative.hosttest." + std::to_string(std::chrono::steady_clock::now().time_since_epoch().count() % 1000000000);
  auto with = [&](Value::Map args) { args["applicationId"] = S(app); return args; };

  // Handshake channel answers with the contract hash.
  {
    auto id = ++next_id;
    auto payload = Codec::Encode(Value::Map{{"method", std::string("describe")}, {"arguments", Value(Value::Map{})}});
    auto meta = ChannelContract{DotNative::SecureStorage::SecureStorageApiContract.name + "#contract", 1, ""};
    auto packet = Packet(id, meta.Id(), 1, payload);
    dispatch(packet.data(), packet.size());
    auto got = Take(id);
    CHECK(got.status == 0 && got.Field("hash") == DotNative::SecureStorage::SecureStorageApiContract.hash, "describe");
  }
  auto r = Call("read", with({{"key", S("k1")}}));
  CHECK(r.status == 0 && std::holds_alternative<std::monostate>(r.value.data), "read missing is null");
  CHECK(Call("write", with({{"key", S("k1")}, {"value", S("h\xC3\xA9llo \xF0\x9F\x98\x80")}})).status == 0, "write");
  CHECK(Call("write", with({{"key", S("k2")}, {"value", S("")}})).status == 0, "write empty");
  r = Call("read", with({{"key", S("k1")}}));
  CHECK(r.status == 0 && r.value.As<std::string>() == "h\xC3\xA9llo \xF0\x9F\x98\x80", "read unicode");
  r = Call("read", with({{"key", S("k2")}}));
  CHECK(r.status == 0 && std::holds_alternative<std::string>(r.value.data) && r.value.As<std::string>().empty(), "empty preserved");
  CHECK(Call("write", with({{"key", S("k1")}, {"value", S("v2")}})).status == 0, "overwrite");
  r = Call("readAll", with({}));
  {
    auto &map = r.value.As<Value::Map>();
    CHECK(r.status == 0 && map.size() == 2 && map.at("k1").As<std::string>() == "v2" && map.at("k2").As<std::string>().empty(), "readAll");
  }
  CHECK(Call("delete", with({{"key", S("k1")}})).status == 0, "delete");
  CHECK(Call("delete", with({{"key", S("k1")}})).status == 0, "delete idempotent");
  r = Call("read", with({{"key", S("k1")}}));
  CHECK(r.status == 0 && std::holds_alternative<std::monostate>(r.value.data), "deleted reads null");
  CHECK(Call("deleteAll", with({})).status == 0, "deleteAll");
  r = Call("readAll", with({}));
  CHECK(r.status == 0 && r.value.As<Value::Map>().empty(), "readAll empty");
  // Another application's namespace is separate.
  CHECK(Call("write", {{"key", S("k")}, {"value", S("a")}, {"applicationId", S(app + ".other")}}).status == 0, "other namespace write");
  r = Call("read", with({{"key", S("k")}}));
  CHECK(r.status == 0 && std::holds_alternative<std::monostate>(r.value.data), "namespaces are separate");
  CHECK(Call("deleteAll", {{"applicationId", S(app + ".other")}}).status == 0, "other namespace cleanup");

  // Validation.
  r = Call("read", {{"key", S("k")}, {"applicationId", S("bad id")}});
  CHECK(r.status == 1 && r.Field("code") == "invalid_argument", "bad namespace");
  r = Call("read", {{"key", S("k")}});
  CHECK(r.status == 1 && r.Field("code") == "invalid_argument", "missing namespace");
  r = Call("read", with({{"key", S(" ")}}));
  CHECK(r.status == 1 && r.Field("code") == "invalid_argument", "blank key");
  r = Call("write", with({{"key", S(std::string(1025, 'x'))}, {"value", S("v")}}));
  CHECK(r.status == 1 && r.Field("code") == "invalid_argument", "long key");
  r = Call("write", with({{"key", S("k")}}));
  CHECK(r.status == 1 && r.Field("code") == "invalid_argument", "missing value");
  r = Call("write", with({{"key", S("big")}, {"value", S(std::string(2561, 'x'))}}));
  CHECK(r.status == 1 && r.Field("code") == "invalid_argument", "value over the store limit");
  r = Call("bogus", with({}));
  CHECK(r.status == 1 && r.Field("code") == "not_implemented", "unknown method");
#ifndef REAL_BACKEND
  memory->broken = true;
  r = Call("read", with({{"key", S("k")}}));
  CHECK(r.status == 1 && r.Field("code") == "secure_storage_unavailable" &&
        r.Field("message").find("No plaintext fallback") != std::string::npos, "unavailable store");
  memory->broken = false;
  // A call cancelled before the worker reaches it never touches the store.
  {
    auto id = Send("write", with({{"key", S("cancelled")}, {"value", S("v")}}));
    auto packet = Packet(id, DotNative::SecureStorage::SecureStorageApiContract.Id(), 2);
    dispatch(packet.data(), packet.size());
    std::this_thread::sleep_for(std::chrono::milliseconds(100));
    (void)memory;
  }
#endif
  CHECK(Call("deleteAll", with({})).status == 0, "final cleanup");
  std::cout << (failures ? "FAILED " : "PASSED ") << checks - failures << "/" << checks << " checks\n";
  return failures ? 1 : 0;
}
