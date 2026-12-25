using DotNative.Generated;
using DotNative.Plugins;

namespace PluginTemplate;

public interface INativeService
{
    Task<string> ReadAsync(CancellationToken cancellationToken = default);
}

public sealed class NativeService(IPlatformChannels channels) : INativeService
{
    private readonly IPPluginNativeSymbolInfo client = new PPluginNativeSymbolInfoClient(channels);

    public Task<string> ReadAsync(CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<string>(cancellationToken);
        try
        {
            return Task.FromResult(client.Read());
        }
        catch (Exception error)
        {
            return Task.FromException<string>(error);
        }
    }
}
