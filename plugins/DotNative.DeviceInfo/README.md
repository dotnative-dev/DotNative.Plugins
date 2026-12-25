# DotNative.DeviceInfo

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

An optional NuGet plugin with its own C# project and Objective-C implementation.
Reference it from a DotNative.App project, then read
`DotNative.Plugins.DeviceInfo.IosMajorVersion`. No Xcode edits or copied native
files are needed. The app tooling discovers its MSBuild native-source declaration,
compiles the source and links its C export into the application. This implementation
supports iOS only; other OS calls throw PlatformNotSupportedException.

## Service access

Import `DotNative.Plugins` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.Plugins;

var plugin = services.DeviceInfo;
```

The getter calls `GetRequiredService<IDeviceInfo>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddDeviceInfo(...)` before building the provider.

This version targets .NET 10 only. Use the .NET 10 SDK and C# 14.
When upgrading from .NET 9, replace the service method call with the
extension property shown above. Run `dotnet pack -c Release` to verify the build.
