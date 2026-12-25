import AppKit

/// Implements the generated `MapLauncherApi` (see DotNative.MapLauncher.Contracts.g.swift, generated from
/// MapLauncherContract.cs).
@MainActor final class MapLauncherPlugin: MapLauncherApi {
    private static var instance: MapLauncherPlugin?
    static func register() {
        guard instance == nil else { return }
        let plugin = MapLauncherPlugin()
        instance = plugin
        MapLauncherApiChannel.register(plugin)
    }

    func installed() async throws -> [String] {
        var maps: [String] = []
        if opens("maps") { maps.append("apple") }
        if opens("comgooglemaps") { maps.append("google") }
        return maps
    }

    func showMarker(map: String, latitude: Double, longitude: Double, title: String) async throws {
        guard !title.isEmpty else {
            throw ChannelFailure("invalid_argument", "A map, coordinates and a title are required")
        }
        let scheme = map == "apple" ? "maps" : "comgooglemaps"
        var components = URLComponents()
        components.scheme = scheme
        components.queryItems = [
            URLQueryItem(
                name: "q",
                value: map == "apple" ? title : "\(latitude),\(longitude)"
            ),
            URLQueryItem(name: "ll", value: "\(latitude),\(longitude)"),
        ]
        guard let url = components.url, NSWorkspace.shared.open(url) else {
            throw ChannelFailure("map_unavailable", "That map is not available")
        }
    }

    private func opens(_ scheme: String) -> Bool {
        guard let url = URL(string: "\(scheme)://") else { return false }
        return NSWorkspace.shared.urlForApplication(toOpen: url) != nil
    }
}
