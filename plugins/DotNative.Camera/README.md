# DotNative.Camera

Capture a photo through the platform camera UI:

```csharp
builder.Services.AddCamera();
byte[]? jpeg = await services.Camera.CapturePhotoAsync();
```

Android uses the installed camera app and returns its JPEG thumbnail; iOS uses
the system camera picker and returns a resized JPEG (up to 512 px on the long
edge). This first release does not expose a live
preview, video capture, flash/focus controls or camera switching. A live inline
preview needs native-view support in DotNative's renderer. iOS apps must include
`NSCameraUsageDescription`. The Android implementation relies on an installed
camera app. Windows/macOS/Linux are not implemented.

Dismiss the picker to return `null`. Passing a cancelled token raises
`OperationCanceledException`. A second capture while the picker is open
fails with the `busy` code.

## Service access

Import `DotNative.Camera` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.Camera;

var plugin = services.Camera;
```

The getter calls `GetRequiredService<ICamera>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddCamera(...)` before building the provider.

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

The iOS picker needs a camera purpose. Add it to a compiled app file such as `Configuration/Privacy.cs`. The Android intent needs no CAMERA declaration.

```csharp
using DotNative.Plugins;

[assembly: CameraUsage("Take a photo to attach to a message.")]
```

Automatic integration requires DotNative and its CLI 0.1.0-rc.6 or later. Run `dotnative plugin plan --project . --platform ios` or use `--platform android` in the app directory to see the planned changes. Older CLI versions require manual platform setup. Build declarations do not request runtime consent.

## Framework package

This version requires DotNative 0.1.0-rc.6 or later. Add it in the app directory:

```sh
dotnative plugin add DotNative.Camera@0.1.0-preview.19
```

To build the package from source, run `dotnet pack DotNative.Camera.csproj -c Release -o ../feed`
and register that folder as a NuGet source.
This package uses the DotNative framework's service types. Do not add
`DotNative.Plugins.Core` from the standalone SDK to the same app.
