using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.AppTrackingTransparency;

public static class AppTrackingTransparencyServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public IAppTrackingTransparency AppTrackingTransparency =>
            services.GetRequiredService<IAppTrackingTransparency>();
    }
}
