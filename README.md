# DotNative.LocalAuth

Requests local user authentication through Android and Apple system prompts.

```csharp
builder.Services.AddLocalAuth();
var auth = services.LocalAuth;
if (await auth.CanAuthenticateAsync())
{
    var accepted = await auth.AuthenticateAsync("Confirm this action");
}
```

On iOS/macOS, LocalAuthentication uses the system's device-owner policy and can
use biometrics or the OS credential, depending on the device and the
`allowDeviceCredential` option. On Android, this release uses the system device
credential confirmation screen (PIN/pattern/password). It does not include the
AndroidX BiometricPrompt dependency, so Android biometric-only mode is unavailable
and `CanAuthenticateAsync(false)` returns `false`. Calling
`AuthenticateAsync` in that mode fails with `not_available`.
For Face ID, include `NSFaceIDUsageDescription` in the iOS app.
The reason must be nonblank and fit in 512 UTF-16 code units. Cancelling
the caller token cancels the pending operation.

| Platform | Status |
| --- | --- |
| Android | System device credential screen |
| iOS | LocalAuthentication |
| macOS | LocalAuthentication |
| Windows | Not implemented |
| Linux | Not implemented |

The OS can reject authentication when no passcode or secure lock screen is set.
User cancellation returns `false`; unavailable or failed system calls raise a
`PluginException`. The independent DotNative implementation is MIT licensed.

## Service access

Import `DotNative.LocalAuth` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.LocalAuth;

var plugin = services.LocalAuth;
```

The getter calls `GetRequiredService<ILocalAuth>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddLocalAuth(...)` before building the provider.

This version targets .NET 10 only. Use the .NET 10 SDK and C# 14.
When upgrading from .NET 9, replace the service method call with the
extension property shown above. Run `dotnet pack -c Release` to verify the build.

## Native contract

Run `dotnative plugin generate --project .` after changing the C# contract.
Commit the Kotlin and Swift bindings and `dotnative/contracts.lock` together.
Run `bash tests/pack.sh` to verify the packaged files and `dotnet restore`
in the consuming app before rebuilding the native host.
