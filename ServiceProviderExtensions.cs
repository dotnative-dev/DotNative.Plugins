using Microsoft.Extensions.DependencyInjection;

namespace DotNative.Svg;

public static class SvgServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public ISvg Svg => services.GetRequiredService<ISvg>();
    }
}
