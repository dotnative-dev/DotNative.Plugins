# DotNative.Geolocator

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

Register a `LocationLifecycle` instance as `IApplicationLifecycle` before resolving the service. Call `Move(ApplicationActivity.Active)` on activation, `Move(ApplicationActivity.Background)` on suspension and `Move(ApplicationActivity.Stopping)` at shutdown. Requests start disabled and cancel when the window leaves the foreground.

Reads one position or streams foreground updates from Android or iOS.

```csharp
builder.Services.AddGeolocator();
var position = await services.Geolocator
    .GetCurrentPositionAsync(highAccuracy: true, cancellationToken);
```

`Position` contains latitude, longitude, horizontal accuracy, altitude, and the
location timestamp. Call `IPermissions.RequestAsync(PermissionKind.Location)`
from `DotNative.Permissions` before requesting a position. A request returns a
`PluginException` if permission is missing or the platform has no location fix.
Cancellation stops the pending native request.

| Platform | Status |
| --- | --- |
| Android | GPS/network location providers; fine or coarse runtime permission |
| iOS | Core Location; when-in-use authorization |
| macOS | Not implemented |
| Windows | Not implemented |
| Linux | Not implemented |

With older tooling, declare Android coarse/fine location in the manifest. iOS needs
`NSLocationWhenInUseUsageDescription`.
The plugin never requests authorization itself. Missing permission produces
`PluginException` with code `permission_denied`. A second simultaneous
one-shot request can fail with `busy`.

## Foreground updates

Use the same registration as for one-shot requests. With
`Microsoft.Extensions.DependencyInjection` in scope, consume the stream inside
an async method. Each enumeration starts its own native subscription.

```csharp
var watcher = services.GetRequiredService<IPositionWatcher>();
await foreach (var fix in watcher.WatchAsync(cancellationToken: cancellationToken))
{
    Console.WriteLine($"Accuracy {fix.AccuracyMeters} m");
    if (fix.AccuracyMeters < 20) break;
}
```

Breaking the loop disposes the subscription. Cancel the token when leaving the
screen. The DotNative host supplies `IApplicationLifecycle`. Moving to the
background or stopping cancels active work. Handle cancellation or the native
`background` error and start a new request on returning to the foreground.
The OS controls accuracy and update frequency. Geofences and background
tracking are unsupported.

Run `dotnet run --project tests` for managed lifecycle checks and
`bash tests/pack.sh` for packaged binding checks. After changing
`PositionContract.cs`, run `dotnative plugin generate --project .` and
commit both native bindings and `dotnative/contracts.lock`.

## Service access

Import `DotNative.Geolocator` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.Geolocator;

var plugin = services.Geolocator;
```

The getter calls `GetRequiredService<IGeolocator>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddGeolocator(...)` before building the provider.

This version targets .NET 10 only. Use the .NET 10 SDK and C# 14.
When upgrading from .NET 9, replace the service method call with the
extension property shown above. Run `dotnet pack -c Release` to verify the build.

## Native declarations

The plugin declares coarse and fine location on Android and links CoreLocation on iOS. Supply the iOS purpose in any compiled application file, such as `Configuration/Privacy.cs`.

```csharp
using DotNative.Plugins;

[assembly: LocationUsage("Show nearby restaurants on the map.")]
```

Automatic integration requires DotNative and its CLI 0.1.0-rc.6 or later. Run `dotnative plugin plan --project . --platform ios` or use `--platform android` in the app directory to see the planned changes. Older CLI versions require manual platform setup. Build declarations do not request runtime consent.
