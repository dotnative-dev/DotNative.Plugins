# DotNative.SecureStorage

Secure storage for Android, iOS, macOS, Windows and Linux through one C# API.

| Platform | Backend |
| --- | --- |
| Android (API 30+ app baseline) | Preferences DataStore containing a Tink AES-256-GCM encrypted map; encrypted Tink keyset wrapped by Android Keystore |
| iOS (16+) | Native Keychain generic-password items |
| macOS | Keychain |
| Windows | Credential Manager |
| Linux | Secret Service through libsecret |

There is no plaintext fallback. Android encrypts both key names and values as one
payload, binds ciphertext to the application namespace, and stores DataStore and
the encrypted keyset under `noBackupFilesDir`. The Keystore master key is
non-exportable. Missing/corrupt key material fails; it never resets existing secrets.
Android storage is intended for a single application process; multiple processes
sharing a namespace are not supported by this Preferences DataStore backend.
iOS uses `AfterFirstUnlockThisDeviceOnly`, disables iCloud synchronization and
scopes every operation by service/application ID. Keychain entries can survive
an uninstall; Android entries do not. No cross-library data migration is provided.

```csharp
builder.Services.AddSecureStorage();
var secure = provider.SecureStorage;
await secure.WriteAsync("refresh-token", token, cancellationToken);
var restored = await secure.ReadAsync("refresh-token", cancellationToken);
```

`WriteAsync(key, null)` deletes; `ReadAsync` returns `null` for a missing key and preserves empty strings. `DeleteAsync` is idempotent. `ContainsKeyAsync`, `ReadAllAsync` and `DeleteAllAsync` use only the app's namespace. Calls are serialized within the process and across same-user app processes. Cancellation before dispatch prevents an operation; Keychain/credential manager/Secret Service calls already in progress finish and report their result.

Linux needs `libsecret-1` and a running Secret Service such as GNOME Keyring or KWallet. If the native library or unlocked secret service is unavailable, the call fails with `SecureStorageUnavailableException`. macOS secrets are generic-password Keychain items keyed by app ID/account. Windows stores UTF-8 credentials in Credential Manager with user-profile persistence; one value is limited to 2560 bytes. Linux Secret Service labels and attributes may be visible to the session's keyring UI. Errors retain OS status; no protected-store failure is converted into a successful write.

The API provides CRUD operations, nullable write/delete semantics and read-all enumeration. This package does not migrate records from other libraries, and its native formats are not compatible with other storage libraries. App identifier and service configuration must match between app instances that share these values.

Build locally: `dotnet build -p:DotNativeSourceRoot=../dotNative`. macOS Keychain, Windows Credential Manager, and Linux Secret Service (GNOME Keyring on Debian 12 ARM64) passed CRUD, enumeration, deletion, and separate-process persistence checks. Linux requires an unlocked Secret Service and never falls back to plaintext.

## Typed channel contract

The mobile channel (`dotnative.secure-storage`, version 1) is declared in `SecureStorageContract.cs`
and the native protocol, codecs and registration in `Platform/*/DotNative.SecureStorage.Contracts.g.*` are generated with
`dotnative plugin generate` (check with `--check`; the lock is `dotnative/contracts.lock`). The wire
method names and argument shapes are those of the original untyped protocol. Building the contract
needs a DotNative checkout that contains the generator (`-p:DotNativeSourceRoot=...`); the
`PackageReference` fallback gains it with the next DotNative release. Wire tests:
`dotnet run --project tests/DotNative.SecureStorage.Tests -p:DotNativeSourceRoot=../dotNative`.

## Native desktop plugin

`Platform/Mac` (Keychain), `Platform/Windows` (Credential Manager, `CredWriteW`/`CredReadW`/`CredDeleteW`/`CredEnumerateW`)
and `Platform/Linux` (Secret Service through libsecret's synchronous API, loaded at run time, so no
libsecret headers are needed to build) implement the same contract for a desktop renderer. They store
items exactly like the managed `SystemSecureStorage` (macOS service = application ID, account = key;
Windows `DotNative/<app>/<key>`; Linux schema `org.dotnative.SecureStorage`), so both see the same
secrets. `SecureStorage.Create(channels, target, id)` uses them when the desktop target is not the
machine of the process (previously `PlatformNotSupportedException`); a local desktop target keeps
calling the OS store directly (with the cross-process lock). Store calls run on a worker thread, never
the UI thread. Windows limits a secret to 2560 UTF-8 bytes (`invalid_argument`), Linux rejects NUL.
Host tests: `tests/native/secure-storage-host-test.cpp` (in-memory store, or the real Windows store
with `-DREAL_BACKEND`) and `tests/native/mac-keychain-smoke.swift` (real Keychain).

## Direct use

`SecureStorage.Create(channels, target, applicationId: null)` creates the correct
implementation without DI registration. Keep the instance in the class that uses
it. Pass the active host's `IPlatformChannels` and `PresentationTarget`; no global
host is retained. Native storage defaults to the application namespace. Desktop
storage uses the entry assembly name unless an explicit application ID is supplied.
Desktop callers may pass null channels. Existing `AddSecureStorage` registration remains optional.

## Service access

Import `DotNative.SecureStorage` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.SecureStorage;

var plugin = services.SecureStorage;
```

The getter calls `GetRequiredService<ISecureStorage>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddSecureStorage(...)` before building the provider.

Requires .NET 10 SDK; targets `net10.0` (C# 14 or later).

## Native build integration

Register `AddSecureStorage()` once. Android and iOS use the application id already on the package. Pass an explicit name only for a desktop store that should not follow the entry assembly. DI selects native channels for
an Android/iOS presentation target, including a desktop development host driving
a mobile renderer, and the existing local OS backend for desktop.

Native source and Android dependency declarations ship inside the NuGet package.
The current DotNative CLI stages `Platform/Android/dependencies.gradle`; the app
publish pipeline uses the `DotNativeAndroidGradle` MSBuild item. Both paths include
DataStore 1.2.1, Tink Android 1.23.0 and coroutines Android 1.10.2 automatically.
Use a framework/CLI build containing this dependency integration; an older
preview CLI does not stage these dependencies. Source development can use a
`ProjectReference`; for the app publish path, import this plugin's
`buildTransitive/DotNative.SecureStorage.targets` when using a source reference
(NuGet imports it automatically). iOS links the Security framework. Native channels currently limit each encoded
request/reply to 1 MiB, including `ReadAllAsync` results. Cancellation prevents
queued operations when possible; an OS write already in progress may complete.

## Development and verification

Reference this project from a small DotNative app, register the service, and call
write/read/delete from its UI on the target OS. For persistence, write a test
value, fully stop the app, launch it again, read it, and delete it. Exercise
missing keys, empty strings, read-all, delete-all, cancellation, namespace
isolation and unavailable protected storage as well.

C# builds for net10.0 and native compilation are distinct from runtime
verification. Desktop runtime evidence is described above. The new Android/iOS
backends need device/simulator runtime verification; compilation alone does not
establish Keystore/Keychain persistence or device behavior.

The package does not depend on DotNative.Paths: desktop lock files use the same
OS temporary-directory/application-ID location directly. This prevents a
desktop-only Paths plugin from being discovered during mobile preview.

## Source layout

- `ISecureStorage.cs`: shared application contract.
- `SecureStorage.cs` and `SecureStorageServices.cs`: platform selection and DI registration.
- `ChannelSecureStorage.cs`: Android/iOS channel client.
- `SystemSecureStorage.cs`: shared desktop validation, locking and execution.
- `Platform/macOS/MacOSSecureStorageBackend.cs`: Keychain and CoreFoundation interop.
- `Platform/Windows/WindowsSecureStorageBackend.cs`: Windows Credential Manager.
- `Platform/Linux/LinuxSecureStorageBackend.cs`: libsecret / Secret Service.
- `Platform/Android/` and `Platform/iOS/`: Kotlin and Swift implementations.

The desktop backends remain in the same managed assembly; splitting the source files does not change runtime platform selection.

### iOS internals

`SecureStoragePlugin.swift` explicitly registers each channel operation.
`SecureStorageRequest.swift` validates its inputs. One `KeychainWorker` actor
serializes storage access; its Read, Write, ReadAll and Delete extension files
contain the individual operations. Delete and DeleteAll share the same OS deletion
helper, with a single-key query or a whole-service query respectively.

### Without plugin DI registration

Within DotNative startup, UI/lifecycle callbacks or their async continuations:

```csharp
// After login:
await SecureStorage.WriteAsync("refresh-token", refreshToken);
// On a later startup:
var saved = await SecureStorage.ReadAsync("refresh-token");
// During logout:
await SecureStorage.DeleteAsync("refresh-token");
```

No `AddSecureStorage()` or application argument is required. For manual construction,
use `var storage = SecureStorage.Create()` and pass that `ISecureStorage` to your objects.
The runtime selects the current session's channels and renderer target, including remote
preview. Calls without a current context or after shutdown fail explicitly; no global
last-created application is used. Independent threads should receive an explicit service.
Do not retain it beyond its application session. Static calls use the default namespace
and do not resolve custom DI registrations. Constructor injection remains available.

This API requires the matching framework source containing `PluginRuntime`; older
published framework packages do not provide it yet.

## .NET 10 host selection

The root project builds the framework package. The historical GitHub release
`DotNative.SecureStorage@0.1.0-preview.18` used the standalone SDK. The
`Standalone/` project now packs as `DotNative.SecureStorage.Standalone`.
Its namespace and assembly name remain unchanged. Select one host per app.
See [standalone host examples](Standalone/README.md).

For a standalone build, download the matching [SDK packages](https://github.com/kantagara/DotNative.Plugins/releases/tag/v0.1.0-preview.18) into a local feed. Run `dotnet pack Standalone/DotNative.SecureStorage.csproj -c Release -p:RestoreAdditionalProjectSources=/absolute/path/to/feed`.

## Framework package

Build the framework candidate with `dotnet pack DotNative.SecureStorage.csproj -c Release -o ../feed`.
With that folder registered as a NuGet source, run
`dotnative plugin add DotNative.SecureStorage@0.1.0-preview.19` in a DotNative app using the development CLI.
For the rc.5 CLI, append `--registration DotNative.SecureStorage.AddSecureStorage`.
This package uses the DotNative framework's service types. Do not add
`DotNative.Plugins.Core` from the standalone SDK to the same app.

Run `DOTNATIVE_STANDALONE_FEED=/absolute/path/to/feed bash tests/pack.sh` to check both host packages and the standalone build import.
