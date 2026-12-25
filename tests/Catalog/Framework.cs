using System;
using System.Collections.Generic;
using DotNative;
using DotNative.Camera;
using DotNative.FilePicker;
using DotNative.Hosting;
using DotNative.Paths;
using DotNative.Plugins;
using DotNative.Svg;
using Microsoft.Extensions.DependencyInjection;

var ui = new Dispatcher();
for (int i = 0; i < 2; i++)
{
    using var session = ApplicationSession.Start(() =>
    {
        var builder = DotNativeApplication.CreateBuilder();
        builder.Services.AddCamera().AddFilePicker().AddPaths("dotnative.catalog").AddSvg();
        var app = builder.Build();
        app.Run<Probe>();
        var services = app.Services;
        if (services.GetRequiredService<IPlatformChannels>() != PluginRuntime.Current.Channels)
            throw new Exception("Channel identity mismatch");
        _ = services.GetRequiredService<ICamera>();
        _ = services.GetRequiredService<IFilePicker>();
        _ = services.GetRequiredService<ISvg>().Picture("<svg width='2' height='2'/>"u8, 2, 2);
        var path = services.GetRequiredService<IPaths>().Get(PathKind.Temporary, create: false);
        if (!System.IO.Path.IsPathFullyQualified(path)) throw new Exception("Invalid temporary path");
    }, ui, new Sink(), 640, 480);
    ui.Drain();
}
Console.WriteLine("PASS DotNative managed sessions, service resolution, SVG and temporary paths");

sealed class Dispatcher : IUiDispatcher
{
    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly Queue<Action> pending = new();
    public bool CheckAccess() => thread == Environment.CurrentManagedThreadId;
    public void Post(Action action) => pending.Enqueue(action);
    public void Drain()
    {
        while (pending.TryDequeue(out var action)) action();
    }
}

sealed class Sink : ICommandTransport
{
    public void Flush(ReadOnlySpan<byte> buffer) { }
}

sealed class Probe : Component
{
    public override Element Build() => new Text("Catalog");
}
