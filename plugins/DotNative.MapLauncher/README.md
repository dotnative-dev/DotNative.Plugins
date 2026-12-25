# DotNative.MapLauncher

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

Opens a marker in a map application that is already installed.

```csharp
builder.Services.AddMapLauncher();
var maps = await services.MapLauncher.InstalledMapsAsync();
await services.MapLauncher.ShowMarkerAsync(MapApp.Google, 44.7866, 20.4489, "Beograd");
```

| Platform | Apple Maps | Google Maps |
| --- | --- | --- |
| iOS | `MKMapItem` | `comgooglemaps://` |
| Android | unavailable | `geo:` intent, package `com.google.android.apps.maps` |
| macOS | `maps:` | `comgooglemaps:` |
| Windows, Linux | unavailable | browser URL |

On iOS, `Info.plist` needs `comgooglemaps` in `LSApplicationQueriesSchemes`.
Without that key, `canOpenURL` reports Google Maps as missing.

## Service access

Import `DotNative.MapLauncher` and register `AddMapLauncher()` before building
the provider. `services.MapLauncher` is a C# 14 property. Requires .NET 10 SDK; targets `net10.0`.

## Typed channel contract

The `dotnative.map-launcher` channel is declared in `MapLauncherContract.cs`.
`Platform/*/DotNative.MapLauncher.Contracts.g.*` and `dotnative/contracts.lock` are generated from it
with `dotnative plugin generate --project .` and must be committed; the build
fails with DNCH100 when they are stale. The wire protocol is unchanged from the
earlier hand-written handlers (`installed`, `showMarker`).
