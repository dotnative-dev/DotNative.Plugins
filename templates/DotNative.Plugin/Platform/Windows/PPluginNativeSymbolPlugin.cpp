#include "PluginTemplate.Contracts.g.hpp"
#include <windows.h>

namespace {
class SystemInfo final : public DotNative::Generated::PPluginNativeSymbolInfo {
public:
    std::string read() override {
        return "Windows: pid=" + std::to_string(GetCurrentProcessId());
    }
};
}

void PPluginNativeSymbolPlugin(const dotnative::PluginRegistrar& registrar) {
    DotNative::Generated::RegisterPPluginNativeSymbolInfo(registrar, std::make_shared<SystemInfo>());
}
