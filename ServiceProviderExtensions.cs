using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.PdfView;

public static class PdfViewerServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public IPdfViewer PdfViewer => services.GetRequiredService<IPdfViewer>();
    }
}
