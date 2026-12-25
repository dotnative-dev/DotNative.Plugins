using DotNative.Plugins;

namespace PluginTemplate;

public interface INativeService
{
    Task<string> ReadAsync(CancellationToken cancellationToken = default);
}

public sealed class NativeService(IPlatformChannels channels) : INativeService
{
    public async Task<string> ReadAsync(CancellationToken cancellationToken = default) =>
        (string)
            (
                await channels
                    .Get("dotnative.plugins.pluginchannel")
                    .InvokeAsync("read", cancellationToken: cancellationToken)
            )!;
}
