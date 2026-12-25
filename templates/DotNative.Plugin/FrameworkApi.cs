using DotNative.Plugins;

namespace PluginTemplate;

public static class NativeApi
{
    public static Task<string> ReadAsync(CancellationToken cancellationToken = default) =>
        new NativeService(PluginRuntime.Current.Channels).ReadAsync(cancellationToken);
}
