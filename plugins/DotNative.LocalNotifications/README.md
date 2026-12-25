# DotNative.LocalNotifications

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

Show an immediate local notification on Android and iOS:

```csharp
builder.Services.AddLocalNotifications();
await services.LocalNotifications.ShowAsync(1, "Title", "Message");
```

The Android app must declare `POST_NOTIFICATIONS` on Android 13+ and request it
through DotNative.Permissions. iOS authorization is requested on first use.
This first release supports immediate text notifications only; scheduling,
actions, attachments, badges and Windows/macOS/Linux backends are not included.

## Service access

Import `DotNative.LocalNotifications` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.LocalNotifications;

var plugin = services.LocalNotifications;
```

The getter calls `GetRequiredService<ILocalNotifications>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddLocalNotifications(...)` before building the provider.

This version targets .NET 10 only. Use the .NET 10 SDK and C# 14.
When upgrading from .NET 9, replace the service method call with the
extension property shown above. Run `dotnet pack -c Release` to verify the build.
