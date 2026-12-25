using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.Paths;

public static class PathsServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public IPaths Paths => services.GetRequiredService<IPaths>();
    }
}
