import Foundation
import UIKit

@MainActor
final class CameraPlugin: NSObject, CameraApi, UIImagePickerControllerDelegate,
    UINavigationControllerDelegate
{
    private static let instance = CameraPlugin()
    static func register() { CameraApiChannel.register(instance) }
    private var picker: UIImagePickerController?
    private var pending: CheckedContinuation<Data?, Error>?
    private var request: UUID?

    func capturePhoto() async throws -> Data? {
        try Task.checkCancellation()
        guard pending == nil else {
            throw ChannelFailure("busy", "A camera capture is already open")
        }
        guard UIImagePickerController.isSourceTypeAvailable(.camera) else {
            throw ChannelFailure("unavailable", "Camera is unavailable on this device")
        }
        guard let presenter = NativeChannels.presenter else {
            throw ChannelFailure("unavailable", "No active view controller is available")
        }
        let id = UUID()
        return try await withTaskCancellationHandler {
            try await withCheckedThrowingContinuation { continuation in
                let picker = UIImagePickerController()
                picker.sourceType = .camera
                picker.delegate = self
                picker.cameraCaptureMode = .photo
                self.request = id
                self.picker = picker
                self.pending = continuation
                presenter.present(picker, animated: true)
            }
        } onCancel: {
            Task { @MainActor in
                if self.request == id { self.finish(nil, cancelled: true) }
            }
        }
    }

    func imagePickerControllerDidCancel(_ picker: UIImagePickerController) {
        if self.picker === picker { finish(nil) }
    }

    func imagePickerController(
        _ picker: UIImagePickerController,
        didFinishPickingMediaWithInfo info: [UIImagePickerController.InfoKey: Any]
    ) {
        guard self.picker === picker else { return }
        guard let image = info[.originalImage] as? UIImage else {
            finish(nil)
            return
        }
        let maxSide: CGFloat = 512
        let scale = min(1, maxSide / max(image.size.width, image.size.height))
        let size = CGSize(width: image.size.width * scale, height: image.size.height * scale)
        let renderer = UIGraphicsImageRenderer(size: size)
        let data = renderer.jpegData(withCompressionQuality: 0.75) {
            _ in
            image.draw(in: CGRect(origin: .zero, size: size))
        }
        finish(data.count <= 900_000 ? data : nil)
    }

    private func finish(_ data: Data?, cancelled: Bool = false) {
        let continuation = pending
        request = nil
        pending = nil
        picker?.delegate = nil
        picker?.dismiss(animated: true)
        picker = nil
        if cancelled {
            continuation?.resume(throwing: CancellationError())
        } else {
            continuation?.resume(returning: data)
        }
    }
}
