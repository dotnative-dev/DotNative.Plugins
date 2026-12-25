import GoogleMobileAds
import UIKit

/// Implements the generated `AdsApi` (see DotNative.GoogleMobileAds.Contracts.g.swift, generated from AdsContracts.cs).
/// Requests run on the main actor; the Google SDK calls back on the main thread.
@MainActor final class MobileAdsPlugin: AdsApi {
    private static var instance: MobileAdsPlugin?
    private var appOpen: AppOpenAd?
    private var banner: BannerView?
    private var fullScreen: AdsFullScreen?
    private var bannerDelegate: AdsBanner?

    static func register() {
        if instance == nil { instance = MobileAdsPlugin() }
    }

    private init() {
        PlacementAdsPlugin.register()
        AdsApiChannel.register(self)
    }

    func initialize(applicationId: String?) async throws {
        if let expected = applicationId,
            Bundle.main.object(forInfoDictionaryKey: "GADApplicationIdentifier") as? String
                != expected
        {
            throw ChannelFailure(
                "configuration_mismatch", "AddAdMobAds application ID does not match Info.plist")
        }
        await withCheckedContinuation { (continuation: CheckedContinuation<Void, Never>) in
            MobileAds.shared.start { _ in continuation.resume() }
        }
    }

    func loadAppOpen(adUnitId: String) async throws {
        guard !adUnitId.isEmpty else {
            throw ChannelFailure("invalid_argument", "An ad unit id is required")
        }
        let ad: AppOpenAd = try await withCheckedThrowingContinuation { continuation in
            AppOpenAd.load(with: adUnitId, request: Request()) { ad, error in
                if let ad {
                    continuation.resume(returning: ad)
                } else {
                    continuation.resume(
                        throwing: ChannelFailure(
                            "ad_failed", error?.localizedDescription ?? "The ad did not load"))
                }
            }
        }
        appOpen = ad
    }

    func showAppOpen() async throws {
        guard let ad = appOpen,
            let controller = NativeChannels.presenter?.view.window?.rootViewController
        else {
            throw ChannelFailure("unavailable", "No app-open ad is loaded")
        }
        appOpen = nil
        try await withCheckedThrowingContinuation {
            (continuation: CheckedContinuation<Void, Error>) in
            let screen = AdsFullScreen(continuation)
            fullScreen = screen
            ad.fullScreenContentDelegate = screen
            ad.present(from: controller)
        }
    }

    func showBanner(adUnitId: String) async throws {
        guard !adUnitId.isEmpty, let window = NativeChannels.presenter?.view.window,
            let controller = window.rootViewController
        else {
            throw ChannelFailure("invalid_argument", "An ad unit id and a window are required")
        }
        removeBanner()
        let view = BannerView(adSize: AdSizeLargeBanner)
        view.adUnitID = adUnitId
        view.rootViewController = controller
        try await withCheckedThrowingContinuation {
            (continuation: CheckedContinuation<Void, Error>) in
            let bannerDelegate = AdsBanner(continuation) { [weak self] in self?.removeBanner() }
            self.bannerDelegate = bannerDelegate
            view.delegate = bannerDelegate
            view.translatesAutoresizingMaskIntoConstraints = false
            window.addSubview(view)
            NSLayoutConstraint.activate([
                view.centerXAnchor.constraint(equalTo: window.centerXAnchor),
                view.bottomAnchor.constraint(equalTo: window.safeAreaLayoutGuide.bottomAnchor),
            ])
            self.banner = view
            view.load(Request())
        }
    }

    func hideBanner() async throws {
        removeBanner()
    }

    private func removeBanner() {
        banner?.removeFromSuperview()
        banner = nil
    }
}

/// Completes a call exactly once, from whichever SDK callback comes first.
private final class OneShot: @unchecked Sendable {
    private let lock = NSLock()
    private var continuation: CheckedContinuation<Void, Error>?
    init(_ continuation: CheckedContinuation<Void, Error>) { self.continuation = continuation }

    func finish(_ error: Error?) {
        lock.lock()
        let pending = continuation
        continuation = nil
        lock.unlock()
        if let error { pending?.resume(throwing: error) } else { pending?.resume() }
    }
}

private final class AdsFullScreen: NSObject, FullScreenContentDelegate {
    private let completion: OneShot
    init(_ continuation: CheckedContinuation<Void, Error>) {
        completion = OneShot(continuation)
    }

    func adDidDismissFullScreenContent(_ ad: FullScreenPresentingAd) {
        completion.finish(nil)
    }

    func ad(
        _ ad: FullScreenPresentingAd, didFailToPresentFullScreenContentWithError error: Error
    ) {
        completion.finish(ChannelFailure("ad_failed", error.localizedDescription))
    }
}

private final class AdsBanner: NSObject, BannerViewDelegate {
    private let completion: OneShot
    private let failed: () -> Void
    init(_ continuation: CheckedContinuation<Void, Error>, failed: @escaping () -> Void) {
        completion = OneShot(continuation)
        self.failed = failed
    }

    func bannerViewDidReceiveAd(_ bannerView: BannerView) {
        completion.finish(nil)
    }

    func bannerView(_ bannerView: BannerView, didFailToReceiveAdWithError error: Error) {
        let message = error.localizedDescription
        Task { @MainActor in
            failed()
            completion.finish(ChannelFailure("ad_failed", message))
        }
    }
}
