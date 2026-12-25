using DotNative.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DotNative.Camera;

public interface ICamera
{
    Task<byte[]?> CapturePhotoAsync(CancellationToken cancellationToken = default);
}

public static class CameraServices
{
    public static IServiceCollection AddCamera(this IServiceCollection services)
    {
        services.AddCameraApi();
        services.TryAddSingleton<ICamera, NativeCamera>();
        return services;
    }
}

internal sealed class NativeCamera(ICameraApi api) : ICamera
{
    public async Task<byte[]?> CapturePhotoAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await api.CapturePhotoAsync(cancellationToken).ConfigureAwait(false);
    }
}

[NativeChannel("dotnative.camera", Version = 1)]
internal interface ICameraApi
{
    Task<byte[]?> CapturePhotoAsync(CancellationToken cancellationToken = default);
}
