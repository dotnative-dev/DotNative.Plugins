# DotNative.Connectivity

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

Reports active desktop network interfaces and emits state snapshots when the OS reports an address or availability change.

```csharp
builder.Services.AddConnectivity();
var connectivity = provider.Connectivity;
var current = connectivity.GetCurrent();
await foreach (var update in connectivity.WatchAsync(cancellationToken)) { /* update UI */ }
```

The API reports interface presence, kind, name, and link speed. `HasNetworkInterface` does not promise public Internet, DNS, or backend reachability. A short burst of OS events may be coalesced to the latest snapshot. Disposing the async enumerator unregisters both event handlers. Android/iOS target APIs have the same shape but are not implemented by this package yet.

Build locally: `dotnet build -c Release`. Snapshots, the initial watch event, and cancellation cleanup were exercised on macOS, Windows 11 ARM64, and Linux ARM64 (Debian 12 container). Delivery after an actual network-change event remains unverified on all platforms.

## Service access

Import `DotNative.Connectivity` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.Connectivity;

var plugin = services.Connectivity;
```

The getter calls `GetRequiredService<IConnectivity>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddConnectivity(...)` before building the provider.

This version targets .NET 10 only. Use the .NET 10 SDK and C# 14.
When upgrading from .NET 9, replace the service method call with the
extension property shown above. Run `dotnet pack -c Release` to verify the build.
