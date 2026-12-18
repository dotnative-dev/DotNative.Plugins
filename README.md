# DotNative.AppTrackingTransparency

Asks for the iOS tracking permission and reads the advertising identifier.

```csharp
builder.Services.AddAppTrackingTransparency();
var status = await services.AppTrackingTransparency.RequestAsync();
```

| Platform | Status |
| --- | --- |
| iOS | `ATTrackingManager` and `ASIdentifierManager` |
| Android, macOS, Windows, Linux | `TrackingStatus.NotSupported` |

The iOS app must set `NSUserTrackingUsageDescription` in `Info.plist`.
The dialog appears only when the status is not determined. A second request
returns the stored answer.

Use `StatusAsync()` to read the current status without showing a prompt.
While the app is inactive, `RequestAsync()` waits for activation. If the
system dismisses a prompt without recording an answer while the app is
already active, the result can be `NotDetermined`. Recheck the status before
retrying. Cancellation stops waiting and cannot reverse an OS decision.

On Android and macOS the package registers an unsupported implementation
so the same package reference works in a shared project. Neither platform
shows a prompt or reads an advertising identifier.

## Service access

Import `DotNative.AppTrackingTransparency` and register
`AddAppTrackingTransparency()` before building the provider.
`services.AppTrackingTransparency` is the C# 14 property on `net10.0`.
Build and pack this version with the .NET 10 SDK. Use the property instead of the legacy method.

## Native contract

Run `dotnative plugin generate --project .` after changing the C# contract.
Commit the Kotlin and Swift bindings and `dotnative/contracts.lock` together.
Run `bash tests/pack.sh` to verify the packaged files and `dotnet restore`
in the consuming app before rebuilding the native host.
