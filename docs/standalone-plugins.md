# DotNative.Plugins

Native service plugins for .NET applications. Write Kotlin for Android, Swift for Apple platforms, and C++ for Windows/Linux. Expose one C# API and use it from MAUI, Avalonia, Uno, or DotNative.

**Preview distribution through GitHub Releases; no packages are published to nuget.org.** See [download and isolated sample instructions](docs/github-preview.md). Native view embedding is outside the current scope. Firebase Remote Config is one implemented plugin, not the entire Firebase SDK.

## SDK and consumer requirements

This source tree targets .NET 10 throughout, including the build tools and
generated plugins. Use a stable .NET 10 SDK and the matching platform workloads.
Retarget consuming applications before using packages built from this branch.
Keep the platform suffix, for example `net10.0-android` or `net10.0-ios`.
Already published preview archives retain their original targets.

## Application code

Reference the plugin package and the adapter for your framework. Once the application's window/root view is ready, on its UI thread:

```csharp
using DotNative.Plugins;

PluginHost.Register(); // No arguments or DI container.
var digest = await StandalonePlugins.Probe.HashAsync(bytes);
```

The probe is a verification plugin that calls CryptoKit, Java MessageDigest, BCrypt, or OpenSSL. For DI-based services, call `new ServiceCollection().AddPluginRuntime()` after registration and add the desired plugin services. See the [catalog and host examples](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md).

MAUI uses a page's `Loaded` event, Avalonia uses an opened window or attached root view, and Uno uses the active window. Registration is idempotent for the active host. Adapters own native transport creation and teardown. Register again after replacing the owning window/root view. Background workers may call static plugin methods after registration. Registering multiple frameworks in one process is rejected rather than guessed.

## Create a typed native plugin

Use .NET 10. Build the preview.19 packages locally and configure the absolute
path to `artifacts/standalone-plugins/packages` as a NuGet source alongside
nuget.org for the new project. Use a fresh cache for same-version local builds.

```sh
bash scripts/pack-standalone-plugins.sh
dotnet new install ./artifacts/standalone-plugins/packages/DotNative.Plugins.Templates.0.1.0-preview.19.nupkg
dotnet new dotnative-plugin -n Acme.NativeInfo -o Acme.NativeInfo
cd Acme.NativeInfo
dotnet tool restore
dotnet tool run dotnative -- plugin generate --project .
dotnet tool run dotnative -- plugin generate --project . --check
dotnet pack -c Release
```

Edit the versioned `[NativeChannel]` interface in `NativeContract.cs` and rerun
generation. Implement the generated interfaces in Kotlin, Swift and C++. Commit
the five platform bindings and `dotnative/contracts.lock` together. Run the
`--check` command in CI to detect stale files. The compiler generates the C#
client during build. The example exposes it through `NativeApi.ReadAsync()`
and `INativeService`.

The template pins DotNative.Cli rc.7 as a local authoring tool. Consumers of
the shared package need neither the CLI nor the DotNative UI runtime. See
the generated README for project references, host registration and the separate
DotNative rc.7 build.

### Channel names

`NamedChannels.GetId("acme.location", 1)` requires a nonblank, well-formed
Unicode name. An unpaired UTF-16 surrogate throws `ArgumentException` before
lookup. If you construct names dynamically, avoid truncating inside a surrogate
pair. Valid names retain their existing IDs on all hosts.

## Native dependencies

`DotNative.Plugins.Build` imports transitive MSBuild targets. Android sources and Maven dependencies are assembled with Gradle and merged into the .NET Android application. Apple sources and pinned SDK archive manifests are compiled/linked into the application. Windows/Linux compile the C++ backend with the platform toolchain. Applications still need the appropriate platform SDKs and any service configuration, permissions, entitlements, or signing required by that plugin.

Android uses the .NET Android bridge to Kotlin; Apple and desktop use a small native ABI.

### Application-owned implementations

A plugin can expose an interface alongside its static API. Applications may supply
an implementation for an unsupported platform without using a DI container:

```csharp
using var registration = PluginImplementations.Register<IPermissions>(
    () => new AppPermissions());
var status = await Permissions.CheckAsync(PermissionKind.Camera);
```

`AppPermissions` can be a partial class split across the application's platform
files. It implements `IPermissions`; it does not extend a type inside the plugin
assembly. Keep the registration alive while it is needed. Duplicate registrations
are rejected; disposing an old registration cannot remove its replacement.
Native implementations still use `PluginHost.Register()` once the UI is ready.
Built-in Permissions and Sensors currently target Android/iOS; desktop applications
need their own implementations. SecureStorage and FilePicker include desktop backends.

Linux plugins can declare native build dependencies with
`<DotNativePkgConfig Include="gio-2.0" />`. The SDK resolves compiler/linker flags
through `pkg-config`. FilePicker requires GIO development headers at build time,
and a desktop session bus plus an installed file chooser portal backend at runtime.
SecureStorage requires an available Secret Service, such as GNOME Keyring.

## Build from source

The complete package build currently runs on macOS with .NET 10, the Android/iOS/Mac Catalyst workloads, Xcode, Android SDK, and JDK 17 installed:

```sh
./scripts/pack-standalone-plugins.sh
python3 tests/native/test-standalone-packaging.py
python3 tests/native/test-plugin-scaffold.py --template
```

Set `DOTNET` to a specific SDK executable when needed. Native consumers use only NuGet packages from the generated local feed. Each sample defines its feed/cache relative to this checkout. Desktop consumers additionally need the relevant C++ compiler; Linux's SHA256 probe needs OpenSSL development headers.

## Examples and verification

- `Samples/PluginHosts/Avalonia` and `Uno`: actual desktop applications with `--verify` mode.
- `Samples/PluginHosts/AvaloniaMobile` and `UnoMobile`: Android/iOS applications.
- `Samples/PluginHosts/Maui`: native probe with optional Firebase Remote Config. Supply your own local options file with `-p:FirebaseTestConfig=/path/to/firebase-test.json`; no credentials are committed.
- `plugins/DotNative.Firebase.RemoteConfig`: focused Android/Apple Firebase implementation.
- `tests/StandalonePlugins.NativeProbe`: native transport verification plugin.

See [verification results](docs/verification.md) for the precise platform, architecture, runtime checks, and remaining gaps. Passing one architecture does not establish support for every architecture or every plugin.

DotNative rc.7 owns its own channels. Use the plugin project reference with `-p:UseFrameworkChannels=true` and the DotNative application builder. The default packages use the shared SDK and are intended for MAUI, Avalonia and Uno.

## License

MIT. Third-party SDKs retain their respective licenses; see `THIRD_PARTY_NOTICES`.
