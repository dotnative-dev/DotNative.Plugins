# Plugin catalog

Use this repository for changes to the first-party plugins below. Each package has its own project, NuGet ID and version. The SDK and its adapters have their own release process.

## Choose a host

The shared SDK defines contracts and registration. Its MAUI, Avalonia and Uno adapters connect compatible plugins to a host. A plugin needs a matching contract version, native backend, build integration and host lifecycle on each target. Sharing a service specification makes the API reusable. Confirm the supported hosts and operating systems in each project's documentation before choosing a binary.

DotNative rc.7 supplies its own channel types. Keep DotNative and DotNative.Plugins.Core out of the same application. For FilePicker and SecureStorage, choose the base ID in a DotNative application and the .Standalone ID with the SDK. Existing standalone FilePicker consumers should change their package reference to DotNative.FilePicker.Standalone. The assembly and namespace are unchanged. Sensors defaults to the SDK here. Its optional framework source build shares that ID and must not be distributed as the same package version.

## Pack one plugin

Run from the repository root with the .NET 10 SDK, Python 3 and the prerequisites of the selected project. Android builds may need a JDK and the Android workload.

```sh
python3 scripts/pack-plugin.py --list
python3 scripts/pack-plugin.py DotNative.Camera --version 0.2.0-test.1 --output artifacts/camera
```

Omit --version to use the project version. The override applies only to the selected package. ImagePicker depends on FilePicker rc.7 independently of its own version. For SDK plugins the script builds Core and Build in a temporary feed unless you provide --sdk-feed. Make those dependencies available to consumers too. The script validates the archive and writes one package without publishing. Before a release, coordinate existing package IDs with the framework release owner, check NuGet ownership and versions, and verify native execution in each supported host.

## Verify the catalog

Use fresh output directories and a full Git history. These checks build one external net10.0 consumer per plugin, using a shared initially empty cache and comparing each restored package against its local SHA-256. They do not run native backends.

```sh
set -e
work=$(mktemp -d)
dotnet pack src/DotNative.Plugins.Core -c Release -o "$work/sdk"
dotnet pack packaging/DotNative.Plugins.Build -c Release -o "$work/sdk"
python3 scripts/pack-plugin.py --list > "$work/list"
while read -r id project channel; do
  python3 scripts/pack-plugin.py "$id" --output "$work/plugins" --sdk-feed "$work/sdk"
done < "$work/list"
python3 tests/verify-plugin-packages.py "$work/plugins" "$work/sdk"
python3 tests/verify-imports.py
```

## Original history

The [source inventory](migration/sources.json) records all 71 branch heads and 76 tag references from 35 repositories. Each original main tree entered through a merge with the upstream commit as a parent. Side branch commits remain reachable without applying their changes. Tag names and object IDs are recorded in the inventory. The original repositories retain the tags. To follow a file before import, use the recorded commit and original path, for example `git log <old-main-sha> -- README.md`. [DesktopShell](../archive/DotNative.DesktopShell) is retired and excluded from packing.

## Package entry points

The dependency column describes direct package dependencies on the two hosts. A dash makes no claim about platform support.

| Package and source | Host dependency |
| --- | --- |
| [DotNative.AppTrackingTransparency](../plugins/DotNative.AppTrackingTransparency) | DotNative |
| [DotNative.Camera](../plugins/DotNative.Camera) | DotNative |
| [DotNative.Cognito](../plugins/DotNative.Cognito) | DotNative |
| [DotNative.Composition](../plugins/DotNative.Composition) | DotNative |
| [DotNative.Connectivity](../plugins/DotNative.Connectivity) | DotNative |
| [DotNative.DeviceInfo](../plugins/DotNative.DeviceInfo) | — |
| [DotNative.FilePicker](../plugins/DotNative.FilePicker) | DotNative |
| [DotNative.FilePicker.Standalone](../plugins/DotNative.FilePicker/Standalone) | DotNative.Plugins.Core |
| [DotNative.Firebase](../plugins/DotNative.Firebase) | DotNative |
| [DotNative.Firebase.RemoteConfig](../plugins/DotNative.Firebase.RemoteConfig) | DotNative.Plugins.Core |
| [DotNative.Geolocator](../plugins/DotNative.Geolocator) | DotNative |
| [DotNative.GoogleMobileAds](../plugins/DotNative.GoogleMobileAds) | DotNative |
| [DotNative.Hive](../plugins/DotNative.Hive) | — |
| [DotNative.ImagePicker](../plugins/DotNative.ImagePicker) | DotNative |
| [DotNative.InAppWebView](../plugins/DotNative.InAppWebView) | DotNative |
| [DotNative.Launcher](../plugins/DotNative.Launcher) | DotNative |
| [DotNative.LocalAuth](../plugins/DotNative.LocalAuth) | DotNative |
| [DotNative.LocalDatabase](../plugins/DotNative.LocalDatabase) | DotNative |
| [DotNative.LocalNotifications](../plugins/DotNative.LocalNotifications) | DotNative |
| [DotNative.Localization](../plugins/DotNative.Localization/src/DotNative.Localization) | — |
| [DotNative.MapLauncher](../plugins/DotNative.MapLauncher) | DotNative |
| [DotNative.NativeDatePicker](../plugins/DotNative.NativeDatePicker) | DotNative |
| [DotNative.PackageInfo](../plugins/DotNative.PackageInfo) | DotNative |
| [DotNative.Paths](../plugins/DotNative.Paths) | DotNative |
| [DotNative.PdfView](../plugins/DotNative.PdfView) | DotNative |
| [DotNative.Permissions](../plugins/DotNative.Permissions) | DotNative |
| [DotNative.Preferences](../plugins/DotNative.Preferences) | DotNative |
| [DotNative.SecureStorage](../plugins/DotNative.SecureStorage) | DotNative |
| [DotNative.SecureStorage.Standalone](../plugins/DotNative.SecureStorage/Standalone) | DotNative.Plugins.Core |
| [DotNative.Sensors](../plugins/DotNative.Sensors) | DotNative.Plugins.Core |
| [DotNative.Share](../plugins/DotNative.Share) | DotNative |
| [DotNative.Svg](../plugins/DotNative.Svg) | DotNative |
| [DotNative.Toast](../plugins/DotNative.Toast) | DotNative |
| [DotNative.VideoPlayer](../plugins/DotNative.VideoPlayer) | DotNative |
| [DotNative.WebView](../plugins/DotNative.WebView) | DotNative |
| [DotNative.WheelDatePicker](../plugins/DotNative.WheelDatePicker) | DotNative |
| [DotNative.WheelTimePicker](../plugins/DotNative.WheelTimePicker) | DotNative |
