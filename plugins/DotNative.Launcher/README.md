# DotNative.Launcher

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

Opens validated external URLs with the user's default OS handler on macOS, Windows and Linux. Mobile implementations are not connected yet and throw `PlatformNotSupportedException`.

```csharp
builder.Services.AddLauncher();
await provider.Launcher.OpenAsync(new Uri("https://example.com"), cancellationToken);
```

Accepted schemes are `https`, `http`, `mailto` and `tel`; credentials in a URL are rejected. macOS dispatches through `/usr/bin/open`, Linux through `xdg-open`, and Windows through the shell URL association. Linux must have `xdg-open` and an active desktop session. The call means the OS accepted a handler launch request; it does not prove the page loaded or mail was sent. Cancellation is honored before dispatch and does not terminate an already launched browser. No shell command string is interpolated.

Build locally: `dotnet build -c Release`. The managed API compiles for macOS, Windows 11 ARM64, and Linux ARM64 (Debian 12 container). A loopback-only HTTP URI was handed to the macOS and Windows OS URL handlers. On Linux, `xdg-open` launched Netsurf under Xvfb with an explicit `BROWSER` override; a real desktop's default browser association remains unverified.

## Service access

Import `DotNative.Launcher` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.Launcher;

var plugin = services.Launcher;
```

The getter calls `GetRequiredService<ILauncher>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddLauncher(...)` before building the provider.

This version targets .NET 10 only. Use the .NET 10 SDK and C# 14.
When upgrading from .NET 9, replace the service method call with the
extension property shown above. Run `dotnet pack -c Release` to verify the build.
