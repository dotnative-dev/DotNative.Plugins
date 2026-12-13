using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.Share;

public static class ShareServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public IShare Share => services.GetRequiredService<IShare>();
    }
}
