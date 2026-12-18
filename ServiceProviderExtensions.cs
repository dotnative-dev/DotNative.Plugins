using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.WebViews;

public static class WebViewServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public IWebView WebView => services.GetRequiredService<IWebView>();
    }
}
