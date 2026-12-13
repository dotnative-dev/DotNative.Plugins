# DotNative.Toast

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
one. If a host has no native Toast plugin registered (the call answers
`missing_plugin`), Windows and Linux fall back to a `ToastBanner` drawn through
`IOverlayPresenter`, a DotNative component above the application tree.

## Typed channel contract

The channel `dotnative.toast` (v1) is declared in `ToastContract.cs`. The native
`Contracts.g.*` files and `dotnative/contracts.lock` are generated from it with
`dotnative plugin generate`; do not edit them. The wire format (method `show`,
argument `{message}`) is unchanged, so earlier natives and managed code keep
working. Building the contract needs the DotNative generator: set
`DotNativeSourceRoot` to a DotNative checkout. The `PackageReference` fallback
gains the generator with the next DotNative release.

## Service access

Import `DotNative.Toast` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.Toast;

var plugin = services.Toast;
```

The getter calls `GetRequiredService<IToast>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddToast()` before building the provider.

A `net10.0` application uses the property syntax with C# 14 or later. A
`net9.0` application uses only the method equivalent:

```csharp
var plugin = services.Toast();
```

The package contains separate `net9.0` and `net10.0` assemblies. NuGet selects
the assembly matching the application target framework. `NET10_0_OR_GREATER`
selects the property; the `#else` branch selects the method.

Build and pack both targets with .NET 10 SDK. A source build using .NET 9 SDK
builds only `net9.0`; it does not produce the .NET 10 assembly.
