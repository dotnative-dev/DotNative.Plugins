using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.Firebase;

public static class FirebaseServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the shared Firebase app using the provider's DI lifetime.</summary>
        public IFirebaseApp FirebaseApp => services.GetRequiredService<IFirebaseApp>();

        /// <summary>Resolves Firebase Analytics using the provider's DI lifetime.</summary>
        public IFirebaseAnalytics FirebaseAnalytics => services.GetRequiredService<IFirebaseAnalytics>();

        /// <summary>Resolves Firebase Crashlytics using the provider's DI lifetime.</summary>
        public IFirebaseCrashlytics FirebaseCrashlytics =>
            services.GetRequiredService<IFirebaseCrashlytics>();

        /// <summary>Resolves Firebase Cloud Messaging using the provider's DI lifetime.</summary>
        public IFirebaseMessaging FirebaseMessaging => services.GetRequiredService<IFirebaseMessaging>();

        /// <summary>Resolves Firebase Remote Config using the provider's DI lifetime.</summary>
        public IFirebaseRemoteConfig FirebaseRemoteConfig =>
            services.GetRequiredService<IFirebaseRemoteConfig>();
    }
}
