using DotNative.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DotNative.Permissions;

public enum PermissionKind
{
    Camera,
    Microphone,
    Location,
    Notifications,
}

public enum PermissionStatus
{
    Granted,
    Denied,
    Restricted,
    PermanentlyDenied,
    NotDetermined,
}

public interface IPermissions
{
    Task<PermissionStatus> CheckAsync(
        PermissionKind permission,
        CancellationToken cancellationToken = default
    );
    Task<PermissionStatus> RequestAsync(
        PermissionKind permission,
        CancellationToken cancellationToken = default
    );
}

public static class PermissionsServices
{
    public static IServiceCollection AddPermissions(this IServiceCollection services)
    {
        services.AddPermissionApi();
        services.TryAddSingleton<IPermissions, ChannelPermissions>();
        return services;
    }
}

internal sealed class ChannelPermissions(IPermissionApi api) : IPermissions
{
    public Task<PermissionStatus> CheckAsync(
        PermissionKind permission,
        CancellationToken cancellationToken = default
    ) => Read(api.CheckAsync, permission, cancellationToken);

    public Task<PermissionStatus> RequestAsync(
        PermissionKind permission,
        CancellationToken cancellationToken = default
    ) => Read(api.RequestAsync, permission, cancellationToken);

    private async Task<PermissionStatus> Read(
        Func<string, CancellationToken, Task<string>> call,
        PermissionKind permission,
        CancellationToken token
    )
    {
        if (!Enum.IsDefined(permission))
            throw new ArgumentOutOfRangeException(nameof(permission));
        var text = await call(permission.ToString().ToLowerInvariant(), token)
            .ConfigureAwait(false);
        if (!Enum.TryParse<PermissionStatus>(text, true, out var status) || !Enum.IsDefined(status))
            throw new InvalidDataException("Invalid permission response.");
        return status;
    }
}

[NativeChannel("dotnative.permissions", Version = 1)]
internal interface IPermissionApi
{
    Task<string> CheckAsync(string permission, CancellationToken cancellationToken = default);
    Task<string> RequestAsync(string permission, CancellationToken cancellationToken = default);
}
