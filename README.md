# DotNative.Camera

Capture a photo through the platform camera UI:

```csharp
builder.Services.AddCamera();
byte[]? jpeg = await services.Camera.CapturePhotoAsync();
```

Android uses the installed camera app and returns its JPEG thumbnail; iOS uses
the system camera picker and returns a resized JPEG (up to 512 px on the long
edge). Cancellation returns `null`. This first release does not expose a live
preview, video capture, flash/focus controls or camera switching. A live inline
preview needs native-view support in DotNative's renderer. iOS apps must include
`NSCameraUsageDescription`. The Android implementation relies on an installed
camera app. Windows/macOS/Linux are not implemented.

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
