using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.LocalDatabase;

public static class LocalDatabaseServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public ILocalDatabase LocalDatabase => services.GetRequiredService<ILocalDatabase>();
    }
}
