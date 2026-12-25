#define NOMINMAX
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <DotNativePlugins.hpp>
#include "DotNative.Toast.Contracts.g.hpp"
#include <algorithm>
#include <memory>
#include <string>
#pragma comment(lib,"user32.lib")
#pragma comment(lib,"gdi32.lib")
namespace {
constexpr UINT_PTR kTimer = 1;
constexpr UINT kDurationMs = 2000;
constexpr wchar_t kClass[] = L"DotNativeToast";
// The toast is a small owned popup window (no activation, no taskbar button, no focus change)
// centered over the host window, like the mobile toast: shown on the UI thread, gone after about
// two seconds, dismissed sooner by a click. `current` is the one toast on screen; a new show
// replaces it. The owner relationship keeps it above the host window only and destroys it with it.
struct ToastWindow { HWND window=nullptr; std::wstring text; HFONT font=nullptr; RECT textRect{}; int radius=10; };
// UI thread only. The window procedure clears it when the toast goes away.
HWND g_current=nullptr;
struct State { HWND parent=nullptr; };
void Dismiss() {
 if(g_current&&IsWindow(g_current))DestroyWindow(g_current);
 g_current=nullptr;
}
std::wstring Widen(const std::string& utf8) {
 if(utf8.empty())return {};
 int n=MultiByteToWideChar(CP_UTF8,0,utf8.data(),static_cast<int>(utf8.size()),nullptr,0);
 if(n<=0)return {};
 std::wstring out(static_cast<size_t>(n),L'\0');
 MultiByteToWideChar(CP_UTF8,0,utf8.data(),static_cast<int>(utf8.size()),out.data(),n);
 return out;
}
bool Blank(const std::wstring& text) {
 return std::all_of(text.begin(),text.end(),[](wchar_t c){return iswspace(c)!=0;});
}
int Scale(int value,UINT dpi) { return MulDiv(value,static_cast<int>(dpi),96); }
void Draw(HWND window,HDC dc,const ToastWindow* toast) {
 if(!toast)return;
 RECT client;GetClientRect(window,&client);
 HBRUSH background=CreateSolidBrush(RGB(246,246,246));FillRect(dc,&client,background);DeleteObject(background);
 SetBkMode(dc,TRANSPARENT);SetTextColor(dc,RGB(128,128,128));
 HGDIOBJ old=SelectObject(dc,toast->font);
 RECT rect=toast->textRect;
 DrawTextW(dc,toast->text.c_str(),static_cast<int>(toast->text.size()),&rect,DT_WORDBREAK|DT_NOPREFIX|DT_END_ELLIPSIS|DT_CENTER);
 SelectObject(dc,old);
}
LRESULT CALLBACK Proc(HWND window,UINT message,WPARAM wparam,LPARAM lparam) {
 auto* toast=reinterpret_cast<ToastWindow*>(GetWindowLongPtrW(window,GWLP_USERDATA));
 switch(message) {
  case WM_MOUSEACTIVATE: return MA_NOACTIVATE;
  case WM_ERASEBKGND: return 1;
  case WM_PAINT: {
   PAINTSTRUCT paint;HDC dc=BeginPaint(window,&paint);
   Draw(window,dc,toast);
   EndPaint(window,&paint);return 0;
  }
  case WM_PRINTCLIENT: Draw(window,reinterpret_cast<HDC>(wparam),toast);return 0;
  case WM_TIMER: if(wparam==kTimer){DestroyWindow(window);return 0;} break;
  case WM_LBUTTONDOWN: DestroyWindow(window);return 0;
  case WM_NCDESTROY: {
   KillTimer(window,kTimer);
   if(g_current==window)g_current=nullptr;
   if(toast){SetWindowLongPtrW(window,GWLP_USERDATA,0);if(toast->font)DeleteObject(toast->font);delete toast;}
   break;
  }
 }
 return DefWindowProcW(window,message,wparam,lparam);
}
bool Register() {
 static bool done=false;
 if(done)return true;
 WNDCLASSEXW cls{};cls.cbSize=sizeof(cls);cls.lpfnWndProc=Proc;cls.hInstance=GetModuleHandleW(nullptr);
 cls.hCursor=LoadCursorW(nullptr,MAKEINTRESOURCEW(32512));cls.lpszClassName=kClass;
 if(!RegisterClassExW(&cls)&&GetLastError()!=ERROR_CLASS_ALREADY_EXISTS)return false;
 done=true;return true;
}
// Implements the generated ToastApi (DotNative.Toast.Contracts.g.hpp, generated from ToastContract.cs).
// Everything runs on the UI thread, which owns the window and runs the message loop for the timer.
class Toaster final : public DotNative::Toast::ToastApi {
  std::shared_ptr<State> state;
public:
  explicit Toaster(std::shared_ptr<State> s) : state(std::move(s)) {}
  void show(const std::string& message, dotnative::Completer<void> result) override {
   const std::wstring text=Widen(message);
   if(text.empty()||Blank(text)||text.size()>2000){result.Failure("invalid_argument","A message of at most 2000 characters is required");return;}
   HWND parent=state->parent;
   if(!parent||!IsWindow(parent)||!Register()){result.Failure("invalid_argument","A message and an active window are required");return;}
   Dismiss();
   const UINT dpi=std::max<UINT>(GetDpiForWindow(parent),96);
   auto toast=std::make_unique<ToastWindow>();
   toast->text=text;toast->radius=Scale(10,dpi);
   toast->font=CreateFontW(-Scale(16,dpi),0,0,0,FW_NORMAL,FALSE,FALSE,FALSE,DEFAULT_CHARSET,OUT_DEFAULT_PRECIS,CLIP_DEFAULT_PRECIS,CLEARTYPE_QUALITY,DEFAULT_PITCH|FF_DONTCARE,L"Segoe UI");
   RECT hostClient;GetClientRect(parent,&hostClient);
   const int maxWidth=std::max<int>(40,(hostClient.right-hostClient.left)*8/10);
   const int maxHeight=std::max<int>(40,(hostClient.bottom-hostClient.top)*8/10);
   // Measure the text (word-wrapped, at most 8 lines) with the toast font.
   HDC dc=GetDC(parent);HGDIOBJ old=SelectObject(dc,toast->font);
   TEXTMETRICW metrics{};GetTextMetricsW(dc,&metrics);
   RECT measured{0,0,maxWidth-Scale(32,dpi),0};
   DrawTextW(dc,text.c_str(),static_cast<int>(text.size()),&measured,DT_WORDBREAK|DT_NOPREFIX|DT_CALCRECT|DT_CENTER);
   SelectObject(dc,old);ReleaseDC(parent,dc);
   const int textWidth=std::max<int>(1,measured.right-measured.left);
   const int textHeight=std::min<int>(measured.bottom-measured.top,metrics.tmHeight*8);
   const int padX=Scale(16,dpi),padY=Scale(10,dpi);
   const int width=std::min<int>(textWidth+2*padX,maxWidth),height=std::min<int>(textHeight+2*padY,maxHeight);
   toast->textRect=RECT{padX,padY,width-padX,height-padY};
   POINT center{(hostClient.right-hostClient.left)/2,(hostClient.bottom-hostClient.top)/2};
   ClientToScreen(parent,&center);
   ToastWindow* raw=toast.get();
   HWND window=CreateWindowExW(WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW,kClass,L"",WS_POPUP,center.x-width/2,center.y-height/2,width,height,parent,nullptr,GetModuleHandleW(nullptr),nullptr);
   if(!window){DeleteObject(raw->font);result.Failure("unavailable","Windows could not create the toast window.");return;}
   raw->window=window;
   toast.release();
   SetWindowLongPtrW(window,GWLP_USERDATA,reinterpret_cast<LONG_PTR>(raw));
   HRGN region=CreateRoundRectRgn(0,0,width+1,height+1,2*raw->radius,2*raw->radius);
   if(!SetWindowRgn(window,region,TRUE))DeleteObject(region);
   g_current=window;
   SetTimer(window,kTimer,kDurationMs,nullptr);
   ShowWindow(window,SW_SHOWNOACTIVATE);
   UpdateWindow(window);
   result.Success();
  }
};
}
void ToastPlugin(const dotnative::PluginRegistrar& registrar) {
 auto state=std::make_shared<State>();state->parent=static_cast<HWND>(registrar.NativeWindow());
 DotNative::Toast::RegisterToastApi(registrar,std::make_shared<Toaster>(state));
 auto& channel=registrar.Channel(DotNative::Toast::ToastApiContract.name,DotNative::Toast::ToastApiContract.version);
 channel.OnReset=[]{Dismiss();};
}
