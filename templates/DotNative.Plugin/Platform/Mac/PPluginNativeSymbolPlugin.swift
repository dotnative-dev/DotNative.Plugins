import Foundation

@MainActor final class PPluginNativeSymbolPlugin: PPluginNativeSymbolInfo {
    static func register() {
        PPluginNativeSymbolInfoChannel.register(PPluginNativeSymbolPlugin())
    }

    func read() -> String {
        "macOS: " + ProcessInfo.processInfo.operatingSystemVersionString
    }
}
