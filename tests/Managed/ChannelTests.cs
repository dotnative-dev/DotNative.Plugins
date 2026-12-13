using System.Buffers.Binary;
using DotNative;
using DotNative.Plugins;
using DotNative.Preferences;

/// <summary>
/// ChannelPreferences against a fake native that speaks the typed protocol of
/// PreferencesContract.cs with an in-memory store (no device needed).
/// </summary>
internal static class ChannelTests
{
    public static void Run()
    {
        using var fixture = new Fixture();
        var preferences = Preferences.CreateNative(fixture.Channels, "Tests.App");

        // Missing keys give the fallback; every supported type round trips.
        Equal("fallback", Await(fixture, preferences.GetAsync("missing", "fallback")));
        Await(fixture, preferences.SetAsync("s", "zdravo"));
        Await(fixture, preferences.SetAsync("b", true));
        Await(fixture, preferences.SetAsync("i", 42));
        Await(fixture, preferences.SetAsync("l", long.MinValue));
        Await(fixture, preferences.SetAsync("d", 0.5));
        Await(fixture, preferences.SetAsync("a", new[] { "x", "y" }));
        Equal("zdravo", Await(fixture, preferences.GetAsync("s", "")));
        Equal(true, Await(fixture, preferences.GetAsync("b", false)));
        Equal(42, Await(fixture, preferences.GetAsync("i", 0)));
        Equal(42L, Await(fixture, preferences.GetAsync("i", 0L)));
        Equal(long.MinValue, Await(fixture, preferences.GetAsync("l", 0L)));
        Equal(0.5, Await(fixture, preferences.GetAsync("d", 0.0)));
        Check(
            Await(fixture, preferences.GetAsync("a", Array.Empty<string>()))
                .SequenceEqual(["x", "y"])
        );
        Check(Await(fixture, preferences.ContainsKeyAsync("s")));
        Check(!Await(fixture, preferences.ContainsKeyAsync("nope")));
        Await(fixture, preferences.RemoveAsync("s"));
        Check(!Await(fixture, preferences.ContainsKeyAsync("s")));

        // Wire: method names, argument names and shapes of the typed protocol.
        var get = fixture.Native.Packet("getInteger");
        Check(get.Arguments.Keys.OrderBy(k => k).SequenceEqual(["applicationId", "key"]));
        Equal("Tests.App", (string)get.Arguments["applicationId"]!);
        var set = fixture.Native.Packet("setStringList");
        Check(set.Arguments["value"] is IReadOnlyList<object?> { Count: 2 });
        Check(
            fixture
                .Native.Packet("contains")
                .Arguments.Keys.OrderBy(k => k)
                .SequenceEqual(["applicationId", "key"])
        );
        Equal(0, fixture.Native.Count("get"));

        // Sync reads: the native reply is there when the call returns (no dispatcher turn).
        var sync = preferences.GetAsync("b", false);
        Check(sync.IsCompleted);

        // Wrong stored type and integer overflow keep their managed exception types.
        ExpectFault<InvalidDataException>(fixture, preferences.GetAsync("b", "text"));
        ExpectFault<InvalidDataException>(fixture, preferences.GetAsync("a", 0));
        Await(fixture, preferences.SetAsync("big", long.MaxValue));
        ExpectFault<OverflowException>(fixture, preferences.GetAsync("big", 0));

        // Validation before anything is sent.
        var sent = fixture.Native.Total;
        ExpectFault<ArgumentException>(fixture, preferences.GetAsync("", "x"));
        ExpectFault<ArgumentException>(fixture, preferences.GetAsync("k", new object()));
        ExpectFault<ArgumentException>(fixture, preferences.SetAsync("", "x"));
        ExpectFault<ArgumentException>(fixture, preferences.SetAsync("k", new object()));
        ExpectFault<ArgumentOutOfRangeException>(fixture, preferences.SetAsync("k", double.NaN));
        ExpectFault<ArgumentException>(fixture, preferences.SetAsync("k", new string[] { null! }));
        ExpectFault<ArgumentException>(fixture, preferences.ContainsKeyAsync("a\0b"));
        Equal(sent, fixture.Native.Total);

        // Cancellation before the call sends nothing; a cancelled write is not committed.
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        ExpectFault<OperationCanceledException>(
            fixture,
            preferences.GetAsync("b", false, cancelled.Token)
        );
        ExpectFault<OperationCanceledException>(
            fixture,
            preferences.SetAsync("c", "no", cancelled.Token)
        );
        ExpectFault<OperationCanceledException>(
            fixture,
            preferences.RemoveAsync("b", cancelled.Token)
        );
        ExpectFault<OperationCanceledException>(fixture, preferences.ClearAsync(cancelled.Token));
        Equal(sent, fixture.Native.Total);
        Check(!Await(fixture, preferences.ContainsKeyAsync("c")));

        // Native error codes stay NativeChannelException (a PluginException).
        fixture.Native.FailNext = ("invalid_value", "Invalid preference value");
        var failure = ExpectFault<NativeChannelException>(fixture, preferences.GetAsync("s", ""));
        Equal("invalid_value", failure.Code);
        fixture.Native.FailNext = ("preferences_failed", "Could not persist preferences");
        Equal(
            "preferences_failed",
            ExpectFault<PluginException>(fixture, preferences.SetAsync("s", "x")).Code
        );

        // Namespaces: an explicit id is validated and sent; null sends none (native default).
        ExpectThrows<ArgumentException>(() =>
            Preferences.CreateNative(fixture.Channels, "bad/app")
        );
        var own = Preferences.CreateNative(fixture.Channels);
        Await(fixture, own.SetAsync("k", 1));
        Check(
            !fixture.Native.Packet("setInteger", last: true).Arguments.ContainsKey("applicationId")
                || fixture.Native.Packet("setInteger", last: true).Arguments["applicationId"]
                    is null
        );
        Check(!Await(fixture, preferences.ContainsKeyAsync("k")));

        // Clear is scoped to the namespace.
        Await(fixture, preferences.ClearAsync());
        Check(!Await(fixture, preferences.ContainsKeyAsync("i")));
        Check(Await(fixture, own.ContainsKeyAsync("k")));

        // The handshake ran once against a native that reports the generated hash.
        Equal(1, fixture.Native.Count("describe"));
        Console.WriteLine(
            "PASS channel roundtrip, wire shapes, sync reads, errors, cancellation, namespaces"
        );
    }

    private static void Check(
        bool condition,
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0
    )
    {
        if (!condition)
            throw new Exception("Check failed at ChannelTests.cs line " + line);
    }

    private static void Equal<T>(
        T expected,
        T actual,
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0
    )
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"Expected {expected}, got {actual} (ChannelTests.cs line {line})");
    }

    private static void ExpectThrows<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }
        throw new Exception("Expected " + typeof(TException).Name);
    }

    private static TException ExpectFault<TException>(Fixture fixture, Task task)
        where TException : Exception
    {
        fixture.Pump(task);
        if (!task.IsFaulted && !task.IsCanceled)
            throw new Exception("Expected " + typeof(TException).Name);
        var error = task.IsCanceled
            ? new OperationCanceledException()
            : task.Exception!.InnerException!;
        return error as TException
            ?? throw new Exception($"Expected {typeof(TException).Name}, got {error}");
    }

    private static T Await<T>(Fixture fixture, Task<T> task)
    {
        fixture.Pump(task);
        return task.GetAwaiter().GetResult();
    }

    private static void Await(Fixture fixture, Task task)
    {
        fixture.Pump(task);
        task.GetAwaiter().GetResult();
    }

    private sealed class Dispatcher : IUiDispatcher
    {
        private readonly Queue<Action> queue = new();
        private readonly int thread = Environment.CurrentManagedThreadId;

        public bool CheckAccess() => Environment.CurrentManagedThreadId == thread;

        public void Post(Action action)
        {
            lock (queue)
                queue.Enqueue(action);
        }

        public void Drain()
        {
            while (true)
            {
                Action? next;
                lock (queue)
                    next = queue.Count > 0 ? queue.Dequeue() : null;
                if (next is null)
                    return;
                next();
            }
        }
    }

    private sealed class Fixture : IDisposable
    {
        private readonly Dispatcher dispatcher = new();

        public Fixture()
        {
            Native = new FakeNative();
            Channels = new PlatformChannels(dispatcher, Native);
            Native.Channels = Channels;
        }

        public FakeNative Native { get; }
        public PlatformChannels Channels { get; }

        public void Pump(Task task)
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (!task.IsCompleted && DateTime.UtcNow < deadline)
            {
                dispatcher.Drain();
                Native.TryPumpReplies(Channels);
                Thread.Sleep(1);
            }
            if (!task.IsCompleted)
                throw new TimeoutException();
        }

        public void Dispose() => Channels.Dispose();
    }

    internal sealed record Call(string Method, Dictionary<string, object?> Arguments);

    private sealed class FakeNative : IPluginTransport
    {
        private static readonly ChannelId MetaId = NamedChannels.GetId(
            "dotnative.preferences#contract",
            1
        );
        private readonly Dictionary<(string App, string Key), object> store = new();
        private readonly List<Call> calls = [];
        private readonly Queue<byte[]> replies = new();
        public PlatformChannels Channels = null!;
        public (string Code, string Message)? FailNext;
        public int Total => calls.Count(c => c.Method != "describe");

        public int Count(string method) => calls.Count(c => c.Method == method);

        public Call Packet(string method, bool last = false) =>
            last ? calls.Last(c => c.Method == method) : calls.First(c => c.Method == method);

        public bool TryPumpReplies(PlatformChannels channels)
        {
            while (replies.Count > 0)
                channels.AcceptReply(replies.Dequeue());
            return true;
        }

        public void SendPlugin(ReadOnlySpan<byte> message)
        {
            var request = message.ToArray();
            var body = (Dictionary<string, object?>)PluginCodec.Decode(message[16..])!;
            var method = (string)body["method"]!;
            var arguments = body["arguments"] as Dictionary<string, object?> ?? new();
            calls.Add(new(method, arguments));
            if (BinaryPrimitives.ReadUInt32LittleEndian(message[8..]) == MetaId.Value)
            {
                Reply(
                    request,
                    0,
                    new Dictionary<string, object?>
                    {
                        ["version"] = 1L,
                        ["hash"] = PreferencesApiRegistration.Contract.Hash,
                        ["generator"] = 1L,
                    }
                );
                return;
            }
            if (FailNext is { } failure)
            {
                FailNext = null;
                Reply(
                    request,
                    1,
                    new Dictionary<string, object?>
                    {
                        ["code"] = failure.Code,
                        ["message"] = failure.Message,
                    }
                );
                return;
            }
            var app = arguments.GetValueOrDefault("applicationId") as string ?? "<default>";
            var key = arguments.GetValueOrDefault("key") as string;
            (string, string) id = (app, key ?? "");
            try
            {
                switch (method)
                {
                    case "getString":
                        Read<string>(request, id);
                        break;
                    case "getBool":
                        Read<bool>(request, id);
                        break;
                    case "getInteger":
                        Read<long>(request, id);
                        break;
                    case "getDouble":
                        Read<double>(request, id);
                        break;
                    case "getStringList":
                        Read<IReadOnlyList<object?>>(request, id);
                        break;
                    case "contains":
                        Reply(request, 0, store.ContainsKey(id));
                        break;
                    case "remove":
                        store.Remove(id);
                        Reply(request, 0, null);
                        break;
                    case "clear":
                        foreach (var k in store.Keys.Where(k => k.App == app).ToList())
                            store.Remove(k);
                        Reply(request, 0, null);
                        break;
                    case var m when m.StartsWith("set"):
                        store[id] = arguments["value"]!;
                        Reply(request, 0, null);
                        break;
                    default:
                        throw new Exception("Unexpected method " + method);
                }
            }
            catch (InvalidCastException)
            {
                Reply(
                    request,
                    1,
                    new Dictionary<string, object?>
                    {
                        ["code"] = "type_mismatch",
                        ["message"] = "Preference type mismatch",
                    }
                );
            }
        }

        private void Read<T>(byte[] request, (string, string) id)
        {
            if (!store.TryGetValue(id, out var value))
                Reply(request, 0, null);
            else if (value is T)
                Reply(request, 0, value);
            else
                throw new InvalidCastException();
        }

        private void Reply(byte[] request, uint status, object? value)
        {
            var payload = PluginCodec.Encode(value);
            var reply = new byte[12 + payload.Length];
            request.AsSpan(0, 8).CopyTo(reply);
            BinaryPrimitives.WriteUInt32LittleEndian(reply.AsSpan(8), status);
            payload.CopyTo(reply, 12);
            replies.Enqueue(reply);
        }
    }
}
