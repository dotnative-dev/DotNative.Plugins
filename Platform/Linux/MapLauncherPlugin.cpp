#include <gio/gio.h>
#include <DotNativePlugins.hpp>
#include "DotNative.MapLauncher.Contracts.g.hpp"
#include "MapLauncherUrl.hpp"
#include <memory>
#include <string>

namespace {
// Implements the generated MapLauncherApi (DotNative.MapLauncher.Contracts.g.hpp, generated from MapLauncherContract.cs).
// Linux has no Apple Maps; Google Maps opens as a web URL through the desktop's default handler.
class Launcher final : public DotNative::MapLauncher::MapLauncherApi {
public:
  void installed(dotnative::Completer<std::vector<std::string>> result) override {
    result.Success({"google"});
  }
  void showMarker(const std::string& map, double latitude, double longitude,
                  const std::string& title, dotnative::Completer<void> result) override {
    const char* problem = dotnative_map_launcher::Validate(map, latitude, longitude, title);
    if (problem) {
      result.Failure("invalid_argument", problem);
      return;
    }
    const std::string url = dotnative_map_launcher::GoogleMarkerUrl(latitude, longitude);
    GError* error = nullptr;
    const gboolean opened = g_app_info_launch_default_for_uri(url.c_str(), nullptr, &error);
    if (!opened) {
      const std::string message =
          error && error->message ? error->message : "Google Maps could not be opened";
      if (error) g_error_free(error);
      result.Failure("map_unavailable", message);
      return;
    }
    result.Success();
  }
};
}  // namespace

void MapLauncherPlugin(const dotnative::PluginRegistrar& registrar) {
  DotNative::MapLauncher::RegisterMapLauncherApi(registrar, std::make_shared<Launcher>());
}
