#define NOMINMAX
#include <windows.h>
#include <shellapi.h>
#include <DotNativePlugins.hpp>
#include "DotNative.MapLauncher.Contracts.g.hpp"
#include "MapLauncherUrl.hpp"
#include <memory>
#include <string>
#pragma comment(lib, "shell32.lib")

namespace {
// Implements the generated MapLauncherApi (DotNative.MapLauncher.Contracts.g.hpp, generated from MapLauncherContract.cs).
// Windows has no Apple Maps; Google Maps opens as a web URL in the default browser.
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
    const std::wstring wide(url.begin(), url.end());  // the URL is ASCII
    const auto opened = reinterpret_cast<INT_PTR>(
        ShellExecuteW(nullptr, L"open", wide.c_str(), nullptr, nullptr, SW_SHOWNORMAL));
    if (opened <= 32) {
      result.Failure("map_unavailable", "Google Maps could not be opened");
      return;
    }
    result.Success();
  }
};
}  // namespace

void MapLauncherPlugin(const dotnative::PluginRegistrar& registrar) {
  DotNative::MapLauncher::RegisterMapLauncherApi(registrar, std::make_shared<Launcher>());
}
