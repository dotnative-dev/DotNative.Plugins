# DotNative.InAppWebView

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

An advanced native browser surface for DotNative on Android, iOS and macOS. It
provides the same top-level browser controls as DotNative.WebView, plus loading
HTML with an HTTP(S) base URL and a cookie store API.

```csharp
builder.Services.AddInAppWebView();
var browser = services.InAppWebView;
await browser.OpenAsync(new Uri("https://example.com"), new InAppWebViewOptions
{
    JavaScriptEnabled = true
});
await browser.SetCookieAsync(new Uri("https://example.com"), "session", "abc");
var cookies = await browser.GetCookiesAsync(new Uri("https://example.com"));
```

JavaScript is disabled by default. Enable it only for content you trust. Android
blocks file/content access and mixed content. For Android, add
`android.permission.INTERNET` to the app manifest. App Transport Security and
Android cleartext policy still apply; HTTPS is recommended.

| Platform | Native backend |
| --- | --- |
| Android | `android.webkit.WebView` |
| iOS | `WKWebView` |
| macOS | `WKWebView` |
| Windows | Not implemented |
| Linux | Not implemented |

The browser is presented as a native top-level surface; it cannot be embedded in
a DotNative layout or clipped by a scroll view until the renderer exposes its
native-view plugin contract. The cookie API stores cookies in the system WebView
store. `GetCookiesAsync` returns a `name=value` header string. Cookie behavior can
vary by platform policy and storage lifecycle. This package does not implement a
JavaScript-to-C# message bridge, request interception, custom schemes, or file
URL access.

## Source origin

This independently authored DotNative implementation is MIT licensed.
See [source origin](ORIGIN.md).

## Service access

Import `DotNative.InAppWebView` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.InAppWebView;

var plugin = services.InAppWebView;
```

The getter calls `GetRequiredService<IInAppWebView>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddInAppWebView(...)` before building the provider.

This version targets .NET 10 only. Use the .NET 10 SDK and C# 14.
When upgrading from .NET 9, replace the service method call with the
extension property shown above. Run `dotnet pack -c Release` to verify the build.
