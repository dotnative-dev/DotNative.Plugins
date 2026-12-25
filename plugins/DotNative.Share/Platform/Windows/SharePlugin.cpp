#define NOMINMAX
#include <windows.h>
#include <shobjidl.h>
#include <roapi.h>
#include <winrt/base.h>
#include <winrt/Windows.ApplicationModel.DataTransfer.h>
#include <DotNativePlugins.hpp>
#include "DotNative.Share.Contracts.g.hpp"
#include <memory>
#include <optional>
#include <string>
#pragma comment(lib,"ole32.lib")
#pragma comment(lib,"windowsapp.lib")
namespace {
namespace dt = winrt::Windows::ApplicationModel::DataTransfer;
struct Pending { std::wstring text, subject; dotnative::Completer<void> result; };
struct State {
  HWND parent=nullptr;
  std::optional<dt::DataTransferManager> manager;
  std::optional<Pending> pending;
};
std::wstring Wide(const std::string& utf8) {
  if(utf8.empty()) return {};
  const int size=MultiByteToWideChar(CP_UTF8,MB_ERR_INVALID_CHARS,utf8.data(),static_cast<int>(utf8.size()),nullptr,0);
  if(size<=0) throw std::invalid_argument("Text is not valid UTF-8");
  std::wstring wide(size,L'\0');
  MultiByteToWideChar(CP_UTF8,MB_ERR_INVALID_CHARS,utf8.data(),static_cast<int>(utf8.size()),wide.data(),size);
  return wide;
}
// Implements the generated ShareApi (DotNative.Share.Contracts.g.hpp, generated from ShareContract.cs).
// The Windows share UI is the DataTransferManager flyout of the host window
// (IDataTransferManagerInterop::ShowShareUIForWindow). Windows reports no dismissal to the app, so the
// request completes once the system asks for the data to share (the flyout is on screen), not when the
// user closes it.
class Sharer final : public DotNative::Share::ShareApi {
  std::shared_ptr<State> state;
  void Attach() {
    if(state->manager) return;
    auto interop=winrt::get_activation_factory<dt::DataTransferManager,IDataTransferManagerInterop>();
    dt::DataTransferManager manager{nullptr};
    winrt::check_hresult(interop->GetForWindow(state->parent,winrt::guid_of<dt::DataTransferManager>(),winrt::put_abi(manager)));
    std::weak_ptr<State> weak=state;
    // Registered once per window; it stays for the life of the session (there is one host window).
    manager.DataRequested([weak](const dt::DataTransferManager&,const dt::DataRequestedEventArgs& args){
      auto state=weak.lock();
      if(!state) return;
      if(!state->pending){ args.Request().FailWithDisplayText(L"Nothing to share."); return; }
      auto pending=std::move(*state->pending);state->pending.reset();
      auto data=args.Request().Data();
      data.Properties().Title(pending.subject.empty()?winrt::hstring(L"Share"):winrt::hstring(pending.subject));
      data.SetText(pending.text);
      pending.result.Success();
    });
    state->manager=manager;
  }
public:
  explicit Sharer(std::shared_ptr<State> s) : state(std::move(s)) {}
  void shareText(const std::string& text, const std::optional<std::string>& subject, dotnative::Completer<void> result) override {
    if(text.empty()||text.size()>256000){result.Failure("invalid_argument","Text and an active window are required");return;}
    if(!state->parent||!IsWindow(state->parent)){result.Failure("unavailable","No active desktop window.");return;}
    const auto init=CoInitializeEx(nullptr,COINIT_APARTMENTTHREADED);
    // Left initialized on purpose: the DataRequested callback arrives later on this thread.
    if(FAILED(init)&&init!=RPC_E_CHANGED_MODE){result.Failure("share_unavailable","Cannot initialize Windows sharing.");return;}
    try {
      Pending pending{Wide(text),subject?Wide(*subject):std::wstring(),result};
      // A new request supersedes one whose flyout never asked for data.
      if(state->pending){auto old=std::move(*state->pending);state->pending.reset();old.result.Success();}
      Attach();
      state->pending=std::move(pending);
      result.OnCancel([state=this->state]{state->pending.reset();});
      auto interop=winrt::get_activation_factory<dt::DataTransferManager,IDataTransferManagerInterop>();
      const HRESULT hr=interop->ShowShareUIForWindow(state->parent);
      if(FAILED(hr)){state->pending.reset();result.Failure("share_unavailable","Windows could not show the share UI.");}
    } catch(const winrt::hresult_error& e) {
      state->pending.reset();result.Failure("share_unavailable",winrt::to_string(e.message()));
    } catch(const std::exception& e) {
      state->pending.reset();result.Failure("share_unavailable",e.what());
    }
  }
};
}
void SharePlugin(const dotnative::PluginRegistrar& registrar) {
  auto state=std::make_shared<State>();state->parent=static_cast<HWND>(registrar.NativeWindow());
  DotNative::Share::RegisterShareApi(registrar,std::make_shared<Sharer>(state));
  auto& channel=registrar.Channel(DotNative::Share::ShareApiContract.name,DotNative::Share::ShareApiContract.version);
  channel.OnReset=[state]{state->pending.reset();};
}
