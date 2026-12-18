using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.LocalNotifications;

public static class LocalNotificationsServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public ILocalNotifications LocalNotifications =>
            services.GetRequiredService<ILocalNotifications>();
    }
}
