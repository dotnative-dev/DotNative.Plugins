using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.InAppWebView;

public static class InAppWebViewServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public IInAppWebView InAppWebView => services.GetRequiredService<IInAppWebView>();
    }
}
