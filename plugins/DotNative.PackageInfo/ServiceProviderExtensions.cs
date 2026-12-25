using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.PackageInfo;

public static class PackageInfoServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public IPackageInfo PackageInfo => services.GetRequiredService<IPackageInfo>();
    }
}
