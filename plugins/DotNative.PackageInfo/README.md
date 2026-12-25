# DotNative.PackageInfo

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

Reads version and display metadata embedded in the running .NET app. This is a
managed DotNative plugin and works on the current .NET runtime target. It does
not query the Android PackageManager or Apple bundle at runtime.

```csharp
builder.Services.AddPackageInfo();
var info = services.PackageInfo.GetCurrent();
Console.WriteLine($"{info.DisplayName} {info.Version} ({info.BuildNumber})");
```

`PackageName` comes from the entry assembly name unless the app supplies
`AssemblyMetadata("DotNativePackageName", "...")`. `DisplayName` checks
`DotNativeDisplayName`, assembly title, then assembly product. `Version` uses
`AssemblyInformationalVersion` and falls back to file/assembly version. The build
number comes from the executable file version, then assembly version.

Package identifiers and store-managed version/build metadata are not yet read
from Android/iOS bundles.
For NativeAOT apps, keep the entry assembly's version attributes in the publish
output. This independently authored DotNative implementation is MIT licensed.

## Service access

Import `DotNative.PackageInfo` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.PackageInfo;

var plugin = services.PackageInfo;
```

The getter calls `GetRequiredService<IPackageInfo>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddPackageInfo(...)` before building the provider.

This version targets .NET 10 only. Use the .NET 10 SDK and C# 14.
When upgrading from .NET 9, replace the service method call with the
extension property shown above. Run `dotnet pack -c Release` to verify the build.
