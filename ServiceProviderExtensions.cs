using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.Preferences;

public static class PreferencesServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public IPreferences Preferences => services.GetRequiredService<IPreferences>();
    }
}
