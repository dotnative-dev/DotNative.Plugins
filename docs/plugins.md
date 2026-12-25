# Plugin catalog

There are 35 active package IDs. The 33 SDK projects build with DotNative.Plugins.Core by default. Hive and Localization need no host channels. All packages keep their own versions. Use the base FilePicker and SecureStorage IDs in place of the older .Standalone projects.

## MAUI, Avalonia and Uno

Use the .NET 10 packages built together from this tree. Add the adapter for your host (`DotNative.Plugins.Maui`, `DotNative.Plugins.Avalonia` or `DotNative.Plugins.Uno`), the desired plugin and Microsoft.Extensions.DependencyInjection. In an opened window or loaded page on the UI thread, register the host first. Here is a complete operation using DotNative.Preferences.

```csharp
using DotNative.Plugins;
using DotNative.Preferences;
using Microsoft.Extensions.DependencyInjection;

PluginHost.Register();
using var provider = new ServiceCollection()
    .AddPluginRuntime()
    .AddPreferences("com.example.reader")
    .BuildServiceProvider();
var settings = provider.GetRequiredService<IPreferences>();
await settings.SetAsync("theme", "light");
var theme = await settings.GetAsync("theme", "system");
```

The adapter owns channels and their shutdown. Keep a provider for the lifetime of its window, dispose it on close and build a fresh one after root replacement. AddPluginRuntime binds the current channels, presentation target and UI dispatcher. It preserves existing service registrations. Register application-specific options before resolving services. If a plugin registers IApplicationInitializer, call InitializeAsync on each initializer with the window's stopping token. The application owns platform permissions, signing, entitlements and third-party configuration.

## DotNative rc.7

Use a ProjectReference to the same plugin project. Set `-p:UseFrameworkChannels=true` on restore and build, or set the property in Directory.Build.props shared by the app and plugin projects. A framework source checkout supplied explicitly as DotNativeSourceRoot also selects this path. These builds are deliberately non-packable. Register services with the framework builder, for example `builder.Services.AddPreferences("com.example.reader")`. The application session provides channels and handles initializers.

The rc.7 framework already defines PluginRuntime, IPlatformChannels and IUiDispatcher. Referencing both assemblies in a single app produces conflicting type identities and separate registries. Keep the DNPLUGIN003 guard enabled. A single binary for all four frameworks requires a future DotNative release that consumes Core. The shared packages do not change previous releases.

## Limits by capability

- Shared hosts can use the native automatic wheel pickers on Android and iOS. The DotNative renderer supplies desktop wheel overlays, the optional Toast fallback and embedded Google Mobile Ads slots. Embedded banner requests on other hosts throw PlatformNotSupportedException. The native ad service is separate.
- Shared SVG returns SvgImage.OpenRead() for a PNG stream. Composition uses explicit Listen subscriptions. Dispose the subscription when the view closes.
- Geolocator requires the application's foreground state. Register a LocationLifecycle as IApplicationLifecycle and report Active, Background and Stopping transitions. It defaults to background and cancels pending requests on suspension.
- SDK support does not add OS backends. Check the individual plugin README. Mobile SDK dependencies, platform declarations and credentials remain the application's responsibility. Older verification tables cover their stated builds only.
- Typed calls use the existing v1 contract locks and generated platform bindings. The shared runtime supports managed-to-native methods and streams. Native-to-managed typed callbacks are outside this release. The runtime sources are adapted under MIT from [DotNative at 7edd5321](https://github.com/dotnative-dev/DotNative/tree/7edd5321d1a8a62b7104b696adaabac7f256ff08). For typed plugin compilation only, MSBuild downloads the rc.7 analyzer without importing the DotNative runtime.

## Add or pack a plugin

Use [typed contracts](standalone-plugins.md#create-a-typed-native-plugin) by default for new native services. Keep the public C# service separate from its internal channel interface. Generate bindings from that interface and commit them with the lock file. Pure managed plugins need no native contract.

Start with the [SDK template](../templates/DotNative.Plugin). First-party projects under plugins/DotNative.Name import `../SharedPlugin.props` after declaring the entry point. Keep each native backend and its buildTransitive assets inside the plugin. Never reference a UI framework directly in the default package. The catalog packer enforces this policy. Retain the SDK template's conditional framework build for external projects.

```sh
python3 scripts/pack-plugin.py --list
python3 scripts/pack-plugin.py DotNative.Camera --version 0.2.0-test.1 --output artifacts/camera
```

Omit --version to use the project version. Without --sdk-feed the packer builds Core and Build in a temporary feed. Distribute the matching SDK packages to consumers too. ImagePicker needs the corresponding FilePicker package. Nothing is published by the script.

## Verify all packages

Use a clean output directory, .NET 10 and the [SDK build prerequisites](../README.md). The first check restores each package in its own consumer and compares the restored package SHA-256. The second compiles one net10.0 consumer per host and checks runtime identity. Only the DotNative managed session runs there. Use the platform samples for native verification.

```sh
set -e
work=$(mktemp -d)
bash scripts/pack-standalone-plugins.sh
sdk="$PWD/artifacts/standalone-plugins/packages"
python3 scripts/pack-plugin.py --list > "$work/list"
while read -r id project channel; do
  python3 scripts/pack-plugin.py "$id" --output "$work/plugins" --sdk-feed "$sdk"
done < "$work/list"
python3 tests/verify-plugin-packages.py "$work/plugins" "$sdk"
python3 tests/verify-catalog-hosts.py "$work/plugins" "$sdk"
python3 tests/native/test-plugin-scaffold.py --template
python3 tests/verify-imports.py
```

## Original history

The [source inventory](migration/sources.json) records all 71 branch heads and 76 tag references from 35 repositories. Each original main tree entered through a merge with the upstream commit as a parent. Side branch commits remain reachable without applying their changes. Tag names and object IDs are recorded in the inventory. The original repositories retain the tags. To follow a file before import, use the recorded commit and original path, for example `git log <old-main-sha> -- README.md`. [DesktopShell](../archive/DotNative.DesktopShell) is retired and excluded from packing.

## Package entry points

| Package and source | Default build |
| --- | --- |
| [DotNative.AppTrackingTransparency](../plugins/DotNative.AppTrackingTransparency) | Shared SDK |
| [DotNative.Camera](../plugins/DotNative.Camera) | Shared SDK |
| [DotNative.Cognito](../plugins/DotNative.Cognito) | Shared SDK |
| [DotNative.Composition](../plugins/DotNative.Composition) | Shared SDK |
| [DotNative.Connectivity](../plugins/DotNative.Connectivity) | Shared SDK |
| [DotNative.DeviceInfo](../plugins/DotNative.DeviceInfo) | Shared SDK |
| [DotNative.FilePicker](../plugins/DotNative.FilePicker) | Shared SDK |
| [DotNative.Firebase](../plugins/DotNative.Firebase) | Shared SDK |
| [DotNative.Firebase.RemoteConfig](../plugins/DotNative.Firebase.RemoteConfig) | Shared SDK |
| [DotNative.Geolocator](../plugins/DotNative.Geolocator) | Shared SDK |
| [DotNative.GoogleMobileAds](../plugins/DotNative.GoogleMobileAds) | Shared SDK |
| [DotNative.Hive](../plugins/DotNative.Hive) | Portable .NET |
| [DotNative.ImagePicker](../plugins/DotNative.ImagePicker) | Shared SDK |
| [DotNative.InAppWebView](../plugins/DotNative.InAppWebView) | Shared SDK |
| [DotNative.Launcher](../plugins/DotNative.Launcher) | Shared SDK |
| [DotNative.LocalAuth](../plugins/DotNative.LocalAuth) | Shared SDK |
| [DotNative.LocalDatabase](../plugins/DotNative.LocalDatabase) | Shared SDK |
| [DotNative.LocalNotifications](../plugins/DotNative.LocalNotifications) | Shared SDK |
| [DotNative.Localization](../plugins/DotNative.Localization/src/DotNative.Localization) | Portable .NET |
| [DotNative.MapLauncher](../plugins/DotNative.MapLauncher) | Shared SDK |
| [DotNative.NativeDatePicker](../plugins/DotNative.NativeDatePicker) | Shared SDK |
| [DotNative.PackageInfo](../plugins/DotNative.PackageInfo) | Shared SDK |
| [DotNative.Paths](../plugins/DotNative.Paths) | Shared SDK |
| [DotNative.PdfView](../plugins/DotNative.PdfView) | Shared SDK |
| [DotNative.Permissions](../plugins/DotNative.Permissions) | Shared SDK |
| [DotNative.Preferences](../plugins/DotNative.Preferences) | Shared SDK |
| [DotNative.SecureStorage](../plugins/DotNative.SecureStorage) | Shared SDK |
| [DotNative.Sensors](../plugins/DotNative.Sensors) | Shared SDK |
| [DotNative.Share](../plugins/DotNative.Share) | Shared SDK |
| [DotNative.Svg](../plugins/DotNative.Svg) | Shared SDK |
| [DotNative.Toast](../plugins/DotNative.Toast) | Shared SDK |
| [DotNative.VideoPlayer](../plugins/DotNative.VideoPlayer) | Shared SDK |
| [DotNative.WebView](../plugins/DotNative.WebView) | Shared SDK |
| [DotNative.WheelDatePicker](../plugins/DotNative.WheelDatePicker) | Shared SDK |
| [DotNative.WheelTimePicker](../plugins/DotNative.WheelTimePicker) | Shared SDK |
