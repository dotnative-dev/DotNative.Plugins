// Windows smoke test of the production PDF viewer (Platform/Windows/PdfViewPlugin.cpp) with the
// real C++ plugin SDK and generated contract, driven through the core's byte protocol. The core's
// C ABI is replaced by the stubs below. Run it from an interactive or ssh session; it needs
// smoke.pdf (two pages, "PDF PAGE n") in %TEMP%\dotnative-pdf-v1.
//   cl /std:c++17 /EHsc /MD /O2 /I<DotNative>\native\plugins\cpp /I<plugin>\Platform\Windows ^
//      Harness.cpp ..\..\..\Platform\Windows\PdfViewPlugin.cpp user32.lib gdi32.lib
#define NOMINMAX
#include <windows.h>
#include <DotNativePlugins.hpp>
#include <cstdio>
#include <map>

void PdfViewPlugin(const dotnative::PluginRegistrar &registrar);

static std::map<uint32_t, void (*)(const uint8_t *, size_t)> g_dispatch;
static std::map<uint64_t, int> g_status;
extern "C" {
int32_t dotnative_register_channel(uint32_t id, void (*fn)(const uint8_t *, size_t)) {
  g_dispatch[id] = fn;
  return 0;
}
int32_t dotnative_plugin_reply(const uint8_t *bytes, size_t count) {
  if (count < 12) return -1;
  uint64_t id = 0;
  uint32_t status = 0;
  memcpy(&id, bytes, 8);
  memcpy(&status, bytes + 8, 4);
  g_status[id] = (int)status;
  return 0;
}
}

static uint64_t g_next = 1;
static const uint32_t kChannel = dotnative::detail::ChannelIdentity("dotnative.pdf-view", 1);
static uint64_t Send(uint32_t kind, const dotnative::Value *payload, uint64_t id = 0) {
  if (!id) id = g_next++;
  dotnative::Value::Bytes packet;
  dotnative::Codec::Number(packet, id, 8);
  dotnative::Codec::Number(packet, kChannel, 4);
  dotnative::Codec::Number(packet, kind, 4);
  if (payload) {
    auto body = dotnative::Codec::Encode(*payload);
    packet.insert(packet.end(), body.begin(), body.end());
  }
  g_dispatch[kChannel](packet.data(), packet.size());
  return id;
}
static uint64_t Invoke(const char *method, dotnative::Value::Map arguments) {
  dotnative::Value call{dotnative::Value::Map{{"method", method}, {"arguments", dotnative::Value(arguments)}}};
  return Send(1, &call);
}
static int Status(uint64_t id) { auto it = g_status.find(id); return it == g_status.end() ? -1 : it->second; }
static void Pump(int ms) {
  const DWORD end = GetTickCount() + ms;
  while (GetTickCount() < end) {
    MSG msg;
    while (PeekMessageW(&msg, nullptr, 0, 0, PM_REMOVE)) { TranslateMessage(&msg); DispatchMessageW(&msg); }
    Sleep(10);
  }
}
static int g_failures = 0;
static void Check(bool ok, const char *what) {
  if (!ok) { printf("FAIL: %s\n", what); ++g_failures; }
}
static HWND Viewer() { return FindWindowW(L"DotNativePdfView", nullptr); }
// True when the viewer window shows dark page content (the rendered text), not a blank page.
static bool ShowsContent(HWND window) {
  RECT r{};
  GetClientRect(window, &r);
  HDC screen = GetDC(nullptr), dc = CreateCompatibleDC(screen);
  HBITMAP bmp = CreateCompatibleBitmap(screen, r.right, r.bottom);
  HGDIOBJ old = SelectObject(dc, bmp);
  PrintWindow(window, dc, PW_CLIENTONLY | 2 /*PW_RENDERFULLCONTENT*/);
  bool dark = false;
  for (int y = 50; y < r.bottom && !dark; y += 2)
    for (int x = 0; x < r.right && !dark; x += 2) {
      const COLORREF c = GetPixel(dc, x, y);
      dark = GetRValue(c) < 80 && GetGValue(c) < 80 && GetBValue(c) < 80;
    }
  SelectObject(dc, old); DeleteObject(bmp); DeleteDC(dc); ReleaseDC(nullptr, screen);
  return dark;
}

int main() {
  setvbuf(stdout, nullptr, _IONBF, 0);
  WNDCLASSW wc{};
  wc.lpfnWndProc = DefWindowProcW; wc.hInstance = GetModuleHandleW(nullptr); wc.lpszClassName = L"HarnessHost";
  RegisterClassW(&wc);
  HWND host = CreateWindowW(L"HarnessHost", L"host", WS_OVERLAPPEDWINDOW | WS_VISIBLE, 100, 100, 900, 700, nullptr, nullptr, wc.hInstance, nullptr);
  dotnative::PluginRegistrar registrar(host);
  PdfViewPlugin(registrar);
  wchar_t temp[MAX_PATH];
  GetTempPathW(MAX_PATH, temp);
  std::wstring wide = std::wstring(temp) + L"dotnative-pdf-v1\\smoke.pdf";
  char path[MAX_PATH * 2];
  WideCharToMultiByte(CP_UTF8, 0, wide.c_str(), -1, path, sizeof path, nullptr, nullptr);
  auto present = [&](int64_t page) {
    return Invoke("present", {{"path", std::string(path)}, {"title", "Native PDF test"}, {"initialPage", page},
                              {"closeLabel", "Close"}, {"previousLabel", "Previous page"}, {"nextLabel", "Next page"}});
  };
  auto directory = Invoke("cacheDirectory", {});
  Check(Status(directory) == 0, "cacheDirectory");
  auto first = present(0);
  Pump(2500);
  Check(Status(first) == -1, "presentation completed early");
  HWND window = Viewer();
  Check(window != nullptr, "viewer window");
  Check(window && ShowsContent(window), "page 1 rendered");
  Check(window && !IsWindowEnabled(host), "host is disabled while the viewer is open");
  auto busy = present(0);
  Check(Status(busy) == 1, "second viewer must fail with busy");
  if (window) {
    SendMessageW(window, WM_COMMAND, 3 /*next*/, 0);
    Pump(1500);
    Check(ShowsContent(window), "page 2 rendered");
  }
  Send(2, nullptr, first); // cancel
  Pump(500);
  Check(Viewer() == nullptr, "cancel closes the viewer");
  Check(IsWindowEnabled(host) != 0, "host re-enabled after cancel");
  auto invalid = present(9);
  Pump(2500);
  Check(Status(invalid) == 1, "invalid page fails");
  Check(Viewer() == nullptr, "invalid page closes the viewer");
  auto again = present(0);
  Pump(2000);
  Check(Status(again) == -1 && Viewer() != nullptr, "reopen");
  if (Viewer()) SendMessageW(Viewer(), WM_COMMAND, 1 /*close*/, 0);
  Pump(500);
  Check(Status(again) == 0, "close button completes the call");
  Check(Viewer() == nullptr, "close dismisses");
  auto reset = present(0);
  Pump(1500);
  Send(3, nullptr, 0); // session reset (kind 3)
  Pump(500);
  Check(Viewer() == nullptr, "reset closes the viewer");
  printf(g_failures ? "FAILED (%d)\n" : "PASS native Windows PDF: Windows.Data.Pdf render, navigation, busy, cancel, invalid page, reopen, close button, reset\n", g_failures);
  // Leave without running static destructors: a process that has rendered a page with
  // Windows.Data.Pdf can fault inside ntdll during normal exit on the Windows 11 ARM64 VM this was
  // developed on, with or without this plugin (a 20-line standalone WinRT program does the same).
  fflush(stdout);
  TerminateProcess(GetCurrentProcess(), g_failures ? 1 : 0);
  return 0;
}
