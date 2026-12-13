using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.GoogleMobileAds;

public static class MobileAdsServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public IAdMobAds AdMobAds => services.GetRequiredService<IAdMobAds>();

        public IPlacementMobileAds PlacementAds =>
            services.GetRequiredService<IPlacementMobileAds>();

        public IAdConsent AdConsent => services.GetRequiredService<IAdConsent>();

        public IMobileAds MobileAds => services.GetRequiredService<IMobileAds>();
    }
}
