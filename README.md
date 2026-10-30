# DotNative.FilePicker

## Standalone SDK API (preview.18 candidate)

Reference this package and the MAUI, Avalonia or Uno adapter, or use the DotNative
host. Register once on the UI thread after the owning window/root is ready:

```csharp
using DotNative.Plugins;
using DotNative.FilePicker;

PluginHost.Register();
await using var file = await FilePicker.PickAsync(cancellationToken);
if (file is not null)
{
    await using var input = await file.OpenReadAsync(cancellationToken);
    // Read the selected file.
}
```

Static calls do not require DI. Applications may supply their own implementation
with `PluginImplementations.Register<IFilePicker>(() => new AppFilePicker())`; keep the
returned registration alive while it is needed. An application implementation can
be a partial class split across platform files.

This migration requires the matching SDK preview.18 candidate. Packages are not
published to nuget.org. See the [SDK migration and runtime evidence](https://github.com/kantagara/DotNative.Plugins/pull/1)
for exact tested hosts and platform limitations. Existing DI APIs remain available.

## Existing API and platform details

A source-based channel plugin for Android, iOS, macOS, Windows, and Linux. It uses `ACTION_OPEN_DOCUMENT` on Android, `UIDocumentPickerViewController` on iOS, AppKit `NSOpenPanel` on macOS, Windows `IFileOpenDialog`, and XDG desktop portal FileChooser through GIO on Linux. Files are exposed as scoped, read-only streams; the core renderer has no file-picker-specific code.

```csharp
using DotNative.FilePicker;

builder.Services.AddFilePicker();
```

Inject `IFilePicker` into a screen or service after referencing this package:

```csharp
await using var file = await picker.PickAsync(cancellationToken);
if (file is null)
    return; // The user dismissed the picker.

await using var input = await file.OpenReadAsync(cancellationToken);
var buffer = new byte[4096];
var count = await input.ReadAsync(buffer, cancellationToken);
```

`PickedFile` exposes `Name` and nullable `Length`. It does not expose a device path: Android document providers return URIs, and a path on a phone is not a path on the remote development host. Dispose files and streams with `await using`. Reads are asynchronous, sequential and limited to 64 KiB per channel request. An in-flight read completes before cancellation is observed on a subsequent operation, so returned bytes are never silently discarded.

The system picker grants access to the selected document. This plugin does not request broad filesystem permission or persist access across sessions. iOS security-scoped access and native streams are released explicitly or when the session ends. Native file I/O runs on a worker queue; presentation and replies use the platform main thread.

User dismissal returns `null`. Cancellation via the supplied token throws `OperationCanceledException`. Missing plugins, inaccessible documents and unavailable presenters produce `PluginException` with a stable `Code`. Application code can catch these exceptions and display an appropriate error.

## Building

The package includes native sources, a `dotnative/plugin.json` manifest and `buildTransitive` targets. The CLI discovers package plugins from restored `project.assets.json` and selects platform sources for the target. DotNative.App compiles/stages transitive inputs during publish. Repository previews also discover source `ProjectReference`s. No per-app source edits are needed for implementation selection.

The C# facade and native implementations use the same channel name directly:
`dotnative.file-picker`. Channel files and code generation are not required.

Method names remain strings inside the plugin implementation. Application code sees only `IFilePicker`; later contract generation can replace the internal method strings without changing the transport.

Current scope: one local file of any type and a read-only stream. Type filters, multiple selection, and persistent grants are not included. Windows presents its native dialog on a dedicated STA thread and closes it on cancellation. Linux requires a session bus, an installed file chooser portal backend and local filesystem selection; it does not require a GTK window from the host framework. Build dependencies include pkg-config and GIO development headers. An unavailable presenter, non-local document provider, or native access failure is returned as a `PluginException`, never as an empty successful selection. Rebuild the application after changing native plugin sources.

| Platform | Picker | File access | Local preview.18 verification |
| --- | --- | --- | --- |
| Android | System document provider | Provider URI, scoped for the operation | MAUI/Avalonia/Uno emulator apps selected and read the complete fixture; DotNative verified cancellation and return to foreground |
| iOS | Document picker | Security-scoped URL and coordinated reads | MAUI physical iPhone selection/read; Avalonia/Uno simulator selection/read and physical-device cancellation |
| macOS | AppKit `NSOpenPanel` sheet | Security-scoped URL and coordinated reads | Avalonia/Uno apps selected/read the fixture and verified cancellation |
| Windows | `IFileOpenDialog` on an STA thread | Local path, scoped stream | Avalonia/Uno Windows 11 ARM64 apps selected/read the fixture and verified cancellation; the subsequent weak-reference lifetime change still needs a dedicated runtime rerun |
| Linux | XDG desktop portal through GIO | Local path, scoped stream | Avalonia/Uno Debian 12 ARM64 apps with Xvfb and the GTK portal backend selected/read the fixture and verified cancellation |

## Service access

Import `DotNative.FilePicker` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.FilePicker;

var plugin = services.FilePicker;
```

The getter calls `GetRequiredService<IFilePicker>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddFilePicker(...)` before building the provider.

A `net10.0` application uses the property syntax with C# 14 or later. A
`net9.0` application uses only the method equivalent:

```csharp
var plugin = services.FilePicker();
```

The package contains separate `net9.0` and `net10.0` assemblies. NuGet selects
the assembly matching the application target framework. `NET10_0_OR_GREATER`
selects the property; the `#else` branch selects the method.

Build and pack both targets with .NET 10 SDK. A source build using .NET 9 SDK
builds only `net9.0`; it does not produce the .NET 10 assembly.
