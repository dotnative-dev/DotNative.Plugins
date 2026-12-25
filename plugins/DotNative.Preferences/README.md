# DotNative.Preferences

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

Typed app-scoped preferences for Android, iOS, macOS, Windows and Linux. Mobile uses a typed native channel backed by SharedPreferences on Android and UserDefaults on iOS; desktop uses the same channel, implemented natively on macOS (UserDefaults), Windows and Linux (JSON file). Keys are isolated by application ID. These stores are for settings, not secrets.

```csharp
var preferences = Preferences.Create(channels, target);
await preferences.SetAsync("theme", "dark", cancellationToken);
var theme = await preferences.GetAsync("theme", "system", cancellationToken);
```

Supported values are `string`, `bool`, `int`, `long`, finite `double` and `string[]`. Missing keys return the supplied fallback. Wrong-type or malformed stored values throw instead of being coerced. `RemoveAsync`, `ContainsKeyAsync` and `ClearAsync` cover deletion and enumeration needs. Calls accept cancellation; a cancellation before the atomic file replacement prevents the write, while a committed write is reported as complete.

Desktop storage is a versionable UTF-8 JSON file under the app's application-data directory. A cross-process exclusive lock and write-to-temp/rename prevent lost concurrent updates and partial files. The file has a 4 MiB limit. Preferences are ordinary data and **are not encrypted**; put credentials in SecureStorage. Rapid calls serialize for consistent read/modify/write behavior.

Build locally: `dotnet build -c Release`. macOS, Windows 11 ARM64, and Linux ARM64 (Debian 12 container) passed typed roundtrip and concurrent access checks.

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

Requires .NET 10 SDK; targets `net10.0` (C# 14 or later).

## Typed channel contract

`dotnative.preferences` (version 1) is declared in `PreferencesContract.cs`; the Swift, Kotlin
and C++ protocols in `Platform/*/DotNative.Preferences.Contracts.g.*` and `dotnative/contracts.lock` are generated
with `dotnative plugin generate --project .` (`--check` verifies them). Reads
(`getString`, `getBool`, `getInteger`, `getDouble`, `getStringList`, `contains`) are synchronous
native methods; `set*`, `remove` and `clear` are asynchronous. The public `IPreferences` API is unchanged.

**Breaking wire change (preview.3).** The previous untyped protocol multiplexed every value type through `get` and
`set` with a dynamic `value`, which a typed contract cannot express, so those two methods are
now one per value type. `contains`, `remove` and `clear` keep their names and argument names.
Mixed old and new native/managed code (for example a hot-reload host with an older device app) fails; use matching versions. They are packaged together.

Typed protocol errors: `type_mismatch` (the key holds another type; surfaces as
`InvalidDataException`), `invalid_arguments`, `invalid_value`, `preferences_failed`.



## Native desktop stores

`Preferences.Create` uses the native channel on macOS, Windows and Linux (when channels are supplied;
`Create(null, ...)` still returns `FilePreferences`):

- macOS: `UserDefaults` suite `dotnative.preferences.<application>` (same store as iOS).
- Windows: `%LOCALAPPDATA%\<application>\preferences.json` (a JSON file, not the registry).
- Linux: `$XDG_CONFIG_HOME/<application>/preferences.json` (default `~/.config`).

The application is the explicit ID or the entry assembly name. Writes replace the file atomically under an
exclusive `preferences.json.lock`; the file is limited to 4 MiB; entries of a type this plugin does not read are
preserved. Preferences are not encrypted.

**Migration from `FilePreferences`.** On first use per application ID, if the old file store
(`Application Support`, `$XDG_DATA_HOME` or `%LOCALAPPDATA%` `preferences.json`) exists and the native store has no
marker key `dotnative.migrated.file-preferences`, every entry is copied (string, bool, integer, double, string[]) into
the native store, keys that already exist natively are not overwritten, the marker is written, and the old file is
renamed to `preferences.json.migrated` (never deleted). The copy runs under the old store's lock, so concurrent
processes migrate one at a time; later runs see the marker or no file and do nothing. Whole-number doubles are stored
by `FilePreferences` without a fraction and migrate as integers; `GetAsync<double>` still reads them. Entries of other
JSON types stay in the `.migrated` file.

**Fallback.** If no native plugin is registered (`missing_plugin`), the instance uses `FilePreferences` for the rest of
its life. `Preferences.CreateNative` selects the native channel without migration or fallback.

## v0.1.0-preview.3 validation

Managed tests (`tests/Managed`) cover file storage and the typed channel against a fake native
(wire shapes, sync reads, errors, cancellation, namespaces):

```sh
dotnet run --project tests/Managed -f net10.0 -p:DotNativeSourceRoot=../dotNative
```

`tests/native/desktop/preferences-host-test.cpp` drives the Windows/Linux implementation through the generated glue (also run on Windows 11 ARM64 with MSVC).

`tests/native/android` is the previous instrumented harness. It fakes the untyped Android SDK
and has not been updated for the generated glue; it does not compile against this release.
