# DotNative.Sensors

Streams accelerometer and gyroscope samples on Android and iOS.

```csharp
using DotNative.Sensors;

builder.Services.AddSensors();
var sensors = services.Sensors;
await foreach (var sample in sensors.WatchAsync(SensorKind.Accelerometer, cancellationToken))
{
    Console.WriteLine($"{sample.X}, {sample.Y}, {sample.Z}");
}
```

Each event includes X/Y/Z and monotonic milliseconds since device boot. The
accelerometer reports meters per second squared. The gyroscope reports radians
per second. Dispose the async enumerator or cancel its token to stop the native
sensor. Each active subscription owns its native listener. Start a fresh
enumeration after cancelling. Cancel when leaving the screen.

| Platform | Status |
| --- | --- |
| Android | Accelerometer and gyroscope when present |
| iOS | Core Motion accelerometer and gyroscope |
| macOS | Not implemented |
| Windows | Not implemented |
| Linux | Not implemented |

No runtime permission is required. Sensor availability depends on the device.
This release does not expose magnetometer, barometer, orientation, or sensor
sampling-rate controls. The independent DotNative implementation is MIT licensed.

## Service access

Import `DotNative.Sensors` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.Sensors;

var plugin = services.Sensors;
```

The getter calls `GetRequiredService<ISensors>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddSensors(...)` before building the provider.

This version targets .NET 10 only. Use the .NET 10 SDK and C# 14.
When upgrading from .NET 9, replace the service method call with the
extension property shown above. Run `dotnet pack -c Release` to verify the build.

## Migrating from the standalone SDK

This branch targets DotNative hosts. Replace `PluginHost.Register()` and
static `Sensors` calls with `builder.Services.AddSensors()` and
`services.Sensors`. Register an `ISensors` implementation in DI before
calling `AddSensors()` to supply your own service. Standalone SDK adapters
are unsupported on this branch.

## Generated native bindings

The C# channel interface defines the wire format. After changing it, run
`dotnative plugin generate --project .` and commit the generated sources
with `dotnative/contracts.lock`. Check freshness with
`dotnative plugin generate --project . --check` and verify the packaged
files with `bash tests/pack.sh`. Run `dotnet restore` in the consuming app
after changing the package reference, then rebuild the native host.

## Native declarations

This plugin links CoreMotion on iOS for its sensor APIs. No Android permission is added.

Automatic integration requires a development CLI and SDK supporting `dotnative plugin plan`. Run `dotnative plugin plan --project . --platform ios` or use `--platform android` in the app directory. The public rc.5 CLI requires manual platform setup. Build declarations do not request runtime consent.
