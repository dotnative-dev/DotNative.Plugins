# DotNative.Permissions

Checks and requests four runtime permissions on Android and iOS.

```csharp
using DotNative.Permissions;

builder.Services.AddPermissions();
var permissions = services.Permissions;
var status = await permissions.RequestAsync(PermissionKind.Camera, cancellationToken);
if (status == PermissionStatus.Granted)
{
    // Start the camera feature.
}
```

Supported kinds are camera, microphone, foreground location, and notifications.
Statuses are `Granted`, `Denied`, `Restricted`, `PermanentlyDenied`, and
`NotDetermined`. Android infers permanent denial after a request in the current activity. iOS
reports denial but does not distinguish permanent denial from a regular denial.

| Platform | Status |
| --- | --- |
| Android | Camera, microphone, foreground location and notifications (API 33+) |
| iOS | Camera, microphone, when-in-use location and user notifications |
| macOS | Not implemented |
| Windows | Not implemented |
| Linux | Not implemented |

Declare only the Android permissions the app uses in its manifest. Camera,
record audio, foreground location, and Android 13+ notifications require the matching
`uses-permission` entries. On iOS, provide `NSCameraUsageDescription`,
`NSMicrophoneUsageDescription`, and `NSLocationWhenInUseUsageDescription` when
requesting those capabilities. The rc.5 CLI requires manual declarations. This port does not request background location, Bluetooth,
contacts, photos, or calendar access.

## Service access

Import `DotNative.Permissions` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.Permissions;

var plugin = services.Permissions;
```

The getter calls `GetRequiredService<IPermissions>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddPermissions(...)` before building the provider.

This version targets .NET 10 only. Use the .NET 10 SDK and C# 14.
When upgrading from .NET 9, replace the service method call with the
extension property shown above. Run `dotnet pack -c Release` to verify the build.

## Migrating from the standalone SDK

This branch targets DotNative hosts. Replace `PluginHost.Register()` and
static `Permissions` calls with `builder.Services.AddPermissions()` and
`services.Permissions`. Register an `IPermissions` implementation in DI before
calling `AddPermissions()` to supply your own service. Standalone SDK adapters
are unsupported on this branch.

Use `await permissions.CheckAsync(PermissionKind.Camera, cancellationToken)`
to inspect status without opening a prompt. Only request access in response
to a user action. Cancelling a pending call cannot undo a system decision.

For Android location requests, declare both `ACCESS_COARSE_LOCATION` and
`ACCESS_FINE_LOCATION`. An approximate grant counts as `Granted` for
`PermissionKind.Location`. A precise location request may still fail.

## Generated native bindings

The C# channel interface defines the wire format. After changing it, run
`dotnative plugin generate --project .` and commit the generated sources
with `dotnative/contracts.lock`. Check freshness with
`dotnative plugin generate --project . --check` and verify the packaged
files with `bash tests/pack.sh`. Run `dotnet restore` in the consuming app
after changing the package reference, then rebuild the native host.

## Native declarations

This plugin links AVFoundation, UserNotifications and CoreLocation on iOS. It adds no blanket permissions. If the app directly requests camera access, declare that use in a compiled app file such as `Configuration/Privacy.cs`.

```csharp
using DotNative.Plugins;

[assembly: AndroidPermission("camera")]
[assembly: CameraUsage("Scan a ticket at check-in.")]
```

Automatic integration requires a development CLI and SDK supporting `dotnative plugin plan`. Run `dotnative plugin plan --project . --platform ios` or use `--platform android` in the app directory. The public rc.5 CLI requires manual platform setup. Build declarations do not request runtime consent.

## Framework package

Build the framework candidate with `dotnet pack DotNative.Permissions.csproj -c Release -o ../feed`.
With that folder registered as a NuGet source, run
`dotnative plugin add DotNative.Permissions@0.1.0-preview.19` in a DotNative app using the development CLI.
For the rc.5 CLI, append `--registration DotNative.Permissions.AddPermissions`.
This package uses the DotNative framework's service types. Do not add
`DotNative.Plugins.Core` from the standalone SDK to the same app.
