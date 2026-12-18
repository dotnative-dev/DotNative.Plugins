using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.Sensors;

public static class SensorsServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public ISensors Sensors => services.GetRequiredService<ISensors>();
    }
}
