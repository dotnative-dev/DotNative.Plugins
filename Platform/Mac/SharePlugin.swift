import AppKit

/// Implements the generated `ShareApi` (see DotNative.Share.Contracts.g.swift, generated from ShareContract.cs).
@MainActor final class SharePlugin: NSObject, ShareApi, @preconcurrency NSSharingServicePickerDelegate {
    private static var instance: SharePlugin?
    private var picker: NSSharingServicePicker?
    private var pending: Pending?
    static func register() {
        guard instance == nil else { return }
        let plugin = SharePlugin()
        instance = plugin
        ShareApiChannel.register(plugin)
    }

    private override init() {
        super.init()
    }

    /// One open picker. The continuation is resumed at most once, by whichever of the picker's
    /// delegate callback and task cancellation comes first.
    private final class Pending {
        var continuation: CheckedContinuation<Void, Never>?
        func finish() {
            guard let continuation = continuation else { return }
            self.continuation = nil
            continuation.resume()
        }
    }

    func shareText(text: String, subject: String?) async throws {
        guard !text.isEmpty, text.utf8.count <= 256_000, let presenter = NativeChannels.presenter
        else {
            throw ChannelFailure("invalid_argument", "Text and an active window are required")
        }
        let pending = Pending()
        await withTaskCancellationHandler {
            await withCheckedContinuation { (continuation: CheckedContinuation<Void, Never>) in
                pending.continuation = continuation
                // The call was cancelled before this task started.
                if Task.isCancelled {
                    pending.finish()
                    return
                }
                let view = presenter.view
                let picker = NSSharingServicePicker(items: [text])
                picker.delegate = self
                self.picker = picker
                self.pending = pending
                picker.show(relativeTo: view.bounds, of: view, preferredEdge: .minY)
            }
        } onCancel: {
            Task { @MainActor [weak self] in
                self?.picker = nil
                self?.pending = nil
                pending.finish()
            }
        }
    }

    func sharingServicePicker(
        _ sharingServicePicker: NSSharingServicePicker, didChoose service: NSSharingService?
    ) {
        pending?.finish()
        pending = nil
        picker = nil
    }
}
