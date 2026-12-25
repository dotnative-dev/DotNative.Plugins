import GoogleMobileAds
import UIKit
import UserMessagingPlatform

#if !DOTNATIVE_SHARED_SDK
@_silgen_name("dotnative_register_platform_view")
private func registerAdsView(
    _ name: UnsafePointer<CChar>, _ length: Int,
    _ create: @convention(c) (UInt32, UnsafeMutableRawPointer?) -> UnsafeMutableRawPointer?,
    _ detach: (
        @convention(c) (UInt32, UnsafeMutableRawPointer?, UnsafeMutableRawPointer?) -> Void
    )?,
    _ rebind: (
        @convention(c) (UInt32, UInt32, UnsafeMutableRawPointer?, UnsafeMutableRawPointer?) -> Void
    )?,
    _ context: UnsafeMutableRawPointer?
) -> Int32
#endif

/// Completion of an operation that waits for the Google SDK. It resumes its continuation at
/// most once: by the SDK callback, by `fail`, or by cancellation (`cancel`).
@MainActor private final class Pending<T> {
    private var continuation: CheckedContinuation<T, Error>?
    private(set) var cancelled = false
    func attach(_ continuation: CheckedContinuation<T, Error>) {
        if cancelled {
            continuation.resume(throwing: CancellationError())
        } else {
            self.continuation = continuation
        }
    }
    func succeed(_ value: T) {
        guard let continuation else { return }
        self.continuation = nil
        continuation.resume(returning: value)
    }
    func fail(_ error: Error) {
        guard let continuation else { return }
        self.continuation = nil
        continuation.resume(throwing: error)
    }
    /// The caller cancelled: nobody receives the result any more.
    func cancel() {
        cancelled = true
        fail(CancellationError())
    }
}

@MainActor private protocol FailablePending: AnyObject { func fail(_ error: Error) }
extension Pending: FailablePending {}

/// Implements the generated `AdsPlacementsApi` (see DotNative.GoogleMobileAds.Contracts.g.swift, generated from
/// AdsContracts.cs). Requests and SDK callbacks run on the main actor. The banner platform views
/// (`dotnative.ads.banner.N`) are registered by hand below: they are not part of the contract.
@MainActor final class PlacementAdsPlugin: AdsPlacementsApi {
    fileprivate static var instance: PlacementAdsPlugin?
    @MainActor private final class Entry {
        let id: String
        let slot: Int
        var banner: BannerView?
        var appOpen: AppOpenAd?
        var bannerDelegate: PlacementBannerDelegate?
        var fullscreenDelegate: PlacementFullScreenDelegate?
        var showing = false
        var loadReply: FailablePending?
        var showReply: Pending<Void>?
        var disposals: [Pending<Void>] = []
        init(_ id: String, slot: Int = -1) {
            self.id = id
            self.slot = slot
        }
    }
    private var entries: [String: Entry] = [:]
    private var slots: [Entry?] = Array(repeating: nil, count: 16)
    private var configured = false
    private var underAge = false
    private var consentBusy = false
    private var consentUpdated = false
    private var initialized = false
    private var registered = true
    private var backgroundObserver: NSObjectProtocol?
    static func register() { if instance == nil { instance = PlacementAdsPlugin() } }
    private init() {
#if !DOTNATIVE_SHARED_SDK
        for slot in 0..<16 {
            let name = "dotnative.ads.banner.\(slot)"
            let status = name.withCString {
                registerAdsView(
                    $0, name.utf8.count,
                    { _, context in
                        let address: UInt = MainActor.assumeIsolated {
                            let slot = Int(bitPattern: context) - 1
                            let holder = UIView()
                            if let instance = PlacementAdsPlugin.instance, slot >= 0, slot < 16,
                                let banner = instance.slots[slot]?.banner
                            {
                                banner.removeFromSuperview()
                                banner.frame = holder.bounds
                                banner.autoresizingMask = [.flexibleWidth, .flexibleHeight]
                                holder.addSubview(banner)
                            }
                            return UInt(bitPattern: Unmanaged.passRetained(holder).toOpaque())
                        }
                        return UnsafeMutableRawPointer(bitPattern: address)
                    },
                    { _, view, _ in
                        MainActor.assumeIsolated {
                            if let view {
                                Unmanaged<UIView>.fromOpaque(view).takeUnretainedValue().subviews
                                    .forEach { $0.removeFromSuperview() }
                            }
                        }
                    }, nil, UnsafeMutableRawPointer(bitPattern: slot + 1))
            }
            if status != 0 { registered = false }
        }
#endif
        AdsPlacementsApiChannel.register(self)
        backgroundObserver = NotificationCenter.default.addObserver(
            forName: UIApplication.didEnterBackgroundNotification, object: nil, queue: .main
        ) { [weak self] _ in
            Task { @MainActor in
                guard let self else { return }
                Array(self.entries.values).filter { !$0.showing }.forEach { self.remove($0) }
            }
        }
    }

    func configure(testDevices: [String], underAge: Bool) async throws {
        guard registered else {
            throw ChannelFailure("unavailable", "Banner native slots unavailable")
        }
        guard entries.isEmpty, !consentBusy else {
            throw ChannelFailure("busy", "Configure before loading ads")
        }
        self.underAge = underAge
        MobileAds.shared.requestConfiguration.testDeviceIdentifiers = testDevices
        MobileAds.shared.requestConfiguration.tagForUnderAgeOfConsent =
            self.underAge ? true : nil
        configured = true
    }

    func consentStatus() async throws -> AdConsentStatus { status() }

    func gatherConsent() async throws -> AdConsentStatus {
        guard configured, !consentBusy, let presenter = NativeChannels.presenter else {
            throw ChannelFailure(
                "busy", "Configure first; consent requires an exclusive presenter")
        }
        consentBusy = true
        let flow = Pending<AdConsentStatus>()
        return try await withTaskCancellationHandler {
            try await withCheckedThrowingContinuation { continuation in
                flow.attach(continuation)
                let parameters = RequestParameters()
                parameters.isTaggedForUnderAgeOfConsent = self.underAge
                ConsentInformation.shared.requestConsentInfoUpdate(with: parameters) {
                    [weak self] error in
                    Task { @MainActor in
                        guard let self else { return }
                        if let error {
                            self.consentBusy = false
                            if !flow.cancelled {
                                flow.fail(
                                    ChannelFailure("consent_failed", error.localizedDescription))
                            }
                            return
                        }
                        self.consentUpdated = true
                        if flow.cancelled {
                            self.consentBusy = false
                            return
                        }
                        ConsentForm.loadAndPresentIfRequired(from: presenter) { error in
                            Task { @MainActor in
                                self.consentBusy = false
                                if !flow.cancelled {
                                    if let error {
                                        flow.fail(
                                            ChannelFailure(
                                                "consent_failed", error.localizedDescription))
                                    } else {
                                        flow.succeed(self.status())
                                    }
                                }
                            }
                        }
                    }
                }
            }
        } onCancel: {
            Task { @MainActor in flow.cancel() }
        }
    }

    func privacyOptions() async throws -> AdConsentStatus {
        guard consentUpdated, !consentBusy, let presenter = NativeChannels.presenter else {
            throw ChannelFailure("busy", "Gather consent first")
        }
        guard ConsentInformation.shared.privacyOptionsRequirementStatus == .required else {
            return status()
        }
        consentBusy = true
        let flow = Pending<AdConsentStatus>()
        return try await withTaskCancellationHandler {
            try await withCheckedThrowingContinuation { continuation in
                flow.attach(continuation)
                ConsentForm.presentPrivacyOptionsForm(from: presenter) { error in
                    Task { @MainActor in
                        self.consentBusy = false
                        if !flow.cancelled {
                            if let error {
                                flow.fail(
                                    ChannelFailure("consent_failed", error.localizedDescription))
                            } else {
                                flow.succeed(self.status())
                            }
                        }
                    }
                }
            }
        } onCancel: {
            Task { @MainActor in flow.cancel() }
        }
    }

    func initialize() async throws {
        try allowed()
        await withCheckedContinuation { (continuation: CheckedContinuation<Void, Never>) in
            MobileAds.shared.start { _ in continuation.resume() }
        }
        initialized = true
    }

    func loadBanner(id: String, adUnitId: String) async throws -> Int64 {
        try ready()
        try identifiers(id, adUnitId)
        guard let slot = slots.firstIndex(where: { $0 == nil }),
            let presenter = NativeChannels.presenter
        else {
            throw ChannelFailure("capacity", "At most 16 live banners; a presenter is required")
        }
        // Cancelled before it started: nothing was created yet.
        if Task.isCancelled { throw CancellationError() }
        let entry = Entry(id, slot: slot)
        entries[id] = entry
        slots[slot] = entry
        let load = Pending<Int64>()
        entry.loadReply = load
        let banner = BannerView(adSize: AdSizeLargeBanner)
        entry.banner = banner
        banner.adUnitID = adUnitId
        banner.rootViewController = presenter
        return try await withTaskCancellationHandler {
            try await withCheckedThrowingContinuation { continuation in
                load.attach(continuation)
                let listener = PlacementBannerDelegate { [weak self, weak entry] error in
                    guard let self, let entry, self.entries[id] === entry, entry.loadReply != nil
                    else { return }
                    entry.loadReply = nil
                    if let error {
                        self.remove(entry)
                        load.fail(ChannelFailure("ad_failed", error.localizedDescription))
                    } else {
                        load.succeed(Int64(slot))
                    }
                }
                entry.bannerDelegate = listener
                banner.delegate = listener
                banner.load(Request())
            }
        } onCancel: {
            Task { @MainActor [weak self, weak entry] in
                if let entry { self?.remove(entry) }
            }
        }
    }

    func loadAppOpen(id: String, adUnitId: String) async throws {
        try ready()
        try identifiers(id, adUnitId)
        guard entries.values.filter({ $0.slot < 0 }).count < 4 else {
            throw ChannelFailure("capacity", "At most four cached app-open ads")
        }
        if Task.isCancelled { throw CancellationError() }
        let entry = Entry(id)
        entries[id] = entry
        let load = Pending<Void>()
        entry.loadReply = load
        try await withTaskCancellationHandler {
            try await withCheckedThrowingContinuation {
                (continuation: CheckedContinuation<Void, Error>) in
                load.attach(continuation)
                AppOpenAd.load(with: adUnitId, request: Request()) {
                    [weak self, weak entry] ad, error in
                    Task { @MainActor in
                        guard let self, let entry, self.entries[id] === entry else { return }
                        entry.loadReply = nil
                        if let ad {
                            entry.appOpen = ad
                            load.succeed(())
                        } else {
                            self.remove(entry)
                            load.fail(
                                ChannelFailure(
                                    "ad_failed", error?.localizedDescription ?? "Ad load failed"))
                        }
                    }
                }
            }
        } onCancel: {
            Task { @MainActor [weak self, weak entry] in
                if let entry { self?.remove(entry) }
            }
        }
    }

    func showAppOpen(id: String) async throws {
        try ready()
        guard let entry = entries[id], let ad = entry.appOpen,
            !entries.values.contains(where: { $0.showing }),
            let presenter = NativeChannels.presenter
        else {
            throw ChannelFailure("unavailable", "No eligible app-open ad")
        }
        entry.showing = true
        let show = Pending<Void>()
        entry.showReply = show
        // Google owns the full-screen UI: cancellation suppresses the late completion, disposal
        // waits for dismissal.
        try await withTaskCancellationHandler {
            try await withCheckedThrowingContinuation {
                (continuation: CheckedContinuation<Void, Error>) in
                show.attach(continuation)
                let listener = PlacementFullScreenDelegate { [weak self, weak entry] error in
                    guard let self, let entry else { return }
                    entry.showing = false
                    if let error {
                        entry.showReply?.fail(
                            ChannelFailure("ad_failed", error.localizedDescription))
                    } else {
                        entry.showReply?.succeed(())
                    }
                    self.remove(entry)
                }
                entry.fullscreenDelegate = listener
                ad.fullScreenContentDelegate = listener
                ad.present(from: presenter)
            }
        } onCancel: {
            Task { @MainActor in show.cancel() }
        }
    }

    func dispose(id: String) async throws {
        guard let entry = entries[id] else { return }
        if entry.showing {
            // Wait for the SDK to dismiss the full-screen ad.
            let disposal = Pending<Void>()
            try await withCheckedThrowingContinuation {
                (continuation: CheckedContinuation<Void, Error>) in
                disposal.attach(continuation)
                entry.disposals.append(disposal)
            }
        } else {
            remove(entry)
        }
    }

    private func status() -> AdConsentStatus {
        AdConsentStatus(
            canRequestAds: consentUpdated && ConsentInformation.shared.canRequestAds,
            privacyOptionsRequired: ConsentInformation.shared.privacyOptionsRequirementStatus
                == .required)
    }
    private func allowed() throws {
        guard configured, consentUpdated, !consentBusy, ConsentInformation.shared.canRequestAds
        else {
            throw ChannelFailure("consent_required", "Gather consent before requesting ads")
        }
    }
    private func identifiers(_ id: String, _ unit: String) throws {
        guard !id.isEmpty, id.count <= 64, entries[id] == nil, !unit.isEmpty else {
            throw ChannelFailure("invalid_argument", "Unique id and ad unit required")
        }
    }
    private func ready() throws {
        try allowed()
        guard initialized else {
            throw ChannelFailure("not_initialized", "Initialize after gathering consent")
        }
    }
    private func remove(_ entry: Entry) {
        guard entries[entry.id] === entry else { return }
        entries.removeValue(forKey: entry.id)
        entry.loadReply?.fail(ChannelFailure("cancelled", "Ad load disposed"))
        entry.loadReply = nil
        entry.banner?.delegate = nil
        entry.banner?.removeFromSuperview()
        entry.banner = nil
        entry.bannerDelegate = nil
        entry.appOpen = nil
        entry.fullscreenDelegate = nil
        entry.showReply?.fail(ChannelFailure("cancelled", "Ad disposed"))
        entry.showReply = nil
        if entry.slot >= 0 { slots[entry.slot] = nil }
        entry.disposals.forEach { $0.succeed(()) }
        entry.disposals.removeAll()
    }
}
@MainActor private final class PlacementBannerDelegate: NSObject, BannerViewDelegate {
    let complete: (Error?) -> Void
    init(_ complete: @escaping (Error?) -> Void) { self.complete = complete }
    func bannerViewDidReceiveAd(_ bannerView: BannerView) { complete(nil) }
    func bannerView(_ bannerView: BannerView, didFailToReceiveAdWithError error: Error) {
        complete(error)
    }
}
@MainActor private final class PlacementFullScreenDelegate: NSObject, FullScreenContentDelegate {
    let complete: (Error?) -> Void
    init(_ complete: @escaping (Error?) -> Void) { self.complete = complete }
    func adDidDismissFullScreenContent(_ ad: FullScreenPresentingAd) { complete(nil) }
    func ad(_ ad: FullScreenPresentingAd, didFailToPresentFullScreenContentWithError error: Error) {
        complete(error)
    }
}
