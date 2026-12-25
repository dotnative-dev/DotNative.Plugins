# DotNative.LocalAuth

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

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
and `allowDeviceCredential: false` returns a clear `not_available` error.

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
