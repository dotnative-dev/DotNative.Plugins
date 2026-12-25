#if SHARED_PLUGIN_SDK
using DotNative.Plugins;

namespace DotNative.FilePicker;

public static class FilePicker
{
    public static IFilePicker Create() => PluginImplementations.Resolve<IFilePicker>(() =>
    {
        var channels = PluginRuntime.Current.Channels;
        return new ChannelFilePicker(new FilePickerApiClient(channels), channels);
    });

    public static Task<PickedFile?> PickAsync(CancellationToken cancellationToken = default) =>
        Create().PickAsync(cancellationToken);
}
#endif
