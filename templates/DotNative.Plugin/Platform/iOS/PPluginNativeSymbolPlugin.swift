import UIKit

@MainActor final class PPluginNativeSymbolPlugin: PPluginNativeSymbolInfo {
    static func register() {
        PPluginNativeSymbolInfoChannel.register(PPluginNativeSymbolPlugin())
    }

    func read() -> String {
        "iOS: " + UIDevice.current.systemVersion
    }
}
