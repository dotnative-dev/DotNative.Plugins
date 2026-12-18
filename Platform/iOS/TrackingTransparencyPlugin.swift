import AdSupport
import AppTrackingTransparency
import UIKit

@MainActor final class TrackingTransparencyPlugin: TrackingApi {
    static func register() { TrackingApiChannel.register(TrackingTransparencyPlugin()) }

    func status() async throws -> String {
        guard #available(iOS 14, *) else { return "notSupported" }
        return Self.name(ATTrackingManager.trackingAuthorizationStatus)
    }

    func advertisingIdentifier() async throws -> String {
        ASIdentifierManager.shared().advertisingIdentifier.uuidString
    }

    func request() async throws -> String {
        guard #available(iOS 14, *) else { return "notSupported" }
        while ATTrackingManager.trackingAuthorizationStatus == .notDetermined {
            try Task.checkCancellation()
            if UIApplication.shared.applicationState != .active {
                for await _ in NotificationCenter.default.notifications(
                    named: UIApplication.didBecomeActiveNotification)
                {
                    break
                }
                continue
            }
            let result = await ATTrackingManager.requestTrackingAuthorization()
            try Task.checkCancellation()
            if result != .denied || ATTrackingManager.trackingAuthorizationStatus != .notDetermined
            {
                return Self.name(result)
            }
            // Another system prompt may still own the active scene.
            if UIApplication.shared.applicationState == .active { return "notDetermined" }
        }
        return Self.name(ATTrackingManager.trackingAuthorizationStatus)
    }

    @available(iOS 14, *)
    private static func name(_ status: ATTrackingManager.AuthorizationStatus) -> String {
        switch status {
        case .notDetermined: return "notDetermined"
        case .restricted: return "restricted"
        case .denied: return "denied"
        case .authorized: return "authorized"
        @unknown default: return "notSupported"
        }
    }
}
