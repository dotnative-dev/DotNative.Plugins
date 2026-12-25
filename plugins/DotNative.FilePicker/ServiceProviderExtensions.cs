using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.FilePicker;

public static class FilePickerServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public IFilePicker FilePicker => services.GetRequiredService<IFilePicker>();
    }
}
