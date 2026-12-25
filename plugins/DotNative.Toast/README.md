# DotNative.Toast

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

Shared hosts use the native popup. Only the DotNative build provides the overlay fallback.

Shows a short native message over the current window.

```csharp
builder.Services.AddToast();
await services.Toast.ShowAsync("Lozinka je sačuvana");
```

| Platform | Status |
| --- | --- |
| Android | `android.widget.Toast`, centered |
| iOS | `UIView` over the key window |
| macOS | `NSView` over the presenter |
| Windows | Owned popup window that never takes focus, centered over the host window |
| Linux | Non-modal `GtkPopover` attached to the host window, centered (GTK 4) |

The call completes when the message is on screen. It disappears after about
two seconds. On iOS, macOS, Windows and Linux a tap dismisses it sooner.

Windows and Linux use the same `dotnative.toast` channel as the other
platforms. Only one toast is on screen: a new `ShowAsync` replaces the current
one. If a DotNative host has no native Toast plugin registered (the call answers
`missing_plugin`), Windows and Linux fall back to a `ToastBanner` drawn through
`IOverlayPresenter`, a DotNative component above the application tree.

## Typed channel contract

The channel `dotnative.toast` (v1) is declared in `ToastContract.cs`. The native
`DotNative.Toast.Contracts.g.*` files and `dotnative/contracts.lock` are generated from it with
`dotnative plugin generate`; do not edit them. The wire format (method `show`,
argument `{message}`) is unchanged, so earlier natives and managed code keep
working.

## Service access

Import `DotNative.Toast` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.Toast;

var plugin = services.Toast;
```

The getter calls `GetRequiredService<IToast>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddToast()` before building the provider.

Requires .NET 10 SDK; targets `net10.0` (C# 14 or later).
