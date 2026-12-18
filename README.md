# DotNative.WebView

Native in-app browser surfaces for DotNative on Android, iOS and macOS.

```csharp
using DotNative.WebViews;

builder.Services.AddWebView();
var browser = services.WebView;

await browser.OpenAsync(new Uri("https://example.com"), new WebViewOptions
{
    JavaScriptEnabled = false
});
await browser.GoBackAsync();
await browser.CloseAsync();
```

The plugin creates a native browser window/sheet with back, forward, reload and
close controls. It supports HTTP and HTTPS URLs, request headers, an optional
user agent, JavaScript evaluation, and current URL lookup. JavaScript is disabled
by default. Android blocks file/content access and mixed content.

With older tooling on Android, add `android.permission.INTERNET` to the app manifest. iOS/macOS
App Transport Security and Android cleartext-traffic policy still apply; use
HTTPS unless the application deliberately configures local HTTP access.

## Platform coverage

| Platform | Status |
| --- | --- |
| Android | Native `android.webkit.WebView` window |
| iOS | Native `WKWebView` full-screen sheet |
| macOS | Native `WKWebView` window |
| Windows | Not implemented |
| Linux | Not implemented |

This first package is a native top-level surface. It cannot be embedded in a
DotNative layout, clipped by a scroll view, or positioned as an inline widget.
DotNative's renderer does not yet expose a native-view plugin contract. Android,
iOS and macOS require the DotNative native-plugin build path; Windows/Linux apps
fail clearly because this package has no implementation for those platforms.

URL navigation and JavaScript execute in the platform WebView. Treat page
content and JavaScript as untrusted. The package does not grant file URL access,
intercept navigation, or provide a native-to-web message bridge.

## Source origin

This independently authored DotNative implementation is MIT licensed and uses
platform system WebView engines. See [source origin](ORIGIN.md).

## Build

The project targets .NET 10 and packages as `DotNative.WebView`. For a local
checkout beside `dotNative`, it references the framework source. A standalone
checkout uses the published `DotNative` NuGet package. Native source is compiled
and linked by DotNative's plugin build pipeline.

## Service access

Import `DotNative.WebViews` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.WebViews;

var plugin = services.WebView;
```

The getter calls `GetRequiredService<IWebView>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddWebView(...)` before building the provider.

This version targets .NET 10 only. Use the .NET 10 SDK and C# 14.
When upgrading from .NET 9, replace the service method call with the
extension property shown above. Run `dotnet pack -c Release` to verify the build.

Pass up to 64 request headers through `Headers`. The platform applies
them to the initial request. The result of JavaScript evaluation can be
null. Android returns JSON text, while Apple returns a string representation.

The package ID remains `DotNative.WebView`. Change the C# namespace import
to `DotNative.WebViews` to avoid the framework's `DotNative.WebView` type.

## Generated native bindings

The C# channel interface defines the wire format. After changing it, run
`dotnative plugin generate --project .` and commit the generated sources
with `dotnative/contracts.lock`. Check freshness with
`dotnative plugin generate --project . --check` and verify the packaged
files with `bash tests/pack.sh`. Run `dotnet restore` in the consuming app
after changing the package reference, then rebuild the native host.

## Native declarations

The plugin declares INTERNET on Android and links WebKit on iOS.

Automatic integration requires a development CLI and SDK supporting `dotnative plugin plan`. Run `dotnative plugin plan --project . --platform ios` or use `--platform android` in the app directory. The public rc.5 CLI requires manual platform setup. Build declarations do not request runtime consent.
