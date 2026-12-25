using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.Launcher;

public static class LauncherServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public ILauncher Launcher => services.GetRequiredService<ILauncher>();
    }
}
