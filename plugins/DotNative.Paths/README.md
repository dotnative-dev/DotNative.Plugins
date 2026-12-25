# DotNative.Paths

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

App-scoped desktop paths for macOS, Windows and Linux. Android and iOS have the same public package/API shape, but this package currently throws `PlatformNotSupportedException` there; mobile app sandbox APIs are not wired yet.

```csharp
builder.Services.AddPaths("com.example.myapp");
var paths = provider.Paths;
var database = Path.Combine(paths.Get(PathKind.ApplicationData), "app.sqlite");
```

`ApplicationData` and `Cache` use Application Support/Caches on macOS, LocalApplicationData on Windows and XDG data/cache roots on Linux. Linux uses `$XDG_DATA_HOME` / `$XDG_CACHE_HOME` only when the value is absolute, otherwise it uses `~/.local/share` / `~/.cache`. `Temporary` is app-scoped under the OS temp root. `Documents` is the user's Documents folder. Directories are created by default; pass `create: false` for lookup without creation. Each path is absolute or throws if the OS cannot provide it.

The application ID permits ASCII letters, numbers, dot, dash and underscore, and is kept inside the OS-provided base folder. This service creates ordinary directories; do not use it to store secrets. On a remote preview, the managed host's OS can differ from the renderer, so the constructor rejects platform mismatches.

Build locally: `dotnet build -c Release`. No manual RID or platform source selection is needed. macOS, Windows 11 ARM64, and Linux ARM64 (Debian 12 container) runtime paths are tested.

## Service access

Import `DotNative.Paths` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.Paths;

var plugin = services.Paths;
```

The getter calls `GetRequiredService<IPaths>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddPaths(...)` before building the provider.

This version targets .NET 10 only. Use the .NET 10 SDK and C# 14.
When upgrading from .NET 9, replace the service method call with the
extension property shown above. Run `dotnet pack -c Release` to verify the build.
