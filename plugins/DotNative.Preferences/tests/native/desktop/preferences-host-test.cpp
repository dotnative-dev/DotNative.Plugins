// Host test of the desktop PreferencesApi (Platform/Linux or Platform/Windows): drives the generated
// glue through the raw dispatch entry with stubs for the C ABI; no Rust core needed. Run:
//   c++ -std=c++17 -I $DOTNATIVE/native/plugins/cpp -I Platform/Linux tests/native/desktop/preferences-host-test.cpp -o t && ./t
// (MSVC: cl /std:c++17 /EHsc /MD /I <sdk> /I Platform\Windows ...). It sets XDG_CONFIG_HOME or LOCALAPPDATA to a temp directory.
#ifdef _WIN32
#define NOMINMAX
#endif
#include "PreferencesPlugin.cpp"
#include <deque>
#include <iostream>
#include <thread>
#include <chrono>
using namespace dotnative;
static void (*dispatch)(const uint8_t *, size_t);
static std::mutex stub_mutex;
static std::deque<Value::Bytes> replies;
extern "C" int32_t dotnative_register_channel(uint32_t, void (*cb)(const uint8_t *, size_t)) { dispatch = cb; return 0; }
extern "C" int32_t dotnative_plugin_reply(const uint8_t *b, size_t n) { std::lock_guard<std::mutex> l(stub_mutex); replies.emplace_back(b, b + n); return 0; }
extern "C" int32_t dotnative_host_post(const uint8_t *, size_t) { return 0; }
extern "C" int32_t dotnative_host_invoke(const uint8_t *, size_t, dotnative_host_reply_fn, void *) { return 1; }
static int checks = 0, failures = 0;
#define CHECK(c, n) do { ++checks; if (!(c)) { ++failures; std::cout << "FAIL " << n << " line " << __LINE__ << "\n"; } } while (0)
struct Got { uint64_t id=0; uint32_t status=99; Value value; 
  std::string Code() const { if (auto *m = std::get_if<Value::Map>(&value.data)) { auto it=m->find("code"); if (it!=m->end()) return it->second.As<std::string>(); } return ""; } };
static std::deque<Got> inbox;
static void Drain() { std::lock_guard<std::mutex> l(stub_mutex); while (!replies.empty()) { auto b = replies.front(); replies.pop_front(); Codec::Reader r{b.data(), b.size()}; Got g; g.id = r.Number(8); g.status = uint32_t(r.Number(4)); g.value = r.Read(); inbox.push_back(std::move(g)); } }
static uint64_t next_id = 1000;
static Got Call(const std::string &method, Value::Map args) {
  auto id = ++next_id;
  auto payload = Codec::Encode(Value::Map{{"method", method}, {"arguments", Value(std::move(args))}});
  Value::Bytes packet; Codec::Number(packet, id, 8); Codec::Number(packet, DotNative::Preferences::PreferencesApiContract.Id(), 4); Codec::Number(packet, 1, 4);
  packet.insert(packet.end(), payload.begin(), payload.end());
  dispatch(packet.data(), packet.size());
  for (int i = 0; i < 2500; ++i) { Drain(); for (auto it = inbox.begin(); it != inbox.end(); ++it) if (it->id == id) { auto g = *it; inbox.erase(it); return g; } std::this_thread::sleep_for(std::chrono::milliseconds(2)); }
  return Got{};
}
static Value S(const char *s) { return Value(std::string(s)); }
int main() {
  namespace fs = std::filesystem;
  auto dir = fs::temp_directory_path() / ("prefs-test-" + std::to_string(std::chrono::steady_clock::now().time_since_epoch().count()));
  fs::create_directories(dir);
  #ifdef _WIN32
  _putenv_s("LOCALAPPDATA", dir.string().c_str());
#else
  setenv("XDG_CONFIG_HOME", dir.c_str(), 1);
#endif
  PluginRegistrar registrar(nullptr);
  PreferencesPlugin(registrar);
  const Value app = S("test.app");
  auto A = [&](Value::Map m) { m["applicationId"] = app; return m; };
  auto ok = [&](const Got &g) { return g.status == 0; };
  CHECK(Call("getString", A({{"key", S("a")}})).value.data.index() == 0 && ok(Call("getString", A({{"key", S("a")}}))), "missing reads null");
  CHECK(ok(Call("setString", A({{"key", S("name")}, {"value", S("Zdravo \"sv\\et\" \xC5\xA1\xF0\x9F\x98\x80\n")}}))), "set string");
  auto g = Call("getString", A({{"key", S("name")}}));
  CHECK(ok(g) && g.value.As<std::string>() == "Zdravo \"sv\\et\" \xC5\xA1\xF0\x9F\x98\x80\n", "string roundtrip");
  CHECK(ok(Call("setBool", A({{"key", S("b")}, {"value", Value(true)}}))), "set bool");
  CHECK(Call("getBool", A({{"key", S("b")}})).value.As<bool>() == true, "bool");
  CHECK(ok(Call("setInteger", A({{"key", S("i")}, {"value", Value(int64_t(INT64_MIN))}}))), "set int");
  CHECK(Call("getInteger", A({{"key", S("i")}})).value.As<int64_t>() == INT64_MIN, "int min");
  CHECK(ok(Call("setDouble", A({{"key", S("d")}, {"value", Value(1.0)}}))), "set double");
  CHECK(Call("getDouble", A({{"key", S("d")}})).value.As<double>() == 1.0, "double 1.0");
  CHECK(Call("getInteger", A({{"key", S("d")}})).Code() == "type_mismatch", "double is not integer");
  CHECK(ok(Call("setDouble", A({{"key", S("d2")}, {"value", Value(0.1)}}))), "set 0.1");
  CHECK(Call("getDouble", A({{"key", S("d2")}})).value.As<double>() == 0.1, "double exact");
  CHECK(Call("setDouble", A({{"key", S("d3")}, {"value", Value(std::nan(""))}})).Code() == "invalid_value", "nan rejected");
  CHECK(ok(Call("setStringList", A({{"key", S("l")}, {"value", Value(Value::List{S("x"), S("y\"z")})}}))), "set list");
  auto l = Call("getStringList", A({{"key", S("l")}}));
  CHECK(ok(l) && l.value.As<Value::List>().size() == 2 && l.value.As<Value::List>()[1].As<std::string>() == "y\"z", "list roundtrip");
  CHECK(ok(Call("setStringList", A({{"key", S("e")}, {"value", Value(Value::List{})}}))), "set empty list");
  CHECK(Call("getStringList", A({{"key", S("e")}})).value.As<Value::List>().empty(), "empty list");
  CHECK(Call("getString", A({{"key", S("b")}})).Code() == "type_mismatch", "string vs bool mismatch");
  CHECK(Call("getBool", A({{"key", S("l")}})).Code() == "type_mismatch", "bool vs list mismatch");
  CHECK(Call("contains", A({{"key", S("l")}})).value.As<bool>() == true, "contains");
  CHECK(Call("contains", A({{"key", S("nope")}})).value.As<bool>() == false, "not contains");
  CHECK(Call("getString", A({{"key", S("")}})).Code() == "invalid_arguments", "empty key");
  CHECK(Call("getString", Value::Map{{"key", S("a")}, {"applicationId", S("bad/app")}}).Code() == "invalid_arguments", "bad namespace");
  CHECK(Call("getString", Value::Map{{"key", Value(int64_t(5))}}).Code() == "invalid_argument", "bad arg type");
  CHECK(ok(Call("remove", A({{"key", S("b")}}))), "remove");
  CHECK(Call("contains", A({{"key", S("b")}})).value.As<bool>() == false, "removed");
  // isolation
  CHECK(Call("getString", Value::Map{{"key", S("name")}, {"applicationId", S("other.app")}}).value.data.index() == 0, "namespace isolation");
  // interop: file written by the managed FilePreferences (whole double as 1) and an unknown entry
  { std::ofstream f(dir / "managed.app" / "preferences.json"); (void)f; }
  fs::create_directories(dir / "managed.app");
  { std::ofstream f(dir / "managed.app" / "preferences.json"); f << "{ \"n\": 3, \"x\": 1, \"s\": \"\\u0160\\ud83d\\ude00\", \"obj\": {\"a\":[1,2]}, \"nul\": null, \"l\": [\"a\"] }"; }
  Value::Map M{{"applicationId", S("managed.app")}};
  auto m = [&](Value::Map a) { for (auto &[k,v] : M) a[k]=v; return a; };
  CHECK(Call("getInteger", m({{"key", S("n")}})).value.As<int64_t>() == 3, "managed int");
  CHECK(Call("getDouble", m({{"key", S("x")}})).value.As<double>() == 1.0, "managed whole double");
  CHECK(Call("getString", m({{"key", S("s")}})).value.As<std::string>() == "\xC5\xA0\xF0\x9F\x98\x80", "unicode escapes");
  CHECK(Call("getString", m({{"key", S("obj")}})).Code() == "invalid_value", "object entry is invalid_value");
  CHECK(ok(Call("setString", m({{"key", S("t")}, {"value", S("v")}}))), "write keeps unknown");
  { std::ifstream f(dir / "managed.app" / "preferences.json"); std::string t((std::istreambuf_iterator<char>(f)), {}); CHECK(t.find("\"obj\":{\"a\":[1,2]}") != std::string::npos && t.find("\"nul\":null") != std::string::npos, "unknown entries preserved: " + t); }
  { std::ofstream f(dir / "managed.app" / "preferences.json"); f << "{ not json"; }
  CHECK(Call("getString", m({{"key", S("n")}})).Code() == "invalid_value", "corrupt file");
  CHECK(ok(Call("clear", A({}))), "clear");
  CHECK(Call("contains", A({{"key", S("name")}})).value.As<bool>() == false, "cleared");
  CHECK(ok(Call("clear", A({}))), "clear twice");
  fs::remove_all(dir);
  std::cout << checks << " checks, " << failures << " failures\n";
  return failures ? 1 : 0;
}
