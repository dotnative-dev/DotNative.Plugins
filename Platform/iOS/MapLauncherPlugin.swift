import MapKit
import UIKit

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
        var maps = ["apple"]
        if let url = URL(string: "comgooglemaps://"), UIApplication.shared.canOpenURL(url) {
            maps.append("google")
        }
        return maps
    }

    func showMarker(map: String, latitude: Double, longitude: Double, title: String) async throws {
        guard !title.isEmpty else {
            throw ChannelFailure("invalid_argument", "A map, coordinates and a title are required")
        }
        let coordinate = CLLocationCoordinate2D(latitude: latitude, longitude: longitude)
        if map == "apple" {
            let item = MKMapItem(placemark: MKPlacemark(coordinate: coordinate))
            item.name = title
            item.openInMaps()
            return
        }
        guard map == "google",
            var components = URLComponents(string: "comgooglemaps://")
        else {
            throw ChannelFailure("invalid_argument", "Only Apple Maps and Google Maps are supported")
        }
        components.queryItems = [
            URLQueryItem(name: "q", value: "\(latitude),\(longitude)"),
            URLQueryItem(name: "center", value: "\(latitude),\(longitude)"),
        ]
        guard let url = components.url else {
            throw ChannelFailure("invalid_argument", "Could not build the Google Maps URL")
        }
        let opened = await UIApplication.shared.open(url, options: [:])
        if !opened { throw ChannelFailure("map_unavailable", "Google Maps is not available") }
    }
}
