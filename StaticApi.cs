using DotNative.Plugins;

namespace DotNative.FilePicker;

public static class FilePicker
{
    public static IFilePicker Create() => PluginImplementations.Resolve<IFilePicker>(
        () => new ChannelFilePicker(PluginRuntime.Current.Channels));
    public static Task<PickedFile?> PickAsync(CancellationToken cancellationToken = default) =>
        Create().PickAsync(cancellationToken);
}
