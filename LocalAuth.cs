using DotNative.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DotNative.LocalAuth;

public interface ILocalAuth
{
    Task<bool> CanAuthenticateAsync(
        bool allowDeviceCredential = true,
        CancellationToken cancellationToken = default
    );
    Task<bool> AuthenticateAsync(
        string reason,
        bool allowDeviceCredential = true,
        CancellationToken cancellationToken = default
    );
}

public static class LocalAuthServices
{
    public static IServiceCollection AddLocalAuth(this IServiceCollection services)
    {
        services.AddAuthenticationApi();
        services.TryAddSingleton<ILocalAuth, ChannelLocalAuth>();
        return services;
    }
}

internal sealed class ChannelLocalAuth(IAuthenticationApi api) : ILocalAuth
{
    public Task<bool> CanAuthenticateAsync(
        bool allowDeviceCredential = true,
        CancellationToken cancellationToken = default
    ) => api.CanAuthenticateAsync(allowDeviceCredential, cancellationToken);

    public async Task<bool> AuthenticateAsync(
        string reason,
        bool allowDeviceCredential = true,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (reason.Length > 512)
            throw new ArgumentOutOfRangeException(nameof(reason));
        return await api.AuthenticateAsync(reason, allowDeviceCredential, cancellationToken)
            .ConfigureAwait(false);
    }
}

[NativeChannel("dotnative.local-auth", Version = 1)]
internal interface IAuthenticationApi
{
    Task<bool> CanAuthenticateAsync(
        bool allowDeviceCredential,
        CancellationToken cancellationToken = default
    );
    Task<bool> AuthenticateAsync(
        string reason,
        bool allowDeviceCredential,
        CancellationToken cancellationToken = default
    );
}
