using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.LocalAuth;

public static class LocalAuthServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public ILocalAuth LocalAuth => services.GetRequiredService<ILocalAuth>();
    }
}
