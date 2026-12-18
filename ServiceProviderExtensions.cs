using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.Camera;

public static class CameraServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public ICamera Camera => services.GetRequiredService<ICamera>();
    }
}
