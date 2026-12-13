# DotNative.Preferences

Typed app-scoped preferences for Android, iOS, macOS, Windows and Linux. Mobile uses a typed native channel backed by SharedPreferences on Android and UserDefaults on iOS; desktop keeps atomic file storage by default, and the same channel is implemented natively on macOS (UserDefaults), Windows and Linux (JSON file) for apps that opt in with `Preferences.CreateNative`. Keys are isolated by application ID. These stores are for settings, not secrets.

```csharp
var preferences = Preferences.Create(channels, target);
await preferences.SetAsync("theme", "dark", cancellationToken);
var theme = await preferences.GetAsync("theme", "system", cancellationToken);
```

Supported values are `string`, `bool`, `int`, `long`, finite `double` and `string[]`. Missing keys return the supplied fallback. Wrong-type or malformed stored values throw instead of being coerced. `RemoveAsync`, `ContainsKeyAsync` and `ClearAsync` cover deletion and enumeration needs. Calls accept cancellation; a cancellation before the atomic file replacement prevents the write, while a committed write is reported as complete.

Desktop storage is a versionable UTF-8 JSON file under the app's application-data directory. A cross-process exclusive lock and write-to-temp/rename prevent lost concurrent updates and partial files. The file has a 4 MiB limit. Preferences are ordinary data and **are not encrypted**; put credentials in SecureStorage. Rapid calls serialize for consistent read/modify/write behavior.

Build locally: `dotnet build -p:DotNativeSourceRoot=../dotNative`. macOS, Windows 11 ARM64, and Linux ARM64 (Debian 12 container) passed typed roundtrip and concurrent access checks.

## Direct use

`Preferences.Create(channels, target, applicationId: null)` creates the correct
implementation without DI registration. Keep the instance in the class that uses
it. Pass the active host's `IPlatformChannels` and `PresentationTarget`; no global
host is retained. Native storage defaults to the application namespace. Desktop
storage uses the entry assembly name unless an explicit application ID is supplied.
Desktop callers may pass null channels. Existing `AddPreferences` registration remains optional.

## Service access

Import `DotNative.Preferences` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.Preferences;

var plugin = services.Preferences;
```

The getter calls `GetRequiredService<IPreferences>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddPreferences(...)` before building the provider.

A `net10.0` application uses the property syntax with C# 14 or later. A
`net9.0` application uses only the method equivalent:

```csharp
var plugin = services.Preferences();
```

The package contains separate `net9.0` and `net10.0` assemblies. NuGet selects
the assembly matching the application target framework. `NET10_0_OR_GREATER`
selects the property; the `#else` branch selects the method.

Build and pack both targets with .NET 10 SDK. A source build using .NET 9 SDK
builds only `net9.0`; it does not produce the .NET 10 assembly.

## Typed channel contract

`dotnative.preferences` (version 1) is declared in `PreferencesContract.cs`; the Swift, Kotlin
and C++ protocols in `Platform/*/Contracts.g.*` and `dotnative/contracts.lock` are generated
with `dotnative plugin generate --project .` (`--check` verifies them). Reads
(`getString`, `getBool`, `getInteger`, `getDouble`, `getStringList`, `contains`) are synchronous
native methods; `set*`, `remove` and `clear` are asynchronous. The public `IPreferences` API is unchanged.

**Wire change.** The previous untyped protocol multiplexed every value type through `get` and
`set` with a dynamic `value`, which a typed contract cannot express, so those two methods are
now one per value type. `contains`, `remove` and `clear` keep their names and argument names.
Native and managed code of this release must be used together (they are packaged together).

Typed protocol errors: `type_mismatch` (the key holds another type; surfaces as
`InvalidDataException`), `invalid_arguments`, `invalid_value`, `preferences_failed`.

Building against a local DotNative checkout wires the generator in through
`DotNativeSourceRoot`. The `PackageReference DotNative` fallback (0.1.0-preview.10) does not
contain the generator yet; build from source until the next DotNative release.

## Native desktop stores

`Preferences.Create` keeps `FilePreferences` on desktop so existing data stays where it is.
`Preferences.CreateNative(channels, applicationId)` selects the native channel on any platform:

- macOS: `UserDefaults` suite `dotnative.preferences.<application>` (same file as iOS). The
  default application is the bundle identifier.
- Windows: `%LOCALAPPDATA%\<application>\preferences.json` (a JSON file, not the registry,
  so the format is shared with Linux and with `FilePreferences`).
- Linux: `$XDG_CONFIG_HOME/<application>/preferences.json` (default `~/.config`). Note that
  `FilePreferences` uses `$XDG_DATA_HOME` there, so the two stores do not share data on Linux.

On Windows and Linux the default application is the executable name. Writes replace the file
atomically under an exclusive `preferences.json.lock`; the file is limited to 4 MiB; entries of a
type this plugin does not read are preserved. Preferences are not encrypted.

## v0.1.0-preview.3 validation

Managed tests (`tests/Managed`) cover file storage and the typed channel against a fake native
(wire shapes, sync reads, errors, cancellation, namespaces):

```sh
dotnet run --project tests/Managed -f net10.0 -p:DotNativeSourceRoot=../dotNative
DOTNET_ROLL_FORWARD=Major dotnet run --project tests/Managed -f net9.0 -p:DotNativeSourceRoot=../dotNative
```

`tests/native/desktop/preferences-host-test.cpp` drives the Windows/Linux implementation through the generated glue (also run on Windows 11 ARM64 with MSVC).

`tests/native/android` is the previous instrumented harness. It fakes the untyped Android SDK
and has not been updated for the generated glue; it does not compile against this release.
