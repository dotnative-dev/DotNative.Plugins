#if SHARED_PLUGIN_SDK
using DotNative.Plugins;

namespace DotNative.Permissions;

public static class Permissions
{
    public static IPermissions Create() => PluginImplementations.Resolve<IPermissions>(
        () => new ChannelPermissions(new PermissionApiClient(PluginRuntime.Current.Channels)));

    public static Task<PermissionStatus> CheckAsync(PermissionKind permission, CancellationToken cancellationToken = default) =>
        Create().CheckAsync(permission, cancellationToken);

    public static Task<PermissionStatus> RequestAsync(PermissionKind permission, CancellationToken cancellationToken = default) =>
        Create().RequestAsync(permission, cancellationToken);
}
#endif
