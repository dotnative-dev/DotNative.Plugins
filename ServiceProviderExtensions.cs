using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.Toast;

public static class ToastServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public IToast Toast => services.GetRequiredService<IToast>();
    }
}
