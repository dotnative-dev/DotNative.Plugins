# DotNative.Share

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

Opens the native system share UI with text and an optional subject.

```csharp
builder.Services.AddShare();
await services.Share
    .ShareTextAsync("Hello from DotNative", "A greeting");
```

| Platform | Status |
| --- | --- |
| Android | `ACTION_SEND` chooser |
| iOS | `UIActivityViewController` |
| macOS | `NSSharingServicePicker` |
| Windows | `DataTransferManager` share flyout of the host window (`ShowShareUIForWindow`) |
| Linux | Copies the text to the clipboard |

The operation completes when the share sheet closes on iOS and macOS. Android
and Windows complete once the system share UI is presented (Android hands the
chooser to the system; Windows completes when the flyout asks for the data).
Linux has no system share sheet: the text is copied to the clipboard, the
subject is ignored, and the call completes immediately. A clipboard manager is
needed for the text to outlive the application. The plugin does not report whether
the user completed a share or whether the destination delivered the content.
This release shares text only; files and rich attachments are not included.

## Service access

Import `DotNative.Share` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.Share;

var plugin = services.Share;
```

The getter calls `GetRequiredService<IShare>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddShare(...)` before building the provider.

Requires .NET 10 SDK; targets `net10.0` (C# 14 or later).

## Typed contract

The `dotnative.share` channel is declared once in `ShareContract.cs`. The managed
client is produced by the DotNative contracts generator at build time and the
native protocols (`Platform/*/DotNative.Share.Contracts.g.*`, `dotnative/contracts.lock`) with
`dotnative plugin generate`. The wire format is unchanged from earlier releases.
