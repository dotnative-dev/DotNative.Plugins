// Windows PDF viewer: Windows.Data.Pdf renders pages to PNG streams, WIC decodes them into a
// DIB and a plain Win32 window owned by the host window displays the bitmap. No WebView.
// Implements the generated PdfViewApi (DotNative.PdfView.Contracts.g.hpp, generated from PdfViewContract.cs).
#define NOMINMAX
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <wincodec.h>
#include <shcore.h>
#include <DotNativePlugins.hpp>
#include "DotNative.PdfView.Contracts.g.hpp"
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Data.Pdf.h>
#include <winrt/Windows.Storage.h>
#include <winrt/Windows.Storage.Streams.h>
#include <winrt/Windows.UI.h>
#include <algorithm>
#include <filesystem>
#include <memory>
#include <mutex>
#include <string>
#pragma comment(lib, "windowsapp.lib")
#pragma comment(lib, "windowscodecs.lib")
#pragma comment(lib, "user32.lib")
#pragma comment(lib, "gdi32.lib")
#pragma comment(lib, "ole32.lib")
#pragma comment(lib, "shcore.lib")
namespace {
namespace pdf = winrt::Windows::Data::Pdf;
using VoidResult = dotnative::Completer<void>;

constexpr UINT kLoaded = WM_APP + 1;   // lParam: Loaded*
constexpr UINT kRendered = WM_APP + 2; // lParam: Rendered*
constexpr UINT kFailed = WM_APP + 3;   // lParam: std::string* (invalid_pdf message)
constexpr UINT kCancel = WM_APP + 4;   // the call was cancelled or the session reset
constexpr int kClose = 1, kPrevious = 2, kNext = 3;

std::wstring Wide(const std::string &text) {
  if (text.empty()) return {};
  const int n = MultiByteToWideChar(CP_UTF8, 0, text.data(), (int)text.size(), nullptr, 0);
  std::wstring out(n, L'\0');
  MultiByteToWideChar(CP_UTF8, 0, text.data(), (int)text.size(), out.data(), n);
  return out;
}
std::string Narrow(const std::wstring &text) {
  if (text.empty()) return {};
  const int n = WideCharToMultiByte(CP_UTF8, 0, text.data(), (int)text.size(), nullptr, 0, nullptr, nullptr);
  std::string out(n, '\0');
  WideCharToMultiByte(CP_UTF8, 0, text.data(), (int)text.size(), out.data(), n, nullptr, nullptr);
  return out;
}
std::filesystem::path CacheRoot() {
  wchar_t buffer[MAX_PATH + 1];
  const DWORD n = GetTempPathW(MAX_PATH, buffer);
  return std::filesystem::path(std::wstring(buffer, n)) / L"dotnative-pdf-v1";
}
std::wstring Lower(std::wstring text) {
  std::transform(text.begin(), text.end(), text.begin(), [](wchar_t c) { return (wchar_t)towlower(c); });
  return text;
}

struct Loaded { pdf::PdfDocument document{nullptr}; };
struct Rendered { HBITMAP bitmap = nullptr; int width = 0, height = 0; int page = 0; uint64_t generation = 0; };

struct State;
// One open viewer. Lives on the UI thread; background completions reach it as window messages.
struct Session {
  HWND parent = nullptr, window = nullptr, label = nullptr;
  VoidResult result;
  std::wstring title, closeLabel, previousLabel, nextLabel;
  pdf::PdfDocument document{nullptr};
  int index = 0, count = 0;
  uint64_t generation = 0;
  HBITMAP bitmap = nullptr;
  int bitmapWidth = 0, bitmapHeight = 0;
  float zoom = 1.f;
  int offsetX = 0, offsetY = 0;
  bool dragging = false;
  POINT dragFrom{};
  bool loading = true, closed = false;
  State *owner = nullptr;
  explicit Session(VoidResult r) : result(std::move(r)) {}
};
struct State { Session *active = nullptr; };


HBITMAP DecodePng(const winrt::Windows::Storage::Streams::IRandomAccessStream &stream, int &width, int &height) {
  winrt::com_ptr<IStream> input;
  winrt::check_hresult(CreateStreamOverRandomAccessStream(winrt::get_unknown(stream), IID_PPV_ARGS(input.put())));
  winrt::com_ptr<IWICImagingFactory> factory;
  winrt::check_hresult(CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(factory.put())));
  winrt::com_ptr<IWICBitmapDecoder> decoder;
  winrt::check_hresult(factory->CreateDecoderFromStream(input.get(), nullptr, WICDecodeMetadataCacheOnDemand, decoder.put()));
  winrt::com_ptr<IWICBitmapFrameDecode> frame;
  winrt::check_hresult(decoder->GetFrame(0, frame.put()));
  winrt::com_ptr<IWICFormatConverter> converter;
  winrt::check_hresult(factory->CreateFormatConverter(converter.put()));
  winrt::check_hresult(converter->Initialize(frame.get(), GUID_WICPixelFormat32bppBGRA, WICBitmapDitherTypeNone, nullptr, 0.0, WICBitmapPaletteTypeCustom));
  UINT w = 0, h = 0;
  winrt::check_hresult(converter->GetSize(&w, &h));
  BITMAPINFO info{};
  info.bmiHeader = {sizeof(BITMAPINFOHEADER), (LONG)w, -(LONG)h, 1, 32, BI_RGB, 0, 0, 0, 0, 0};
  void *pixels = nullptr;
  HBITMAP bitmap = CreateDIBSection(nullptr, &info, DIB_RGB_COLORS, &pixels, nullptr, 0);
  if (!bitmap) winrt::throw_last_error();
  const HRESULT hr = converter->CopyPixels(nullptr, w * 4, w * 4 * h, static_cast<BYTE *>(pixels));
  if (FAILED(hr)) { DeleteObject(bitmap); winrt::throw_hresult(hr); }
  width = (int)w; height = (int)h;
  return bitmap;
}

void Layout(Session *s) {
  RECT client{};
  GetClientRect(s->window, &client);
  const int bar = 40;
  const int bw = 130;
  MoveWindow(GetDlgItem(s->window, kClose), 8, 6, bw, 28, TRUE);
  MoveWindow(GetDlgItem(s->window, kPrevious), 16 + bw, 6, bw, 28, TRUE);
  MoveWindow(s->label, 24 + 2 * bw, 12, 90, 20, TRUE);
  MoveWindow(GetDlgItem(s->window, kNext), 120 + 2 * bw, 6, bw, 28, TRUE);
  (void)bar;
}

void FinishWindow(Session *s, bool success) {
  if (s->closed) return;
  s->closed = true;
  ++s->generation;
  if (success) s->result.Success();
  else s->result.Failure("cancelled", "PDF viewer closed");
  s->result.OnCancel(nullptr);
  DestroyWindow(s->window);
}
void Fail(Session *s, const std::string &message) {
  if (s->closed) return;
  s->closed = true;
  ++s->generation;
  s->result.Failure(DotNative::PdfView::InvalidPdfException(message));
  s->result.OnCancel(nullptr);
  DestroyWindow(s->window);
}

// Renders the current page on a thread-pool thread and posts the bitmap back.
void Render(Session *s) {
  if (s->closed || s->count == 0) return;
  const uint64_t generation = ++s->generation;
  const int page = s->index;
  wchar_t text[64];
  swprintf_s(text, L"%d / %d", page + 1, s->count);
  SetWindowTextW(s->label, text);
  const HWND window = s->window;
  auto document = s->document;
  auto postFailure = [window](const std::string &message) {
    auto *text = new std::string(message);
    if (!PostMessageW(window, kFailed, 0, (LPARAM)text)) delete text;
  };
  try {
    auto pdfPage = document.GetPage((uint32_t)page);
    const auto size = pdfPage.Size();
    // Bounded bitmap like the Android viewer: at most 2x and 2048 px on the long edge.
    const double scale = std::min(2.0, 2048.0 / std::max(size.Width, size.Height));
    pdf::PdfPageRenderOptions options;
    options.DestinationWidth((uint32_t)std::max(1.0, size.Width * scale));
    options.DestinationHeight((uint32_t)std::max(1.0, size.Height * scale));
    options.BackgroundColor(winrt::Windows::UI::Colors::White());
    winrt::Windows::Storage::Streams::InMemoryRandomAccessStream stream;
    // The completion runs on a thread-pool thread: decode there, then post the bitmap to the UI thread.
    pdfPage.RenderToStreamAsync(stream, options).Completed(
        [window, page, generation, stream, pdfPage, postFailure](
            const winrt::Windows::Foundation::IAsyncAction &operation,
            winrt::Windows::Foundation::AsyncStatus status) {
          try {
            // The page is IClosable: release its native resources as soon as it is rendered.
            auto closePage = [&] { try { pdfPage.Close(); } catch (...) {} };
            if (status != winrt::Windows::Foundation::AsyncStatus::Completed) { closePage(); operation.GetResults(); }
            closePage();
            stream.Seek(0);
            auto *rendered = new Rendered();
            rendered->page = page;
            rendered->generation = generation;
            try { rendered->bitmap = DecodePng(stream, rendered->width, rendered->height); }
            catch (...) { delete rendered; throw; }
            if (!PostMessageW(window, kRendered, 0, (LPARAM)rendered)) {
              DeleteObject(rendered->bitmap);
              delete rendered;
            }
          } catch (const winrt::hresult_error &error) {
            postFailure(Narrow(std::wstring(error.message())));
          } catch (...) {
            postFailure("The PDF could not be rendered");
          }
        });
  } catch (const winrt::hresult_error &error) {
    postFailure(Narrow(std::wstring(error.message())));
  } catch (...) {
    postFailure("The PDF could not be rendered");
  }
}

void Change(Session *s, int step) {
  if (s->closed || s->count == 0) return;
  const int next = std::clamp(s->index + step, 0, s->count - 1);
  if (next == s->index) return;
  s->index = next;
  Render(s);
}

LRESULT CALLBACK Proc(HWND hwnd, UINT message, WPARAM wParam, LPARAM lParam) {
  auto *s = reinterpret_cast<Session *>(GetWindowLongPtrW(hwnd, GWLP_USERDATA));
  switch (message) {
  case WM_COMMAND:
    if (!s) break;
    if (LOWORD(wParam) == kClose) FinishWindow(s, true);
    else if (LOWORD(wParam) == kPrevious) Change(s, -1);
    else if (LOWORD(wParam) == kNext) Change(s, 1);
    return 0;
  case WM_SIZE:
    if (s) { Layout(s); InvalidateRect(hwnd, nullptr, TRUE); }
    return 0;
  case kLoaded: {
    std::unique_ptr<Loaded> loaded(reinterpret_cast<Loaded *>(lParam));
    if (!s || s->closed) return 0;
    s->loading = false;
    s->document = loaded->document;
    s->count = (int)s->document.PageCount();
    if (s->index >= s->count) { Fail(s, "Initial page is outside the document"); return 0; }
    Render(s);
    return 0;
  }
  case kRendered: {
    std::unique_ptr<Rendered> rendered(reinterpret_cast<Rendered *>(lParam));
    if (!s || s->closed || rendered->generation != s->generation) { DeleteObject(rendered->bitmap); return 0; }
    if (s->bitmap) DeleteObject(s->bitmap);
    s->bitmap = rendered->bitmap;
    s->bitmapWidth = rendered->width; s->bitmapHeight = rendered->height;
    s->zoom = 1.f; s->offsetX = s->offsetY = 0;
    InvalidateRect(hwnd, nullptr, TRUE);
    return 0;
  }
  case kFailed: {
    std::unique_ptr<std::string> text(reinterpret_cast<std::string *>(lParam));
    if (s) Fail(s, *text);
    return 0;
  }
  case kCancel:
    if (s) FinishWindow(s, false);
    return 0;
  case WM_PAINT: {
    PAINTSTRUCT ps;
    HDC dc = BeginPaint(hwnd, &ps);
    RECT client{};
    GetClientRect(hwnd, &client);
    FillRect(dc, &client, (HBRUSH)GetStockObject(WHITE_BRUSH));
    if (s && s->bitmap) {
      const int top = 40;
      const int areaW = client.right, areaH = std::max(1, (int)client.bottom - top);
      const double factor = std::min((double)areaW / s->bitmapWidth, (double)areaH / s->bitmapHeight) * s->zoom;
      const int w = (int)(s->bitmapWidth * factor), h = (int)(s->bitmapHeight * factor);
      const int x = (areaW - w) / 2 + s->offsetX, y = top + (areaH - h) / 2 + s->offsetY;
      HDC memory = CreateCompatibleDC(dc);
      HGDIOBJ old = SelectObject(memory, s->bitmap);
      IntersectClipRect(dc, 0, top, client.right, client.bottom);
      SetStretchBltMode(dc, HALFTONE);
      SetBrushOrgEx(dc, 0, 0, nullptr);
      StretchBlt(dc, x, y, w, h, memory, 0, 0, s->bitmapWidth, s->bitmapHeight, SRCCOPY);
      SelectObject(memory, old);
      DeleteDC(memory);
    } else if (s && s->loading) {
      DrawTextW(dc, L"…", -1, &client, DT_CENTER | DT_VCENTER | DT_SINGLELINE);
    }
    EndPaint(hwnd, &ps);
    return 0;
  }
  case WM_MOUSEWHEEL:
    if (!s) break;
    if (GET_KEYSTATE_WPARAM(wParam) & MK_CONTROL) {
      s->zoom = std::clamp(s->zoom * (GET_WHEEL_DELTA_WPARAM(wParam) > 0 ? 1.1f : 1 / 1.1f), 1.f, 6.f);
      if (s->zoom == 1.f) s->offsetX = s->offsetY = 0;
      InvalidateRect(hwnd, nullptr, TRUE);
    } else if (s->zoom == 1.f) {
      Change(s, GET_WHEEL_DELTA_WPARAM(wParam) > 0 ? -1 : 1);
    }
    return 0;
  case WM_LBUTTONDOWN:
    if (s && s->zoom > 1.f) { s->dragging = true; s->dragFrom = {(short)LOWORD(lParam), (short)HIWORD(lParam)}; SetCapture(hwnd); }
    return 0;
  case WM_MOUSEMOVE:
    if (s && s->dragging) {
      const POINT p{(short)LOWORD(lParam), (short)HIWORD(lParam)};
      s->offsetX += p.x - s->dragFrom.x; s->offsetY += p.y - s->dragFrom.y; s->dragFrom = p;
      InvalidateRect(hwnd, nullptr, TRUE);
    }
    return 0;
  case WM_LBUTTONUP:
    if (s && s->dragging) { s->dragging = false; ReleaseCapture(); }
    return 0;
  case WM_LBUTTONDBLCLK:
    if (s) { s->zoom = s->zoom > 1.f ? 1.f : 2.f; s->offsetX = s->offsetY = 0; InvalidateRect(hwnd, nullptr, TRUE); }
    return 0;
  case WM_KEYDOWN:
    if (!s) break;
    if (wParam == VK_ESCAPE) FinishWindow(s, true);
    else if (wParam == VK_LEFT || wParam == VK_PRIOR || wParam == VK_UP) Change(s, -1);
    else if (wParam == VK_RIGHT || wParam == VK_NEXT || wParam == VK_DOWN) Change(s, 1);
    return 0;
  case WM_CLOSE:
    if (s) { FinishWindow(s, true); return 0; }
    break;
  case WM_DESTROY:
    if (s) {
      SetWindowLongPtrW(hwnd, GWLP_USERDATA, 0);
      if (s->parent && IsWindow(s->parent)) { EnableWindow(s->parent, TRUE); SetForegroundWindow(s->parent); }
      if (s->bitmap) DeleteObject(s->bitmap);
      s->bitmap = nullptr;
      s->document = nullptr;
      s->closed = true;
      if (s->owner && s->owner->active == s) s->owner->active = nullptr;
    }
    return 0;
  }
  return DefWindowProcW(hwnd, message, wParam, lParam);
}

ATOM RegisterWindowClass() {
  static ATOM atom = [] {
    WNDCLASSEXW wc{sizeof(wc)};
    wc.style = CS_DBLCLKS;
    wc.lpfnWndProc = Proc;
    wc.hInstance = GetModuleHandleW(nullptr);
    wc.hCursor = LoadCursorW(nullptr, MAKEINTRESOURCEW(32512));
    wc.lpszClassName = L"DotNativePdfView";
    return RegisterClassExW(&wc);
  }();
  return atom;
}

// All handlers run on the renderer's UI thread.
class Viewer final : public DotNative::PdfView::PdfViewApi {
  HWND parent;
  std::shared_ptr<State> state = std::make_shared<State>();
  std::unique_ptr<Session> session;

public:
  explicit Viewer(HWND host) : parent(host) {}
  void Reset() {
    if (state->active && state->active->window) PostMessageW(state->active->window, kCancel, 0, 0);
  }
  void cacheDirectory(dotnative::Completer<std::string> result) override {
    result.Success(CacheRoot().u8string());
  }
  void present(const std::string &path, const std::string &title, int32_t initialPage,
               const std::string &closeLabel, const std::string &previousLabel,
               const std::string &nextLabel, VoidResult result) override {
    if (state->active) { result.Failure("busy", "A PDF viewer is already open"); return; }
    if (!parent || !IsWindow(parent) || initialPage < 0) {
      result.Failure("invalid_argument", "PDF source and presenter required");
      return;
    }
    std::error_code error;
    const auto file = std::filesystem::weakly_canonical(std::filesystem::path(Wide(path)), error);
    auto root = std::filesystem::weakly_canonical(std::filesystem::path(CacheRoot().parent_path()), error);
    const std::wstring prefix = Lower(root.wstring()) + L"\\";
    if (error || Lower(file.wstring()).rfind(prefix, 0) != 0) {
      result.Failure("invalid_argument", "PDF file must be in the private cache");
      return;
    }
    if (!RegisterWindowClass()) { result.Failure("unavailable", "Cannot register the PDF window."); return; }
    try { winrt::init_apartment(winrt::apartment_type::single_threaded); } catch (const winrt::hresult_error &) {}
    // Replace the previous finished session, if any, before starting the next one.
    session = std::make_unique<Session>(result);
    Session *s = session.get();
    s->parent = parent;
    s->owner = state.get();
    s->index = initialPage;
    s->title = Wide(title); s->closeLabel = Wide(closeLabel);
    s->previousLabel = Wide(previousLabel); s->nextLabel = Wide(nextLabel);
    RECT host{};
    GetWindowRect(parent, &host);
    const int w = std::max(560L, (host.right - host.left) * 85 / 100), h = std::max(420L, (host.bottom - host.top) * 90 / 100);
    s->window = CreateWindowExW(WS_EX_DLGMODALFRAME, L"DotNativePdfView", s->title.c_str(),
                                WS_OVERLAPPEDWINDOW | WS_CLIPCHILDREN, host.left + 40, host.top + 40, w, h,
                                parent, nullptr, GetModuleHandleW(nullptr), nullptr);
    if (!s->window) { session.reset(); result.Failure("unavailable", "Cannot create the PDF window."); return; }
    SetWindowLongPtrW(s->window, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(s));
    auto button = [&](const std::wstring &text, int id) {
      CreateWindowExW(0, L"BUTTON", text.c_str(), WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_PUSHBUTTON, 0, 0, 0, 0, s->window,
                      reinterpret_cast<HMENU>((INT_PTR)id), GetModuleHandleW(nullptr), nullptr);
    };
    button(s->closeLabel, kClose); button(s->previousLabel, kPrevious); button(s->nextLabel, kNext);
    s->label = CreateWindowExW(0, L"STATIC", L"", WS_CHILD | WS_VISIBLE, 0, 0, 0, 0, s->window, nullptr, GetModuleHandleW(nullptr), nullptr);
    const HFONT font = (HFONT)GetStockObject(DEFAULT_GUI_FONT);
    EnumChildWindows(s->window, [](HWND child, LPARAM f) { SendMessageW(child, WM_SETFONT, f, TRUE); return TRUE; }, (LPARAM)font);
    Layout(s);
    state->active = s;
    const HWND window = s->window;
    // A cancelled call (or a session reset) closes the viewer; the window message hops to the UI thread.
    result.OnCancel([window] { PostMessageW(window, kCancel, 0, 0); });
    EnableWindow(parent, FALSE);
    ShowWindow(window, SW_SHOW);
    SetForegroundWindow(window);
    SetFocus(window);
    // Load the document asynchronously (Windows.Data.Pdf); the completions post to the window.
    auto invalid = [window] {
      auto *text = new std::string("Invalid, password-protected PDF or page outside document");
      if (!PostMessageW(window, kFailed, 0, (LPARAM)text)) delete text;
    };
    try {
      winrt::Windows::Storage::StorageFile::GetFileFromPathAsync(file.wstring())
          .Completed([window, invalid](const winrt::Windows::Foundation::IAsyncOperation<winrt::Windows::Storage::StorageFile> &opened,
                                       winrt::Windows::Foundation::AsyncStatus) {
            try {
              pdf::PdfDocument::LoadFromFileAsync(opened.GetResults())
                  .Completed([window, invalid](const winrt::Windows::Foundation::IAsyncOperation<pdf::PdfDocument> &loadedOp,
                                               winrt::Windows::Foundation::AsyncStatus) {
                    try {
                      auto document = loadedOp.GetResults();
                      if (document.IsPasswordProtected()) { invalid(); return; }
                      auto *loaded = new Loaded{document};
                      if (!PostMessageW(window, kLoaded, 0, (LPARAM)loaded)) delete loaded;
                    } catch (...) { invalid(); }
                  });
            } catch (...) { invalid(); }
          });
    } catch (...) { invalid(); }
  }
};
} // namespace

void PdfViewPlugin(const dotnative::PluginRegistrar &registrar) {
  auto viewer = std::make_shared<Viewer>(static_cast<HWND>(registrar.NativeWindow()));
  DotNative::PdfView::RegisterPdfViewApi(registrar, viewer);
  registrar.Channel(DotNative::PdfView::PdfViewApiContract.name, DotNative::PdfView::PdfViewApiContract.version)
      .OnReset = [viewer] { viewer->Reset(); };
}
