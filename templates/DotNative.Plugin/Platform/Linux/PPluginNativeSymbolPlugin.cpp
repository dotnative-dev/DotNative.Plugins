#include "PluginTemplate.Contracts.g.hpp"
#include <sys/utsname.h>

namespace {
class SystemInfo final : public DotNative::Generated::PPluginNativeSymbolInfo {
public:
    std::string read() override {
        utsname info{};
        if (uname(&info) != 0)
            throw dotnative::ChannelError("os_error", "uname failed");
        return std::string(info.sysname) + ": " + info.release;
    }
};
}

void PPluginNativeSymbolPlugin(const dotnative::PluginRegistrar& registrar) {
    DotNative::Generated::RegisterPPluginNativeSymbolInfo(registrar, std::make_shared<SystemInfo>());
}
