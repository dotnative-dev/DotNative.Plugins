// The package entry point is shared by the Apple hosts. This plugin implements ATT on iOS only.
@MainActor final class TrackingTransparencyPlugin: TrackingApi {
    static func register() { TrackingApiChannel.register(TrackingTransparencyPlugin()) }
    func status() async throws -> String { "notSupported" }
    func request() async throws -> String { "notSupported" }
    func advertisingIdentifier() async throws -> String { "00000000-0000-0000-0000-000000000000" }
}
