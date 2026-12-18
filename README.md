# DotNative.LocalNotifications

Show an immediate local notification on Android and iOS:

```csharp
builder.Services.AddLocalNotifications();
await services.LocalNotifications.ShowAsync(1, "Title", "Message");
```

The Android app must declare `POST_NOTIFICATIONS` on Android 13+ and request it
through DotNative.Permissions. iOS authorization is requested on first use.
This first release supports immediate text notifications only; scheduling,
actions, attachments, badges and Windows/macOS/Linux backends are not included.

IDs must be nonnegative. Titles and bodies must contain text and fit in
256 and 4096 UTF-16 code units respectively. Cancellation cannot recall
a notification already submitted to the OS.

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

## Native contract

The package includes generated Swift and Kotlin bindings. After changing the
C# channel interface, run `dotnative plugin generate --project .` and commit
both bindings with `dotnative/contracts.lock`. Run `bash tests/pack.sh` to
check their hashes in the package. In a consuming app, run `dotnet restore`
after adding or updating the package, then rebuild the native app.

## Native declarations

The plugin declares POST_NOTIFICATIONS on Android and links UserNotifications on iOS.

Automatic integration requires a development CLI and SDK supporting `dotnative plugin plan`. Run `dotnative plugin plan --project . --platform ios` or use `--platform android` in the app directory. The public rc.5 CLI requires manual platform setup. Build declarations do not request runtime consent.
