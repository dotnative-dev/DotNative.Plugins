using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.Connectivity;

public static class ConnectivityServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public IConnectivity Connectivity => services.GetRequiredService<IConnectivity>();
    }
}
