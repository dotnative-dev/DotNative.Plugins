import UIKit

/// Implements the generated `ShareApi` (see DotNative.Share.Contracts.g.swift, generated from ShareContract.cs).
@MainActor final class SharePlugin: ShareApi {
    private static var instance: SharePlugin?
    private var presentation: UIActivityViewController?
    static func register() {
        guard instance == nil else { return }
        let plugin = SharePlugin()
        instance = plugin
        ShareApiChannel.register(plugin)
    }

    /// One open share sheet. The continuation is resumed at most once, by whichever of the sheet's
    /// completion and task cancellation comes first.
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
            throw ChannelFailure("invalid_argument", "Text and an active presenter are required")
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
                let sheet = UIActivityViewController(
                    activityItems: [text], applicationActivities: nil)
                if let subject = subject {
                    sheet.setValue(subject, forKey: "subject")
                }
                if let popover = sheet.popoverPresentationController {
                    popover.sourceView = presenter.view
                    popover.sourceRect = CGRect(
                        x: presenter.view.bounds.midX, y: presenter.view.bounds.midY, width: 1,
                        height: 1)
                    popover.permittedArrowDirections = []
                }
                presentation = sheet
                sheet.completionWithItemsHandler = { [weak self] _, _, _, _ in
                    Task { @MainActor in
                        self?.presentation = nil
                        pending.finish()
                    }
                }
                presenter.present(sheet, animated: true)
            }
        } onCancel: {
            Task { @MainActor [weak self] in
                self?.presentation?.dismiss(animated: true)
                self?.presentation = nil
                pending.finish()
            }
        }
    }
}
