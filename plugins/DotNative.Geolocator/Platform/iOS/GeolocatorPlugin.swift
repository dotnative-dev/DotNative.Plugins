import CoreLocation
import UIKit

@MainActor final class GeolocatorPlugin: PositionApi {
    private static let instance = GeolocatorPlugin()
    private var pending: LocationRequest?

    static func register() {
        PositionApiChannel.register(instance)
    }

    func getCurrentPosition(highAccuracy: Bool) async throws -> LocationFix {
        guard pending == nil else { throw ChannelFailure("busy", "Position request pending") }
        let request = try LocationRequest(highAccuracy: highAccuracy)
        pending = request
        defer { pending = nil }
        return try await withTaskCancellationHandler {
            try Task.checkCancellation()
            return try await withCheckedThrowingContinuation { continuation in
                request.start(once: true) { continuation.resume(with: $0) }
            }
        } onCancel: {
            Task { @MainActor in request.finish(CancellationError()) }
        }
    }

    func watch(highAccuracy: Bool, sink: NativeStreamSink<LocationFix>) throws
        -> NativeStreamCancellation
    {
        let request = try LocationRequest(highAccuracy: highAccuracy)
        request.start(once: false) { result in
            switch result {
            case .success(let fix): sink.success(fix)
            case .failure(let error): sink.failure(error)
            }
        }
        return NativeStreamCancellation { request.stop() }
    }
}

// Each subscription owns its delegate. Late callbacks cannot reach a new subscription.
@MainActor private final class LocationRequest: NSObject, @preconcurrency CLLocationManagerDelegate
{
    private let manager = CLLocationManager()
    private var receive: ((Result<LocationFix, Error>) -> Void)?
    private var once = false

    init(highAccuracy: Bool) throws {
        super.init()
        guard UIApplication.shared.applicationState != .background else {
            throw ChannelFailure("background", "Location requires a foreground application")
        }
        switch manager.authorizationStatus {
        case .authorizedAlways, .authorizedWhenInUse: break
        default: throw ChannelFailure("permission_denied", "Grant location access first")
        }
        manager.desiredAccuracy =
            highAccuracy ? kCLLocationAccuracyBest : kCLLocationAccuracyHundredMeters
    }

    func start(once: Bool, receive: @escaping (Result<LocationFix, Error>) -> Void) {
        self.once = once
        self.receive = receive
        NotificationCenter.default.addObserver(
            self, selector: #selector(backgrounded),
            name: UIApplication.didEnterBackgroundNotification, object: nil)
        manager.delegate = self
        if once { manager.requestLocation() } else { manager.startUpdatingLocation() }
    }

    @objc private func backgrounded() {
        finish(ChannelFailure("background", "Location requires a foreground application"))
    }

    func stop() {
        receive = nil
        NotificationCenter.default.removeObserver(self)
        manager.delegate = nil
        manager.stopUpdatingLocation()
    }

    func finish(_ error: Error) {
        guard let receive else { return }
        stop()
        receive(.failure(error))
    }

    func locationManagerDidChangeAuthorization(_ manager: CLLocationManager) {
        if manager.authorizationStatus == .denied || manager.authorizationStatus == .restricted {
            finish(ChannelFailure("permission_denied", "Location access revoked"))
        }
    }

    func locationManager(_ manager: CLLocationManager, didUpdateLocations locations: [CLLocation]) {
        guard let receive, let location = locations.last else { return }
        if once { stop() }
        receive(
            .success(
                LocationFix(
                    latitude: location.coordinate.latitude,
                    longitude: location.coordinate.longitude,
                    accuracy: location.horizontalAccuracy, altitude: location.altitude,
                    timestamp: Int64(location.timestamp.timeIntervalSince1970 * 1000))))
    }

    func locationManager(_ manager: CLLocationManager, didFailWithError error: Error) {
        if !once && (error as? CLError)?.code == .locationUnknown { return }
        finish(ChannelFailure("location_failed", error.localizedDescription))
    }
}
