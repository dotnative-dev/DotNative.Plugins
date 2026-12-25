using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.Hive;

public static class HiveServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered boxes using the provider's DI lifetime.</summary>
        public IHive Hive => services.GetRequiredService<IHive>();
    }
}
