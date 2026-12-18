using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.Permissions;

public static class PermissionsServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public IPermissions Permissions => services.GetRequiredService<IPermissions>();
    }
}
