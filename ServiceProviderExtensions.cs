using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.MapLauncher;

public static class MapLauncherServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public IMapLauncher MapLauncher => services.GetRequiredService<IMapLauncher>();
    }
}
