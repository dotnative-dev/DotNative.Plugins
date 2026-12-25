#include <gtk/gtk.h>
#include <DotNativePlugins.hpp>
#include "DotNative.Share.Contracts.g.hpp"
#include <memory>
#include <optional>
#include <string>
namespace {
// Implements the generated ShareApi (DotNative.Share.Contracts.g.hpp, generated from ShareContract.cs).
// Linux desktops have no system share sheet, so sharing copies the text to the clipboard
// and completes immediately. The subject has no clipboard equivalent and is ignored.
// Runs on the GTK main thread.
class Sharer final : public DotNative::Share::ShareApi {
public:
  void shareText(const std::string& text, const std::optional<std::string>& subject, dotnative::Completer<void> result) override {
    (void)subject;
    if(text.empty()||text.size()>256000){result.Failure("invalid_argument","Text is required and must be at most 256 KB");return;}
    GdkDisplay* display=gdk_display_get_default();
    if(!display){result.Failure("share_unavailable","No display is available to share to.");return;}
    gdk_clipboard_set_text(gdk_display_get_clipboard(display),text.c_str());
    result.Success();
  }
};
}
void SharePlugin(const dotnative::PluginRegistrar& registrar) {
  DotNative::Share::RegisterShareApi(registrar,std::make_shared<Sharer>());
}
