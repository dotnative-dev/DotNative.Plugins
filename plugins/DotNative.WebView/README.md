# DotNative.WebView

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

Native in-app browser surfaces for DotNative on Android, iOS and macOS.

```csharp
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

For Android, add `android.permission.INTERNET` to the app manifest. iOS/macOS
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

The project targets .NET 10. The SDK compiles and links the selected platform sources.

## Service access

Import `DotNative.WebView` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.WebView;

var plugin = services.WebView;
```

The getter calls `GetRequiredService<IWebView>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddWebView(...)` before building the provider.

This version targets .NET 10 only. Use the .NET 10 SDK and C# 14.
When upgrading from .NET 9, replace the service method call with the
extension property shown above. Run `dotnet pack -c Release` to verify the build.
