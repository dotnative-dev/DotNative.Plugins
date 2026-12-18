using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.Geolocator;

public static class GeolocatorServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public IGeolocator Geolocator => services.GetRequiredService<IGeolocator>();
    }
}
