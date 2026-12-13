using System.Buffers.Binary;
using DotNative;
using DotNative.Plugins;
using DotNative.Toast;
using Microsoft.Extensions.DependencyInjection;

// Fake-transport tests of the typed Toast port: wire compatibility with the original untyped
// protocol, validation, error pass-through, cancellation and the desktop overlay path.
// Run: dotnet run --project tests/DotNative.Toast.Tests -p:DotNativeSourceRoot=<DotNative checkout>

WireCompatibility(NativeKind.Legacy);
WireCompatibility(NativeKind.Typed);
InvalidMessagesNeverReachNative();
NativeErrorsPassThrough();
CancellationCompletesImmediately();
ContractMismatchSurfaces();
DesktopUsesNativePopup();
DesktopFallsBackToBannerWithoutNative();
DesktopNativeErrorsAreNotSwallowed();
Console.WriteLine("Toast tests passed");

static void WireCompatibility(NativeKind kind)
{
    using var f = new Fixture(kind, NativePlatform.IOS);
    Pump(f.Toast.ShowAsync("Saved"), f.Dispatcher);
    // What the untyped client sent: MethodChannel.InvokeAsync("show", {message}), kind 1 on the
    // original channel, with the same encoded size (key order does not matter).
    var packet = f.Transport.Packets.Single(p => p.Method == "show");
    Check(packet.Channel == Ids.Toast.Value && packet.Kind == 1);
    var expected = PluginCodec.Encode(
        new Dictionary<string, object?>
        {
            ["method"] = "show",
            ["arguments"] = new Dictionary<string, object?> { ["message"] = "Saved" },
        }
    );
    Check(packet.Payload.Length == expected.Length);
    Check(Same(PluginCodec.Decode(packet.Payload), PluginCodec.Decode(expected)));
    // Only the toast channel (and, for the typed handshake, its meta channel) is ever used.
    Check(f.Transport.Packets.All(p => p.Channel == Ids.Toast.Value || p.Channel == Ids.Meta.Value));
    Check(f.Transport.Packets.Count(p => p.Method == "describe") == 1);
}

static void InvalidMessagesNeverReachNative()
{
    using var f = new Fixture(NativeKind.Typed, NativePlatform.Android);
    Throws<ArgumentNullException>(() => f.Toast.ShowAsync(null!));
    Throws<ArgumentException>(() => f.Toast.ShowAsync("   "));
    Throws<ArgumentOutOfRangeException>(() => f.Toast.ShowAsync(new string('x', 2_001)));
    f.Dispatcher.Drain();
    Check(f.Transport.Packets.Count == 0);
    // The limit itself is accepted.
    Pump(f.Toast.ShowAsync(new string('x', 2_000)), f.Dispatcher);
}

static void NativeErrorsPassThrough()
{
    using var f = new Fixture(NativeKind.Typed, NativePlatform.IOS);
    f.Transport.Fail = ("invalid_argument", "A message and an active window are required");
    try
    {
        Pump(f.Toast.ShowAsync("hi"), f.Dispatcher);
        throw new Exception("Expected failure");
    }
    catch (NativeChannelException error)
    {
        Check(error is PluginException);
        Check(error.Code == "invalid_argument");
        Check(error.Message == "A message and an active window are required");
    }
}

static void CancellationCompletesImmediately()
{
    using var f = new Fixture(NativeKind.Legacy, NativePlatform.MacOS);
    f.Transport.Hold = true;
    using var cts = new CancellationTokenSource();
    var pending = f.Toast.ShowAsync("slow", cts.Token);
    PumpUntil(() => f.Transport.Packets.Any(p => p.Method == "show"), f.Dispatcher);
    cts.Cancel();
    try
    {
        Pump(pending, f.Dispatcher);
        throw new Exception("Expected cancellation");
    }
    catch (OperationCanceledException) { }
    // A late native success is ignored.
    f.Transport.CompleteHeld();
    f.Dispatcher.Drain();
    Check(pending.IsCanceled);
}

static void ContractMismatchSurfaces()
{
    using var f = new Fixture(NativeKind.Typed, NativePlatform.IOS);
    f.Transport.MetaHash = "ffffffffffffffff";
    try
    {
        Pump(f.Toast.ShowAsync("hi"), f.Dispatcher);
        throw new Exception("Expected mismatch");
    }
    catch (NativeContractMismatchException error)
    {
        Check(error.ActualHash == "ffffffffffffffff");
    }
    Check(!f.Transport.Packets.Any(p => p.Method == "show"));
}

static void DesktopUsesNativePopup()
{
    foreach (var platform in new[] { NativePlatform.Windows, NativePlatform.Linux })
    {
        // With the native plugin present the desktop toast is the native channel call, same wire
        // as the mobile one, and the managed banner is not shown.
        using var f = new Fixture(NativeKind.Typed, platform);
        Pump(f.Toast.ShowAsync("desktop"), f.Dispatcher);
        Check(f.Overlays.Shown == 0);
        Check(f.Transport.Packets.Count(p => p.Method == "show") == 1);
    }
}

static void DesktopFallsBackToBannerWithoutNative()
{
    foreach (var platform in new[] { NativePlatform.Windows, NativePlatform.Linux })
    {
        using var f = new Fixture(NativeKind.Absent, platform);
        var task = f.Toast.ShowAsync("desktop");
        PumpUntil(() => f.Overlays.Shown == 1, f.Dispatcher);
        f.Overlays.DismissAll();
        Pump(task, f.Dispatcher);
        Check(f.Transport.Packets.Any(p => p.Method == "show"));
    }
    // Mobile never falls back: a missing native is an error there.
    using var mobile = new Fixture(NativeKind.Absent, NativePlatform.IOS);
    try
    {
        Pump(mobile.Toast.ShowAsync("x"), mobile.Dispatcher);
        throw new Exception("Expected failure");
    }
    catch (PluginException error)
    {
        Check(error.Code == "missing_plugin" && mobile.Overlays.Shown == 0);
    }
}

static void DesktopNativeErrorsAreNotSwallowed()
{
    using var f = new Fixture(NativeKind.Typed, NativePlatform.Linux);
    f.Transport.Fail = ("invalid_argument", "A message and an active window are required");
    try
    {
        Pump(f.Toast.ShowAsync("x"), f.Dispatcher);
        throw new Exception("Expected failure");
    }
    catch (PluginException error)
    {
        Check(error.Code == "invalid_argument" && f.Overlays.Shown == 0);
    }
}

static bool Same(object? left, object? right) =>
    (left, right) switch
    {
        (null, null) => true,
        (Dictionary<string, object?> a, Dictionary<string, object?> b) => a.Count == b.Count
            && a.All(pair => b.TryGetValue(pair.Key, out var other) && Same(pair.Value, other)),
        _ => left is not null && left.GetType() == right?.GetType() && left.Equals(right),
    };

static void Throws<T>(Func<Task> call)
    where T : Exception
{
    try
    {
        call();
    }
    catch (T)
    {
        return;
    }
    throw new Exception($"Expected {typeof(T).Name}");
}

static void Pump(Task task, Dispatcher dispatcher)
{
    var deadline = DateTime.UtcNow.AddSeconds(5);
    while (!task.IsCompleted && DateTime.UtcNow < deadline)
    {
        dispatcher.Drain();
        Thread.Sleep(1);
    }
    task.WaitAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
}

static void PumpUntil(Func<bool> condition, Dispatcher dispatcher)
{
    var deadline = DateTime.UtcNow.AddSeconds(5);
    while (!condition() && DateTime.UtcNow < deadline)
    {
        dispatcher.Drain();
        Thread.Sleep(1);
    }
    Check(condition());
}

static void Check(bool condition)
{
    if (!condition)
        throw new Exception("Toast contract check failed");
}

static class Ids
{
    public static readonly ChannelId Toast = NamedChannels.GetId("dotnative.toast", 1);
    public static readonly ChannelId Meta = NamedChannels.GetId("dotnative.toast#contract", 1);
}

enum NativeKind
{
    /// <summary>Hand-written native without a meta channel (the pre-contract release).</summary>
    Legacy,

    /// <summary>Generated native: answers describe with the contract hash.</summary>
    Typed,

    /// <summary>No native plugin registered at all: every request is answered missing_plugin.</summary>
    Absent,
}

sealed class Dispatcher : IUiDispatcher
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _queue = new();

    public bool CheckAccess() => _thread == Environment.CurrentManagedThreadId;

    public void Post(Action action) => _queue.Enqueue(action);

    public void Drain()
    {
        while (_queue.TryDequeue(out var action))
            action();
    }
}

sealed class FakeOverlays : IOverlayPresenter
{
    private readonly List<Action> _dismissers = [];
    public int Shown;

    public Task<T> ShowAsync<T>(
        Func<Action<T>, Element> content,
        CancellationToken cancellationToken = default
    )
    {
        var completion = new TaskCompletionSource<T>();
        Shown++;
        _dismissers.Add(() => completion.TrySetResult(default!));
        return completion.Task;
    }

    public void DismissAll() => _dismissers.ForEach(d => d());
}

sealed class Fixture : IDisposable
{
    private readonly ServiceProvider _services;

    public Fixture(NativeKind kind, NativePlatform platform)
    {
        Dispatcher = new Dispatcher();
        Transport = new ToastTransport(kind);
        Channels = new PlatformChannels(Dispatcher, Transport);
        Transport.Channels = Channels;
        Overlays = new FakeOverlays();
        _services = new ServiceCollection()
            .AddSingleton<IPlatformChannels>(Channels)
            .AddSingleton(new PresentationTarget(platform))
            .AddSingleton<IOverlayPresenter>(Overlays)
            .AddToast()
            .BuildServiceProvider();
        Toast = _services.GetRequiredService<IToast>();
    }

    public Dispatcher Dispatcher { get; }
    public ToastTransport Transport { get; }
    public PlatformChannels Channels { get; }
    public FakeOverlays Overlays { get; }
    public IToast Toast { get; }

    public void Dispose()
    {
        _services.Dispose();
        Channels.Dispose();
    }
}

sealed record Packet(uint Channel, uint Kind, string Method, byte[] Payload);

sealed class ToastTransport(NativeKind kind) : IPluginTransport
{
    public PlatformChannels Channels = null!;
    private readonly object _gate = new();
    private readonly List<Packet> _packets = [];
    private byte[]? _held;
    public bool Hold;
    public string? MetaHash;
    public (string Code, string Message)? Fail;

    public List<Packet> Packets
    {
        get
        {
            lock (_gate)
                return _packets.ToList();
        }
    }

    public void SendPlugin(ReadOnlySpan<byte> message)
    {
        var packet = message.ToArray();
        var call = (Dictionary<string, object?>)PluginCodec.Decode(message[16..])!;
        var method = (string)call["method"]!;
        var channel = BinaryPrimitives.ReadUInt32LittleEndian(message[8..]);
        lock (_gate)
            _packets.Add(
                new(channel, BinaryPrimitives.ReadUInt32LittleEndian(message[12..]), method, message[16..].ToArray())
            );
        if (channel == Ids.Meta.Value)
        {
            if (kind != NativeKind.Typed)
                Send(packet, 1, new Dictionary<string, object?> { ["code"] = "missing_plugin", ["message"] = "No native plugin is registered for this channel." });
            else
                Send(
                    packet,
                    0,
                    new Dictionary<string, object?>
                    {
                        ["version"] = 1L,
                        ["hash"] = MetaHash ?? ToastApiRegistration.Contract.Hash,
                        ["generator"] = 1L,
                    }
                );
            return;
        }
        if (method != "show")
            throw new Exception("Unexpected method " + method);
        if (kind == NativeKind.Absent)
        {
            Send(packet, 1, new Dictionary<string, object?> { ["code"] = "missing_plugin", ["message"] = "No native plugin is registered for this channel." });
            return;
        }
        if (Hold)
        {
            _held = packet;
            return;
        }
        if (Fail is { } failure)
            Send(packet, 1, new Dictionary<string, object?> { ["code"] = failure.Code, ["message"] = failure.Message });
        else
            Send(packet, 0, null);
    }

    public void CompleteHeld()
    {
        if (_held is { } packet)
            Send(packet, 0, null);
    }

    private void Send(byte[] request, uint status, object? value)
    {
        var payload = PluginCodec.Encode(value);
        var reply = new byte[12 + payload.Length];
        request.AsSpan(0, 8).CopyTo(reply);
        BinaryPrimitives.WriteUInt32LittleEndian(reply.AsSpan(8), status);
        payload.CopyTo(reply, 12);
        Channels.AcceptReply(reply);
    }
}
