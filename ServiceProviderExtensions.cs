using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.SecureStorage;

public static class SecureStorageServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public ISecureStorage SecureStorage => services.GetRequiredService<ISecureStorage>();
    }
}
