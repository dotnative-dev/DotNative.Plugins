import AVFoundation
import CoreLocation
import Foundation
@preconcurrency import UserNotifications

@MainActor
final class PermissionsPlugin: NSObject, PermissionApi, @preconcurrency CLLocationManagerDelegate {
    private var locationManager: CLLocationManager?
    private var reply: CheckedContinuation<String, Error>?
    private var requestId: UUID?

    static func register() { PermissionApiChannel.register(PermissionsPlugin()) }

    func check(permission: String) async throws -> String {
        switch permission {
        case "camera", "microphone":
            return Self.status(
                AVCaptureDevice.authorizationStatus(for: permission == "camera" ? .video : .audio))
        case "location": return locationStatus(currentLocationStatus())
        case "notifications":
            let settings = await UNUserNotificationCenter.current().notificationSettings()
            switch settings.authorizationStatus {
            case .authorized, .provisional, .ephemeral: return "granted"
            case .notDetermined: return "notDetermined"
            default: return "denied"
            }
        default: throw ChannelFailure("invalid_permission", "Unknown permission")
        }
    }

    func request(permission: String) async throws -> String {
        try Task.checkCancellation()
        switch permission {
        case "camera", "microphone":
            _ = await AVCaptureDevice.requestAccess(for: permission == "camera" ? .video : .audio)
            return try await check(permission: permission)
        case "notifications":
            do {
                let granted = try await UNUserNotificationCenter.current().requestAuthorization(
                    options: [.alert, .sound, .badge])
                return granted ? "granted" : "denied"
            } catch { throw ChannelFailure("permission_failed", error.localizedDescription) }
        case "location":
            let current = currentLocationStatus()
            if current != .notDetermined { return locationStatus(current) }
            guard reply == nil else {
                throw ChannelFailure("busy", "Location permission request pending")
            }
            let id = UUID()
            return try await withTaskCancellationHandler {
                try await withCheckedThrowingContinuation { continuation in
                    let manager = CLLocationManager()
                    locationManager = manager
                    reply = continuation
                    requestId = id
                    manager.delegate = self
                    manager.requestWhenInUseAuthorization()
                }
            } onCancel: {
                Task { @MainActor in
                    if self.requestId == id { self.finish(.failure(CancellationError())) }
                }
            }
        default: throw ChannelFailure("invalid_permission", "Unknown permission")
        }
    }

    func locationManagerDidChangeAuthorization(_ manager: CLLocationManager) {
        guard manager === locationManager, manager.authorizationStatus != .notDetermined else {
            return
        }
        finish(.success(locationStatus(manager.authorizationStatus)))
    }

    private func finish(_ result: Result<String, Error>) {
        locationManager?.delegate = nil
        locationManager = nil
        requestId = nil
        let continuation = reply
        reply = nil
        continuation?.resume(with: result)
    }

    private func locationStatus(_ status: CLAuthorizationStatus) -> String {
        switch status {
        case .notDetermined: return "notDetermined"
        case .authorizedAlways, .authorizedWhenInUse: return "granted"
        case .restricted: return "restricted"
        case .denied: return "denied"
        @unknown default: return "restricted"
        }
    }

    private func currentLocationStatus() -> CLAuthorizationStatus {
        locationManager?.authorizationStatus ?? CLLocationManager().authorizationStatus
    }
    private static func status(_ status: AVAuthorizationStatus) -> String {
        switch status {
        case .notDetermined: return "notDetermined"
        case .authorized: return "granted"
        case .restricted: return "restricted"
        case .denied: return "denied"
        @unknown default: return "restricted"
        }
    }
}
