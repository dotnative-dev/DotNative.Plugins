import AVKit
import Foundation
import UIKit

@MainActor final class VideoPlayerPlugin: VideoApi {
    private static let instance = VideoPlayerPlugin()
    private var player: AVPlayerViewController?

    static func register() {
        VideoApiChannel.register(instance)
        NativeChannels.channel(VideoApiChannel.contract.name).onReset = { instance.dismiss() }
    }

    func `open`(uri: String) async throws {
        try Task.checkCancellation()
        guard let url = URL(string: uri),
            ["file", "https", "http"].contains(url.scheme?.lowercased() ?? "")
        else {
            throw ChannelFailure("invalid_uri", "A file, HTTP or HTTPS URI is required")
        }
        dismiss()
        guard let presenter = NativeChannels.presenter else {
            throw ChannelFailure("unavailable", "No active view controller is available")
        }
        let controller = AVPlayerViewController()
        controller.player = AVPlayer(url: url)
        player = controller
        presenter.present(controller, animated: true) { [weak self] in
            if self?.player === controller { controller.player?.play() }
        }
    }

    func close() async throws { dismiss() }

    private func dismiss() {
        player?.player?.pause()
        player?.dismiss(animated: false)
        player = nil
    }
}
