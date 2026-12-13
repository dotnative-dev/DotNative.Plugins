// Windows smoke test of Platform/Windows/ToastPlugin.cpp against the real C++ plugin SDK headers
// with a stub of the two runtime entry points. Creates a host window, shows a toast through the
// generated channel glue and checks: reply, popup window class, centered placement, painted
// colors, replacement by a second show, auto dismissal after about two seconds, click dismissal,
// invalid messages and reset.
// Build: cl /std:c++17 /EHsc /MD /O2 /I <DotNative>/native/plugins/cpp /I Platform/Windows
//        tests/native/toast-smoke-windows.cpp Platform/Windows/ToastPlugin.cpp user32.lib gdi32.lib
#define NOMINMAX
#include <windows.h>
#include <DotNativePlugins.hpp>
#include <cstdio>
#include <mutex>
#include <string>
#include <vector>
using namespace dotnative;
static void (*dispatch)(const uint8_t*, size_t);
static std::vector<Value::Bytes> results;
static std::mutex gate;
extern "C" int32_t dotnative_register_channel(uint32_t, void (*callback)(const uint8_t*, size_t)) { dispatch = callback; return 0; }
extern "C" int32_t dotnative_plugin_reply(const uint8_t* bytes, size_t count) { std::lock_guard<std::mutex> l(gate); results.emplace_back(bytes, bytes + count); return 0; }
void ToastPlugin(const dotnative::PluginRegistrar&);
static int failures = 0;
#define CHECK(c) do { if(!(c)) { std::printf("FAIL line %d: %s\n", __LINE__, #c); ++failures; } } while(0)
static std::vector<uint8_t> Packet(uint64_t id, uint32_t kind, uint32_t channel, const std::string& message) {
  Value::Bytes packet; Codec::Number(packet, id, 8); Codec::Number(packet, channel, 4); Codec::Number(packet, kind, 4);
  if (kind == 1) { auto payload = Codec::Encode(Value::Map{{"method", "show"}, {"arguments", Value::Map{{"message", message}}}}); packet.insert(packet.end(), payload.begin(), payload.end()); }
  return packet;
}
static void Pump(int ms) { DWORD end = GetTickCount() + ms; MSG m; while (GetTickCount() < end) { while (PeekMessageW(&m, nullptr, 0, 0, PM_REMOVE)) { TranslateMessage(&m); DispatchMessageW(&m); } Sleep(5); } }
static uint32_t Status(size_t index) { std::lock_guard<std::mutex> l(gate); return uint32_t(results[index][8]) | uint32_t(results[index][9]) << 8; }
static std::string ErrorCode(size_t index) { std::lock_guard<std::mutex> l(gate); auto v = Codec::Decode(results[index].data() + 12, results[index].size() - 12); return v.As<Value::Map>().at("code").As<std::string>(); }
static HWND FindToast() { return FindWindowW(L"DotNativeToast", nullptr); }
int main() {
  WNDCLASSW cls{}; cls.lpfnWndProc = DefWindowProcW; cls.hInstance = GetModuleHandleW(nullptr); cls.lpszClassName = L"Host"; RegisterClassW(&cls);
  HWND host = CreateWindowW(L"Host", L"host", WS_OVERLAPPEDWINDOW | WS_VISIBLE, 100, 100, 800, 600, nullptr, nullptr, GetModuleHandleW(nullptr), nullptr);
  PluginRegistrar registrar(host);
  ToastPlugin(registrar);
  uint32_t channel = 0;
  // The channel id is the one the SDK registered; derive it from the first (only) channel.
  for (auto& item : detail::channels) channel = item.first;
  auto send = [&](uint64_t id, const std::string& message) { auto p = Packet(id, 1, channel, message); dispatch(p.data(), p.size()); };
  send(1, "Hello toast");
  Pump(100);
  CHECK(results.size() == 1 && Status(0) == 0);
  HWND toast = FindToast();
  CHECK(toast != nullptr);
  if (toast) {
    RECT r; GetWindowRect(toast, &r);
    RECT hc; GetClientRect(host, &hc); POINT c{ (hc.right) / 2, (hc.bottom) / 2 }; ClientToScreen(host, &c);
    int cx = (r.left + r.right) / 2, cy = (r.top + r.bottom) / 2;
    CHECK(abs(cx - c.x) <= 2 && abs(cy - c.y) <= 2);
    CHECK(GetWindow(toast, GW_OWNER) == host);
    CHECK((GetWindowLongW(toast, GWL_EXSTYLE) & WS_EX_NOACTIVATE) != 0);
    CHECK(GetForegroundWindow() != toast);
    // Paint check: copy the window and sample an inner padding pixel (background 246) and look for text pixels.
    HDC screen = GetDC(nullptr); HDC mem = CreateCompatibleDC(screen);
    int w = r.right - r.left, h = r.bottom - r.top;
    HBITMAP bmp = CreateCompatibleBitmap(screen, w, h); SelectObject(mem, bmp);
    SendMessageW(toast, WM_PRINTCLIENT, (WPARAM)mem, PRF_CLIENT | PRF_ERASEBKGND);
    COLORREF inner = GetPixel(mem, w / 2, 3);
    CHECK(GetRValue(inner) == 246 && GetGValue(inner) == 246);
    bool text = false; for (int x = 0; x < w && !text; ++x) for (int y = 0; y < h; ++y) { COLORREF p = GetPixel(mem, x, y); if (GetRValue(p) < 200) { text = true; break; } }
    CHECK(text);
    CHECK(w >= 40 && w <= 800 * 8 / 10 && h >= 20);
    DeleteDC(mem); DeleteObject(bmp); ReleaseDC(nullptr, screen);
  }
  // A second show replaces the first (one toast on screen).
  send(2, "Second");
  Pump(100);
  int count = 0; for (HWND w = nullptr; (w = FindWindowExW(nullptr, w, L"DotNativeToast", nullptr)) != nullptr;) ++count;
  CHECK(count == 1);
  // Auto dismissal after about two seconds.
  Pump(1500); CHECK(FindToast() != nullptr);
  Pump(900); CHECK(FindToast() == nullptr);
  // Click dismisses.
  send(3, "Click me"); Pump(50);
  toast = FindToast(); CHECK(toast != nullptr);
  if (toast) { SendMessageW(toast, WM_LBUTTONDOWN, 0, 0); Pump(20); CHECK(FindToast() == nullptr); }
  // Long text is capped to the 80% width.
  send(4, std::string(1500, 'W') + " end"); Pump(100);
  toast = FindToast(); CHECK(toast != nullptr);
  if (toast) { RECT r; GetWindowRect(toast, &r); RECT hc; GetClientRect(host, &hc); CHECK(r.right - r.left <= hc.right * 8 / 10 + 1); CHECK(r.bottom - r.top <= hc.bottom * 8 / 10 + 1); }
  // Invalid messages reply invalid_argument and show nothing new.
  size_t before = results.size();
  send(5, "   "); send(6, std::string(2001, 'x')); send(7, ""); Pump(50);
  CHECK(results.size() == before + 3);
  for (size_t i = before; i < results.size(); ++i) { CHECK(Status(i) == 1); CHECK(ErrorCode(i) == "invalid_argument"); }
  // Session reset (kind 3) removes the toast.
  { auto p = Packet(0, 3, channel, ""); dispatch(p.data(), p.size()); }
  Pump(20); CHECK(FindToast() == nullptr);
  // Destroying the host takes an on-screen toast with it.
  send(8, "bye"); Pump(50); CHECK(FindToast() != nullptr);
  DestroyWindow(host); Pump(20); CHECK(FindToast() == nullptr);
  std::printf(failures ? "FAILED (%d)\n" : "Windows toast smoke test passed\n", failures);
  return failures ? 1 : 0;
}
