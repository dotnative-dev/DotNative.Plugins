import AppKit

/// Implements the generated `ToastApi` (see DotNative.Toast.Contracts.g.swift, generated from ToastContract.cs).
@MainActor final class ToastPlugin: ToastApi {
    private static var instance: ToastPlugin?
    static func register() {
        if instance == nil {
            let plugin = ToastPlugin()
            instance = plugin
            ToastApiChannel.register(plugin)
        }
    }

    func show(message: String) async throws {
        guard !message.isEmpty, message.count <= 2_000,
            let view = NativeChannels.presenter?.view
        else {
            throw ChannelFailure("invalid_argument", "A message and an active window are required")
        }
        let label = NSTextField(labelWithString: message)
        label.font = .systemFont(ofSize: 16)
        label.textColor = NSColor(white: 0.5, alpha: 1)
        label.maximumNumberOfLines = 8
        label.lineBreakMode = .byTruncatingTail
        let measured = label.sizeThatFits(
            NSSize(width: view.bounds.width * 0.8, height: view.bounds.height * 0.8))
        label.frame = NSRect(x: 10, y: 10, width: measured.width, height: measured.height)
        let toast = NSView(
            frame: NSRect(x: 0, y: 0, width: measured.width + 20, height: measured.height + 20))
        toast.wantsLayer = true
        toast.layer?.backgroundColor = NSColor(white: 0.96, alpha: 1).cgColor
        toast.layer?.cornerRadius = 10
        toast.addSubview(label)
        toast.frame.origin = NSPoint(
            x: view.bounds.midX - toast.frame.width / 2,
            y: view.bounds.midY - toast.frame.height / 2
        )
        view.addSubview(toast)
        DispatchQueue.main.asyncAfter(deadline: .now() + 2) {
            toast.removeFromSuperview()
        }
    }
}
