using DotNative.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DotNative.VideoPlayer;

public interface IVideoPlayer
{
    Task OpenAsync(Uri source, CancellationToken cancellationToken = default);
    Task CloseAsync(CancellationToken cancellationToken = default);
}

public static class VideoPlayerServices
{
    public static IServiceCollection AddVideoPlayer(this IServiceCollection services)
    {
        services.AddVideoApi();
        services.TryAddSingleton<IVideoPlayer, NativeVideoPlayer>();
        return services;
    }
}

internal sealed class NativeVideoPlayer(IVideoApi api) : IVideoPlayer
{
    public Task OpenAsync(Uri source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Scheme is not ("http" or "https" or "file"))
            throw new ArgumentException(
                "Only HTTP, HTTPS and file URIs are supported.",
                nameof(source)
            );
        return api.OpenAsync(source.AbsoluteUri, cancellationToken);
    }

    public Task CloseAsync(CancellationToken cancellationToken = default) =>
        api.CloseAsync(cancellationToken);
}

[NativeChannel("dotnative.video-player", Version = 1)]
internal interface IVideoApi
{
    Task OpenAsync(string uri, CancellationToken cancellationToken = default);
    Task CloseAsync(CancellationToken cancellationToken = default);
}
