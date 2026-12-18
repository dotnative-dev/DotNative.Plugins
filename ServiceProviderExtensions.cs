using System;
using Microsoft.Extensions.DependencyInjection;

namespace DotNative.VideoPlayer;

public static class VideoPlayerServiceProviderExtensions
{
    extension(IServiceProvider services)
    {
        /// <summary>Resolves the registered plugin using the provider's DI lifetime.</summary>
        public IVideoPlayer VideoPlayer => services.GetRequiredService<IVideoPlayer>();
    }
}
