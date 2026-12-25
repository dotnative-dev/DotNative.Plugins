# DotNative.PdfView

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

Native in-app PDF presentation for DotNative on Android, iOS, macOS and Windows, without MAUI or a WebView. Android uses the operating system `PdfRenderer`; iOS and macOS use `PDFKit.PDFView`; Windows renders pages with `Windows.Data.Pdf` into a Win32 window. Linux is not supported yet (see below). This is a native viewer adapter, not a new PDF engine.

```csharp
services.AddPdfViewer();
await services.GetRequiredService<IPdfViewer>().PresentAsync(
    new Uri(configuredPublicDocumentUrl), new PdfViewOptions(localizedTitle),
    progress: downloadProgress, cancellationToken: screenLifetime);
```

Requires .NET 10 SDK; targets net10.0. `services.PdfViewer` is the C# 14 accessor. `PresentAsync` downloads and presents a full-screen native viewer, and normally completes after closing and releasing the document. Cancellation stops download or requests native dismissal; the channel cancellation may complete before the native UI dismissal animation/cleanup finishes. A second presentation during cleanup returns `busy`, which callers may retry. Linux and other unsupported platforms fail explicitly with `PlatformNotSupportedException`.

The application owns loading/error/retry UI, title, document URL and screen/account cancellation. Download bytes and optional content length are reported through `IProgress<PdfDownloadProgress>`. Native rendering has a loading indicator; parser/render errors fail the presentation task. There is no fake success or external-browser substitution. An external-open fallback is a separate explicit app action.

## Viewer and cache

- All pages are reachable. Android: previous/next buttons or vertical swipe, page count, pinch/pan/double-tap zoom, system Back/close. iOS: continuous vertical PDFKit scrolling, pinch zoom, page count and close.
- Public HTTPS URLs only; no credentials/cookies/auth headers. Every redirect is validated and the chain is bounded. This is not a DNS sandbox; callers must supply trusted public document URLs.
- Streaming download bounded by actual bytes, atomic private cache writes, PDF signature validation, TTL and bounded oldest-file eviction. Defaults: 32 MiB, 7 days, 20 files. Native invalid/corrupt/password-protected documents invalidate their cache entry so retry downloads again.
- Android renders one bounded bitmap per requested page and closes page/renderer/file resources on exit. iOS removes observers and releases PDFDocument on exit. Backgrounding closes the viewer.
- PDF links are inert: Android renders pixels, iOS strips link annotations from the in-memory document. Password entry, search, form editing and annotation editing are not part of this preview.

The native host supplies the app-private cache directory before downloading, so Android does not depend on a desktop-style managed temporary path. `PdfViewOptions.Labels` localizes native Close/Previous/Next labels.

## Desktop

- macOS: a PDFKit `PDFView` in a sheet on the key window (continuous vertical scrolling, pinch/scroll, previous/next buttons with the localized labels, page count, Close button, Escape). Compile-checked and smoke-tested with `tests/native/mac/run.sh`.
- Windows: `Windows.Data.Pdf` renders one bounded bitmap per page (at most 2 x and 2048 px) into an owned top-level window that disables its host window while open: previous/next buttons, arrow/Page keys and mouse wheel to turn pages, Ctrl+wheel/double-click zoom with drag panning, Close/Escape. Smoke-tested with `tests/native/windows/Harness.cpp` (compiled with `cl /std:c++17 /EHsc /MD`, the flags the DotNative desktop build uses).
- Linux: not implemented. A poppler-glib viewer needs `pkg-config` cflags/libs for `poppler-glib` in the plugin archive and the app link; the DotNative desktop plugin build only passes `pkg-config gtk4` flags and has no way for a plugin to declare more native libraries.

## Native setup

Use the published release source tag in a DotNative dependency manifest. For source ProjectReference consumers, import `buildTransitive/DotNative.PdfView.targets`; NuGet consumers import it automatically. The target registers `PdfViewPlugin`, its Kotlin/Swift/C++ sources and the `PDFKit` framework on iOS and macOS.

Android needs INTERNET permission for download and the DotNative host's platform-channel runtime. No location/storage permission, FileProvider or bundled PDFium `.so` is used. Supported source targets are android-arm64/android-x64/linux-bionic-arm64 and ios-arm64/iossimulator-arm64. iOS uses private temporary storage and HTTPS; no ATS exception is needed. Build with the supported DotNative host toolchain and deployment targets.

## Typed channel contract

The `dotnative.pdf-view` channel is declared once in `PdfViewContract.cs` (`cacheDirectory`, `present`, and the `invalid_pdf` error). `Platform/*/DotNative.PdfView.Contracts.g.*` and `dotnative/contracts.lock` are generated from it with `dotnative plugin generate` (run `--check` in CI) and the Swift/Kotlin plugins implement the generated `PdfViewApi`. The wire protocol is unchanged: method names, argument maps and error codes are the original ones, so older managed or native halves still interoperate.

## Validation

```sh
dotnet run --project tests --artifacts-path /tmp/pdf-tests
```

Managed tests cover the typed wire (against a legacy native without handshake and a handshaking native), URL/options, redirects, byte limits, corrupt cache, expiry/eviction, concurrent download, cancellation, exclusive presentation, native error invalidation and unavailable platforms. Native validation results and repeatable harness instructions are in `tests/native/README.md`. Emulator/simulator checks do not establish physical-device or whole-application readiness.
