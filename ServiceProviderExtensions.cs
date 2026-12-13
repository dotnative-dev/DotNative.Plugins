using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.ImagePicker;

public static class ImagePickerServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public IImagePicker ImagePicker => services.GetRequiredService<IImagePicker>();
    }
}
