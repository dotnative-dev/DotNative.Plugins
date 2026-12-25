using System;
using System.Threading;
using System.Threading.Tasks;
using DotNative.Plugins;

namespace DotNative.PdfView;

/// <summary>
/// The wire contract of <c>dotnative.pdf-view</c>. Method names and argument shapes are the
/// original untyped protocol, byte for byte, so natives and managed code of different releases
/// stay compatible. Native sources are generated from this file:
/// <c>dotnet run --project &lt;DotNative&gt;/tools/DotNative.Cli -- plugin generate --project .</c>.
/// <para>
/// Both methods are asynchronous: <c>present</c> completes only when the user closes the viewer,
/// and <c>cacheDirectory</c> is answered by the UI thread like every other request.
/// </para>
/// </summary>
[NativeChannel("dotnative.pdf-view", Version = 1)]
internal interface IPdfViewApi
{
    /// <summary>The platform's private cache directory for downloaded PDFs (an absolute path).</summary>
    Task<string> CacheDirectoryAsync(CancellationToken cancellationToken = default);

    /// <summary>Presents the cached PDF at <paramref name="path"/> and completes when the viewer
    /// closes. Cancelling closes the viewer. Fails with <see cref="InvalidPdfException"/> when the
    /// document cannot be opened or rendered, with <c>busy</c> while another viewer is open.</summary>
    [NativeThrows(typeof(InvalidPdfException))]
    Task PresentAsync(
        string path,
        string title,
        int initialPage,
        string closeLabel,
        string previousLabel,
        string nextLabel,
        CancellationToken cancellationToken = default
    );
}

/// <summary>The native viewer could not open or render the document.</summary>
[NativeError("invalid_pdf")]
internal sealed partial class InvalidPdfException : NativeChannelException;
