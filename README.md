# DotNative.InAppWebView

An advanced native browser surface for DotNative on Android, iOS and macOS. It
provides the same top-level browser controls as DotNative.WebView, plus loading
HTML with an HTTP(S) base URL and a cookie store API.

```csharp
using DotNative.InAppWebView;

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
blocks file/content access and mixed content. With older tooling on Android, add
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

Pass up to 64 request headers through `Headers`. The platform applies
them to the initial request. The result of JavaScript evaluation can be
null. Android returns JSON text, while Apple returns a string representation.

For trusted HTML, open a browser with JavaScript enabled and then call
`await browser.LoadHtmlAsync(html, baseUri, cancellationToken)`. The base URI
must use HTTP or HTTPS. Wait for the page to load before evaluating script.
`ClearCookiesAsync` affects the shared WebView cookie store.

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
