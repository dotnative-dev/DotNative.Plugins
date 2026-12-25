using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.Plugins;

public static class DeviceInfoServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public IDeviceInfo DeviceInfo => services.GetRequiredService<IDeviceInfo>();
    }
}
