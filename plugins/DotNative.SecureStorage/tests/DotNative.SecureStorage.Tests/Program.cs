using System.Buffers.Binary;
using DotNative;
using DotNative.Plugins;
using DotNative.SecureStorage;

// Fake-transport tests of the mobile (channel) implementation: wire shapes, error mapping,
// validation and the contract handshake. Run: dotnet run --project tests/DotNative.SecureStorage.Tests
var tests = new (string Name, Action Run)[]
{
    ("wire shapes of every method", Wire),
    ("application id is sent when supplied", ApplicationId),
    ("null write is a delete; empty strings round trip", WriteSemantics),
    ("secure_storage_unavailable maps to SecureStorageUnavailableException", Unavailable),
    ("other native errors stay NativeChannelException", OtherErrors),
    ("managed validation", Validation),
    ("handshake once per session; mismatch surfaces; legacy native tolerated", Handshake),
    ("cancellation before reply", Cancellation),
    ("a remote desktop target goes through the native desktop plugin", RemoteDesktop),
};
foreach (var (name, run) in tests)
{
    run();
    Console.WriteLine("PASS " + name);
}

static void Check(bool value, string what = "assertion")
{
    if (!value)
        throw new Exception("Failed: " + what);
}

static void Wire()
{
    using var f = new Fixture(NativeKind.Typed);
    f.Transport.Values["a"] = "one";
    Check(f.Run(f.Storage.ReadAsync("a")) == "one", "read");
    Check(f.Run(f.Storage.ReadAsync("missing")) is null, "read missing");
    f.Run(f.Storage.WriteAsync("a", "two"));
    f.Run(f.Storage.DeleteAsync("a"));
    var all = f.Run(f.Storage.ReadAllAsync());
    f.Run(f.Storage.DeleteAllAsync());
    Check(all.Count == 0, "readAll empty");
    Check(
        f.Transport.Methods().SequenceEqual(["read", "read", "write", "delete", "readAll", "deleteAll"]),
        "methods"
    );
    // Same channel, kind 1, method + arguments map.
    foreach (var packet in f.Transport.Packets.Where(p => p.Method != "describe"))
        Check(packet.Channel == Fixture.StorageId.Value && packet.Kind == 1, "channel/kind");
    Check(f.Transport.Args("read", 0).Keys.Order().SequenceEqual(["applicationId", "key"]), "read args");
    Check(f.Transport.Args("write", 0).Keys.Order().SequenceEqual(["applicationId", "key", "value"]), "write args");
    Check(f.Transport.Args("delete", 0).Keys.Order().SequenceEqual(["applicationId", "key"]), "delete args");
    Check(f.Transport.Args("readAll", 0).Keys.Order().SequenceEqual(["applicationId"]), "readAll args");
    Check(f.Transport.Args("write", 0)["value"] as string == "two", "write value");
    Check(f.Transport.Args("read", 0)["applicationId"] is null, "no id is a null id");
}

static void ApplicationId()
{
    using var f = new Fixture(NativeKind.Typed, "my.app-1_x");
    f.Run(f.Storage.ReadAsync("k"));
    f.Run(f.Storage.WriteAsync("k", "v"));
    f.Run(f.Storage.ReadAllAsync());
    foreach (var method in new[] { "read", "write", "readAll" })
        Check(f.Transport.Args(method, 0)["applicationId"] as string == "my.app-1_x", method);
    try
    {
        _ = new Fixture(NativeKind.Typed, "bad id");
        throw new Exception("Invalid application id accepted");
    }
    catch (ArgumentException) { }
}

static void WriteSemantics()
{
    using var f = new Fixture(NativeKind.Typed);
    f.Run(f.Storage.WriteAsync("k", ""));
    Check(f.Run(f.Storage.ReadAsync("k")) == "", "empty string preserved");
    Check(f.Run(f.Storage.ContainsKeyAsync("k")), "contains");
    f.Run(f.Storage.WriteAsync("k", null));
    Check(f.Transport.Methods().Last() == "delete", "null write deletes");
    Check(!f.Run(f.Storage.ContainsKeyAsync("k")), "not contains");
}

static void Unavailable()
{
    using var f = new Fixture(NativeKind.Typed);
    f.Transport.FailNext = ("secure_storage_unavailable", "Keychain operation failed (OSStatus -25308).");
    try
    {
        f.Run(f.Storage.ReadAsync("k"));
        throw new Exception("Expected failure");
    }
    catch (SecureStorageUnavailableException error)
    {
        Check(error.Message.Contains("OSStatus"), "message");
        Check(error.InnerException is PluginException { Code: "secure_storage_unavailable" }, "inner");
    }
    f.Transport.FailNext = ("secure_storage_unavailable", "locked");
    try
    {
        f.Run(f.Storage.ReadAllAsync());
        throw new Exception("Expected failure");
    }
    catch (SecureStorageUnavailableException) { }
}

static void OtherErrors()
{
    using var f = new Fixture(NativeKind.Typed);
    f.Transport.FailNext = ("invalid_argument", "Invalid application identifier");
    try
    {
        f.Run(f.Storage.DeleteAllAsync());
        throw new Exception("Expected failure");
    }
    catch (NativeChannelException error)
    {
        Check(error is PluginException { Code: "invalid_argument" }, "code");
    }
}

static void Validation()
{
    using var f = new Fixture(NativeKind.Typed);
    void Rejects<T>(Func<Task> action) where T : Exception
    {
        try
        {
            f.Run(action());
            throw new Exception("Expected " + typeof(T).Name);
        }
        catch (T) { }
    }
    Rejects<ArgumentException>(() => f.Storage.ReadAsync(" "));
    Rejects<ArgumentException>(() => f.Storage.ReadAsync(new string('x', 1025)));
    Rejects<ArgumentException>(() => f.Storage.DeleteAsync("a\0b"));
    Rejects<ArgumentException>(() => f.Storage.WriteAsync("", "v"));
    Rejects<ArgumentOutOfRangeException>(() => f.Storage.WriteAsync("k", new string('x', 4 * 1024 * 1024 + 1)));
    Check(f.Transport.Packets.Count(p => p.Method != "describe") == 0, "nothing was sent");
}

static void Handshake()
{
    using (var f = new Fixture(NativeKind.Typed))
    {
        f.Run(f.Storage.ReadAsync("a"));
        f.Run(f.Storage.ReadAsync("b"));
        Check(f.Transport.Packets.Count(p => p.Method == "describe") == 1, "one handshake");
    }
    using (var f = new Fixture(NativeKind.Legacy))
    {
        f.Run(f.Storage.WriteAsync("a", "b"));
        Check(f.Run(f.Storage.ReadAsync("a")) == "b", "legacy native works");
    }
    using (var f = new Fixture(NativeKind.Typed))
    {
        f.Transport.MetaHash = "0000000000000000";
        try
        {
            f.Run(f.Storage.ReadAsync("a"));
            throw new Exception("Expected mismatch");
        }
        catch (NativeContractMismatchException) { }
    }
}

static void Cancellation()
{
    using var f = new Fixture(NativeKind.Typed);
    f.Transport.Hold = true;
    using var cts = new CancellationTokenSource();
    var pending = f.Storage.ReadAsync("a", cts.Token);
    f.Pump(() => f.Transport.HeldCount > 0);
    cts.Cancel();
    try
    {
        f.Run(pending);
        throw new Exception("Expected cancellation");
    }
    catch (OperationCanceledException) { }
}

static void RemoteDesktop()
{
    using var f = new Fixture(NativeKind.Typed);
    var remote = new PresentationTarget(
        PresentationTarget.Local.Platform == NativePlatform.Windows
            ? NativePlatform.Linux
            : NativePlatform.Windows
    );
    var storage = SecureStorage.Create(f.Channels, remote, "remote.app");
    f.Run(storage.WriteAsync("k", "v"));
    Check(f.Run(storage.ReadAsync("k")) == "v", "read back");
    Check(f.Transport.Args("write", 0)["applicationId"] as string == "remote.app", "application id");
    // Without channels a remote desktop target is still refused, as before.
    try
    {
        SecureStorage.Create(null, remote, "remote.app");
        throw new Exception("Expected PlatformNotSupportedException");
    }
    catch (PlatformNotSupportedException) { }
}

internal enum NativeKind { Typed, Legacy }

internal sealed class Fixture : IDisposable
{
    public static readonly ChannelId StorageId = NamedChannels.GetId("dotnative.secure-storage", 1);
    public static readonly ChannelId MetaId = NamedChannels.GetId("dotnative.secure-storage#contract", 1);
    private readonly PlatformChannels channels;

    public Fixture(NativeKind kind, string? applicationId = null)
    {
        Dispatcher = new Dispatcher();
        Transport = new FakeNative(kind);
        channels = new PlatformChannels(Dispatcher, Transport);
        Transport.Channels = channels;
        Storage = new ChannelSecureStorage(channels, applicationId);
    }

    public IPlatformChannels Channels => channels;
    public Dispatcher Dispatcher { get; }
    public FakeNative Transport { get; }
    public ISecureStorage Storage { get; }

    public void Pump(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("Condition not reached");
            Dispatcher.Drain();
            Thread.Sleep(1);
        }
    }

    public void Run(Task task)
    {
        Pump(() => task.IsCompleted);
        task.GetAwaiter().GetResult();
    }

    public T Run<T>(Task<T> task)
    {
        Run((Task)task);
        return task.GetAwaiter().GetResult();
    }

    public void Dispose() => channels.Dispose();
}

internal sealed record Packet(uint Channel, uint Kind, string Method, Dictionary<string, object?> Arguments);

internal sealed class FakeNative(NativeKind kind) : IPluginTransport
{
    private readonly object gate = new();
    private readonly List<Packet> packets = [];
    private readonly List<byte[]> held = [];
    public PlatformChannels Channels = null!;
    public Dictionary<string, string> Values { get; } = new();
    public (string Code, string Message)? FailNext;
    public string? MetaHash;
    public bool Hold;

    public int HeldCount
    {
        get { lock (gate) return held.Count; }
    }

    public List<Packet> Packets
    {
        get { lock (gate) return packets.ToList(); }
    }

    public List<string> Methods() => Packets.Where(p => p.Method != "describe").Select(p => p.Method).ToList();

    public Dictionary<string, object?> Args(string method, int index) =>
        Packets.Where(p => p.Method == method).ElementAt(index).Arguments;

    public void SendPlugin(ReadOnlySpan<byte> message)
    {
        var request = message.ToArray();
        var channel = BinaryPrimitives.ReadUInt32LittleEndian(message[8..]);
        var kindValue = BinaryPrimitives.ReadUInt32LittleEndian(message[12..]);
        if (kindValue == 2)
            return;
        var call = (Dictionary<string, object?>)PluginCodec.Decode(message[16..])!;
        var method = (string)call["method"]!;
        var arguments = (Dictionary<string, object?>)call["arguments"]!;
        lock (gate)
            packets.Add(new(channel, kindValue, method, arguments));
        if (channel == Fixture.MetaId.Value)
        {
            if (kind == NativeKind.Legacy)
                Send(request, 1, Error("missing_plugin", "No native plugin is registered for this channel."));
            else
                Send(request, 0, new Dictionary<string, object?>
                {
                    ["version"] = 1L,
                    ["hash"] = MetaHash ?? SecureStorageApiRegistration.Contract.Hash,
                    ["generator"] = 1L,
                });
            return;
        }
        if (Hold)
        {
            lock (gate)
                held.Add(request);
            return;
        }
        if (FailNext is { } failure)
        {
            FailNext = null;
            Send(request, 1, Error(failure.Code, failure.Message));
            return;
        }
        switch (method)
        {
            case "read":
                Send(request, 0, Values.TryGetValue((string)arguments["key"]!, out var v) ? v : null);
                break;
            case "write":
                Values[(string)arguments["key"]!] = (string)arguments["value"]!;
                Send(request, 0, null);
                break;
            case "delete":
                Values.Remove((string)arguments["key"]!);
                Send(request, 0, null);
                break;
            case "readAll":
                Send(request, 0, Values.ToDictionary(p => p.Key, p => (object?)p.Value));
                break;
            case "deleteAll":
                Values.Clear();
                Send(request, 0, null);
                break;
            default:
                throw new Exception("Unexpected method " + method);
        }
    }

    private static Dictionary<string, object?> Error(string code, string message) =>
        new() { ["code"] = code, ["message"] = message };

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

internal sealed class Dispatcher : IUiDispatcher
{
    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly System.Collections.Concurrent.ConcurrentQueue<Action> queue = new();

    public bool CheckAccess() => thread == Environment.CurrentManagedThreadId;

    public void Post(Action action) => queue.Enqueue(action);

    public void Drain()
    {
        while (queue.TryDequeue(out var action))
            action();
    }
}
