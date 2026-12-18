# DotNative.Sensors

## Standalone SDK API (preview.18 candidate)

Reference this package and the MAUI, Avalonia or Uno adapter, or use the DotNative
host. Register once on the UI thread after the owning window/root is ready:

```csharp
using DotNative.Plugins;
using DotNative.Sensors;

PluginHost.Register();
await foreach (var sample in Sensors.WatchAsync(SensorKind.Accelerometer, cancellationToken))
    Console.WriteLine($"{sample.X}, {sample.Y}, {sample.Z}");
```

Static calls do not require DI. Applications may supply their own implementation
with `PluginImplementations.Register<ISensors>(() => new AppSensors())`; keep the
returned registration alive while it is needed. An application implementation can
be a partial class split across platform files.

This migration requires the matching SDK preview.18 candidate. Packages are not
published to nuget.org. See the [SDK migration and runtime evidence](https://github.com/kantagara/DotNative.Plugins/pull/1)
for exact tested hosts and platform limitations. Existing DI APIs remain available.

Built-in native implementations support Android/iOS. Desktop applications must
provide their own implementation through the registration above.

## Existing API and platform details

Streams accelerometer and gyroscope samples on Android and iOS.

```csharp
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
sensor. One consumer per sensor channel is allowed. The native event queue is
bounded and raises a plugin error if the consumer cannot keep up.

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

## .NET 10 host selection

The default build targets standalone hosts. Set `DotNativeSourceRoot` to a framework checkout to use its channels and the DI API instead. Static registration overrides belong to the standalone SDK.

For a standalone build, download the matching [SDK packages](https://github.com/kantagara/DotNative.Plugins/releases/tag/v0.1.0-preview.18) into a local feed. Run `dotnet pack DotNative.Sensors.csproj -c Release -p:RestoreAdditionalProjectSources=/absolute/path/to/feed`.
