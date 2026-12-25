using System.Buffers.Binary;
using DotNative;
using DotNative.Plugins;
using DotNative.Share;
using Microsoft.Extensions.DependencyInjection;

// Wire compatibility of the typed Share client with the original untyped protocol, against a
// fake native (generated flavour with the contract handshake, and a legacy one without it).
foreach (var typed in new[] { true, false })
{
    using var fixture = new Fixture(typed);
    var task = fixture.Share.ShareTextAsync("hello", "subject");
    PumpUntil(() => fixture.Transport.Has("shareText"), fixture);
    var packet = fixture.Transport.Packets.First(p => p.Method == "shareText");
    // Same channel, request kind, and exactly the argument map the untyped client sent.
    Check(packet.Channel == NamedChannels.GetId("dotnative.share", 1).Value && packet.Kind == 1);
    var expected = PluginCodec.Encode(
        new Dictionary<string, object?>
        {
            ["method"] = "shareText",
            ["arguments"] = new Dictionary<string, object?>
            {
                ["text"] = "hello",
                ["subject"] = "subject",
            },
        }
    );
    Check(packet.Payload.Length == expected.Length);
    Check(Same(PluginCodec.Decode(packet.Payload), PluginCodec.Decode(expected)));
    Pump(task, fixture);

    // A null subject is still sent as a null member, as before.
    var second = fixture.Share.ShareTextAsync("x");
    PumpUntil(() => fixture.Transport.Packets.Count(p => p.Method == "shareText") == 2, fixture);
    var call = (Dictionary<string, object?>)
        PluginCodec.Decode(
            fixture.Transport.Packets.Last(p => p.Method == "shareText").Payload
        )!;
    var arguments = (Dictionary<string, object?>)call["arguments"]!;
    Check(arguments.Count == 2 && arguments["text"] is "x" && arguments["subject"] is null);
    Pump(second, fixture);

    // Native errors keep their code and surface as PluginException.
    fixture.Transport.FailNext = ("share_unavailable", "No share target is available");
    try
    {
        var failing = fixture.Share.ShareTextAsync("x");
        Pump(failing, fixture);
        throw new Exception("Expected a failure");
    }
    catch (PluginException error)
    {
        Check(error.Code == "share_unavailable");
    }

    // Cancelling sends the cancel message (kind 2) so natives can dismiss their UI.
    fixture.Transport.HoldShare = true;
    using var cancellation = new CancellationTokenSource();
    var held = fixture.Share.ShareTextAsync("x", null, cancellation.Token);
    PumpUntil(() => fixture.Transport.Held is not null, fixture);
    cancellation.Cancel();
    PumpUntil(() => fixture.Transport.Cancels == 1, fixture);
    try
    {
        Pump(held, fixture);
        throw new Exception("Expected cancellation");
    }
    catch (OperationCanceledException) { }
}

// Argument validation stays on the C# side and sends nothing.
using (var fixture = new Fixture(true))
{
    Expect<ArgumentException>(() => fixture.Share.ShareTextAsync(" "));
    Expect<ArgumentOutOfRangeException>(() =>
        fixture.Share.ShareTextAsync(new string('a', 256_001))
    );
    Check(fixture.Transport.Packets.Count == 0);
}
Console.WriteLine("DotNative.Share tests passed");

static void Expect<T>(Func<Task> action)
    where T : Exception
{
    try
    {
        action();
    }
    catch (T)
    {
        return;
    }
    throw new Exception($"Expected {typeof(T).Name}");
}

static void Check(bool condition)
{
    if (!condition)
        throw new Exception("Share wire contract failed");
}

static bool Same(object? left, object? right) =>
    (left, right) switch
    {
        (null, null) => true,
        (Dictionary<string, object?> a, Dictionary<string, object?> b) => a.Count == b.Count
            && a.All(pair => b.TryGetValue(pair.Key, out var other) && Same(pair.Value, other)),
        _ => left is not null && left.GetType() == right?.GetType() && left.Equals(right),
    };

static void Pump(Task task, Fixture fixture)
{
    PumpUntil(() => task.IsCompleted, fixture);
    task.GetAwaiter().GetResult();
}

static void PumpUntil(Func<bool> condition, Fixture fixture)
{
    var deadline = DateTime.UtcNow.AddSeconds(5);
    while (!condition() && DateTime.UtcNow < deadline)
    {
        fixture.Dispatcher.Drain();
        Thread.Sleep(1);
    }
    Check(condition());
}

internal sealed record Packet(uint Channel, uint Kind, string Method, byte[] Payload);

internal sealed class QueueDispatcher : IUiDispatcher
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

internal sealed class Fixture : IDisposable
{
    private readonly ServiceProvider _services;

    public Fixture(bool typed)
    {
        Dispatcher = new QueueDispatcher();
        Transport = new FakeTransport(typed);
        var channels = new PlatformChannels(Dispatcher, Transport);
        Transport.Channels = channels;
        Channels = channels;
        _services = new ServiceCollection()
            .AddSingleton<IPlatformChannels>(channels)
            .AddShare()
            .BuildServiceProvider();
        Share = _services.GetRequiredService<IShare>();
    }

    public QueueDispatcher Dispatcher { get; }
    public FakeTransport Transport { get; }
    public PlatformChannels Channels { get; }
    public IShare Share { get; }

    public void Dispose()
    {
        _services.Dispose();
        Channels.Dispose();
    }
}

internal sealed class FakeTransport(bool typed) : IPluginTransport
{
    private static readonly uint MetaId = NamedChannels.GetId("dotnative.share#contract", 1).Value;
    private readonly object _gate = new();
    private readonly List<Packet> _packets = [];
    public PlatformChannels Channels = null!;
    public (string Code, string Message)? FailNext;
    public bool HoldShare;
    public byte[]? Held;
    public int Cancels;

    public List<Packet> Packets
    {
        get
        {
            lock (_gate)
                return _packets.ToList();
        }
    }

    public bool Has(string method) => Packets.Any(p => p.Method == method);

    public void SendPlugin(ReadOnlySpan<byte> message)
    {
        var packet = message.ToArray();
        var kind = BinaryPrimitives.ReadUInt32LittleEndian(message[12..]);
        if (kind == 2)
        {
            Interlocked.Increment(ref Cancels);
            return;
        }
        var call = (Dictionary<string, object?>)PluginCodec.Decode(message[16..])!;
        var method = (string)call["method"]!;
        var channel = BinaryPrimitives.ReadUInt32LittleEndian(message[8..]);
        lock (_gate)
            _packets.Add(new(channel, kind, method, message[16..].ToArray()));
        if (channel == MetaId)
        {
            if (!typed)
                Send(
                    packet,
                    1,
                    new Dictionary<string, object?>
                    {
                        ["code"] = "missing_plugin",
                        ["message"] = "No native plugin is registered for this channel.",
                    }
                );
            else
                Send(
                    packet,
                    0,
                    new Dictionary<string, object?>
                    {
                        ["version"] = 1L,
                        ["hash"] = ShareApiRegistration.Contract.Hash,
                        ["generator"] = 1L,
                    }
                );
            return;
        }
        if (method != "shareText")
            throw new Exception("Unexpected method");
        if (HoldShare)
        {
            HoldShare = false;
            Held = packet;
        }
        else if (FailNext is { } failure)
        {
            FailNext = null;
            Send(
                packet,
                1,
                new Dictionary<string, object?>
                {
                    ["code"] = failure.Code,
                    ["message"] = failure.Message,
                }
            );
        }
        else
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
