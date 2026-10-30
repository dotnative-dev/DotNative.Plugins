#define NOMINMAX
#include "NativeFilePickerFiles.hpp"
#include <DotNativePlugins.hpp>
#include <memory>
#include <mutex>
#include <shobjidl.h>
#include <thread>
#include <windows.h>
#pragma comment(lib, "ole32.lib")
#pragma comment(lib, "uuid.lib")
#pragma comment(lib, "user32.lib")
namespace {
constexpr UINT CancelMessage = WM_APP + 17;
constexpr UINT_PTR CancelTimer = 1;
struct Pick {
    int64_t operation;
    std::shared_ptr<dotnative::Reply> reply;
    bool cancelled = false;
    HWND messages = nullptr;
    std::vector<std::shared_ptr<dotnative::Reply>> cancellationReplies;
};
struct State {
    std::mutex mutex;
    dotnative_file_picker::Files files;
    std::shared_ptr<Pick> active;
    HWND parent = nullptr;
};
void Cancel(const std::shared_ptr<Pick>& pick) {
    pick->cancelled = true;
    if (pick->messages) PostMessageW(pick->messages, CancelMessage, 0, 0);
}
LRESULT CALLBACK Messages(HWND window, UINT message, WPARAM w, LPARAM l) {
    if (message == WM_NCCREATE) {
        auto create = reinterpret_cast<CREATESTRUCTW*>(l);
        SetWindowLongPtrW(window, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(create->lpCreateParams));
    }
    if (message == CancelMessage || (message == WM_TIMER && w == CancelTimer)) {
        auto dialog = reinterpret_cast<IFileOpenDialog*>(GetWindowLongPtrW(window, GWLP_USERDATA));
        // Show may pump messages while the shell is still constructing its window.
        // Close can fail at that point; keep cancellation pending until it can close.
        if (dialog && FAILED(dialog->Close(HRESULT_FROM_WIN32(ERROR_CANCELLED))))
            SetTimer(window, CancelTimer, 50, nullptr);
        else
            KillTimer(window, CancelTimer);
        return 0;
    }
    return DefWindowProcW(window, message, w, l);
}
void Show(std::shared_ptr<State> state, std::shared_ptr<Pick> pick) {
    const auto init = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    IFileOpenDialog* dialog = nullptr;
    HWND messages = nullptr;
    HRESULT hr = init;
    std::filesystem::path selected;
    if (SUCCEEDED(hr)) hr = CoCreateInstance(CLSID_FileOpenDialog, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&dialog));
    if (SUCCEEDED(hr)) {
        static std::once_flag registered;
        std::call_once(registered, [] {
            WNDCLASSW wc{};
            wc.lpfnWndProc = Messages;
            wc.hInstance = GetModuleHandleW(nullptr);
            wc.lpszClassName = L"DotNativeFilePickerCancellation";
            RegisterClassW(&wc);
        });
        messages = CreateWindowW(L"DotNativeFilePickerCancellation", L"", 0, 0, 0, 0, 0,
                                 HWND_MESSAGE, nullptr, GetModuleHandleW(nullptr), dialog);
        if (!messages) hr = HRESULT_FROM_WIN32(GetLastError());
        FILEOPENDIALOGOPTIONS options{};
        if (SUCCEEDED(hr)) hr = dialog->GetOptions(&options);
        if (SUCCEEDED(hr)) hr = dialog->SetOptions(options | FOS_FORCEFILESYSTEM | FOS_FILEMUSTEXIST);
        if (SUCCEEDED(hr)) hr = dialog->SetTitle(L"Select a file");
        {
            std::lock_guard<std::mutex> lock(state->mutex);
            pick->messages = messages;
            if (pick->cancelled) hr = HRESULT_FROM_WIN32(ERROR_CANCELLED);
        }
        if (SUCCEEDED(hr)) hr = dialog->Show(IsWindow(state->parent) ? state->parent : nullptr);
        if (SUCCEEDED(hr)) {
            IShellItem* item = nullptr;
            hr = dialog->GetResult(&item);
            PWSTR path = nullptr;
            if (SUCCEEDED(hr)) hr = item->GetDisplayName(SIGDN_FILESYSPATH, &path);
            if (SUCCEEDED(hr) && path) selected = path;
            if (path) CoTaskMemFree(path);
            if (item) item->Release();
        }
    }
    dotnative::Value result;
    std::string error;
    std::vector<std::shared_ptr<dotnative::Reply>> cancellations;
    {
        std::lock_guard<std::mutex> lock(state->mutex);
        pick->messages = nullptr;
        if (!pick->cancelled && SUCCEEDED(hr)) {
            try { result = state->files.Add(selected); }
            catch (const std::exception& e) { error = e.what(); }
        } else if (!pick->cancelled && hr != HRESULT_FROM_WIN32(ERROR_CANCELLED)) {
            error = "Windows could not open the file dialog (HRESULT " + std::to_string(hr) + ").";
        }
        if (state->active == pick) state->active.reset();
        cancellations.swap(pick->cancellationReplies);
    }
    if (messages) DestroyWindow(messages);
    if (dialog) dialog->Release();
    if (SUCCEEDED(init)) CoUninitialize();
    if (error.empty()) pick->reply->Success(result);
    else pick->reply->Error("picker_failed", error);
    // Acknowledging cancellation only after the modal window has closed permits immediate reuse.
    for (const auto& reply : cancellations) reply->Success();
}
} // namespace
void FilePickerPlugin(const dotnative::PluginRegistrar& registrar) {
    auto state = std::make_shared<State>();
    state->parent = static_cast<HWND>(registrar.NativeWindow());
    auto& channel = registrar.Channel("dotnative.file-picker");
    channel.OnReset = [state] {
        std::lock_guard<std::mutex> lock(state->mutex);
        if (state->active) Cancel(state->active);
        state->files.Reset();
    };
    channel.Handle("pick", [state](const dotnative::Value& args, std::shared_ptr<dotnative::Reply> reply) {
        auto operation = std::get<int64_t>(args.As<dotnative::Value::Map>().at("operation").data);
        auto pick = std::make_shared<Pick>();
        pick->operation = operation; pick->reply = reply;
        {
            std::lock_guard<std::mutex> lock(state->mutex);
            if (state->active) { reply->Error("busy", "A file picker is already open."); return; }
            if (!IsWindow(state->parent)) state->parent = GetActiveWindow();
            state->active = pick;
        }
        reply->OnCancel = [state, weak = std::weak_ptr<Pick>(pick)] {
            std::lock_guard<std::mutex> lock(state->mutex);
            if (auto current = weak.lock()) Cancel(current);
        };
        try { std::thread(Show, state, pick).detach(); }
        catch (const std::exception& e) {
            std::lock_guard<std::mutex> lock(state->mutex);
            state->active.reset(); reply->Error("unavailable", e.what());
        }
    });
    channel.Handle("cancelPick", [state](const dotnative::Value& args, std::shared_ptr<dotnative::Reply> reply) {
        auto operation = std::get<int64_t>(args.As<dotnative::Value::Map>().at("operation").data);
        std::lock_guard<std::mutex> lock(state->mutex);
        if (state->active && state->active->operation == operation) {
            state->active->cancellationReplies.push_back(reply);
            Cancel(state->active);
        } else reply->Success();
    });
    for (const auto* method : {"openRead", "read", "closeStream", "releaseFile"})
        channel.Handle(method, [state, method](const auto& args, auto reply) {
            std::lock_guard<std::mutex> lock(state->mutex);
            state->files.Perform(method, args, reply);
        });
}
