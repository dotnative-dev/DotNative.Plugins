using DotNative.Camera;
using DotNative.Plugins;
using NativePreferences = DotNative.Preferences.Preferences;
using DotNative.Svg;
using Microsoft.Extensions.DependencyInjection;

internal static class CatalogChecks
{
    public static async Task RunAsync()
    {
        using var services = new ServiceCollection().AddPluginRuntime().AddCamera().AddSvg().BuildServiceProvider();
        var channels = services.GetRequiredService<IPlatformChannels>();
        if (channels != PluginRuntime.Current.Channels)
            throw new Exception("Incorrect host session");
        using var image = services.GetRequiredService<ISvg>().Picture(
            "<svg width='2' height='2'><rect width='2' height='2'/></svg>"u8, 2, 2).OpenRead();
        if (image.ReadByte() != 137) throw new Exception("Expected PNG");
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        try
        {
            await services.GetRequiredService<ICamera>().CapturePhotoAsync(stop.Token);
            throw new Exception("Expected cancellation");
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        var store = NativePreferences.CreateNative(channels, "dotnative.sdk.test." + Guid.NewGuid().ToString("N"));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            await store.SetAsync("test", "typed", timeout.Token);
            if (await store.GetAsync("test", "missing", timeout.Token) != "typed")
                throw new Exception("Native value mismatch");
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await store.RemoveAsync("test", cleanup.Token);
        }
        Console.WriteLine("PASS shared DI, SVG, cancellation and typed native preferences");
    }
}
