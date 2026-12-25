using System.Buffers.Binary;
using DotNative;
using DotNative.Cognito;
using DotNative.Plugins;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Drives <see cref="ICognitoHostedUi"/> through a real <see cref="PlatformChannels"/> session and a
/// fake native transport: the typed client must put the original untyped protocol on the wire.
/// </summary>
internal static class HostedUiWireTests
{
    private static readonly ChannelId CognitoId = NamedChannels.GetId("dotnative.cognito", 1);
    private static readonly ChannelId MetaId = NamedChannels.GetId("dotnative.cognito#contract", 1);

    public static void Run()
    {
        SignInWireShape(typed: false);
        SignInWireShape(typed: true);
        CancellationSendsOperationScopedCancel();
        NativeErrorsKeepTheirCode();
        InvalidCallbackIsRejected();
        ContractIdentity();
    }

    private static CognitoHostedUiConfiguration Configuration(bool priv = false) =>
        new("example.auth.us-east-1.amazoncognito.com", "client", "myapp://oauth/", null, priv);

    private static void SignInWireShape(bool typed)
    {
        using var fixture = new Fixture(typed, Configuration(priv: true));
        var task = fixture.Ui.SignInAsync(CognitoProvider.Google);
        Pump(() => fixture.Transport.Has("signIn"), fixture);
        var arguments = fixture.Transport.Arguments("signIn");
        // Exactly the five keys of the untyped protocol, with the same value kinds.
        Check(
            arguments.Keys.OrderBy(k => k, StringComparer.Ordinal)
                .SequenceEqual(["host", "operationId", "private", "scheme", "url"])
        );
        Check(arguments["host"] is "example.auth.us-east-1.amazoncognito.com");
        Check(arguments["scheme"] is "myapp");
        Check(arguments["private"] is true);
        Check(arguments["operationId"] is string { Length: 32 });
        var url = new Uri((string)arguments["url"]!);
        Check(url.Host == "example.auth.us-east-1.amazoncognito.com" && url.AbsolutePath == "/oauth2/authorize");
        Check(fixture.Transport.Packet("signIn") is { Channel: var channel, Kind: 1 } && channel == CognitoId.Value);
        // The handshake runs once; a legacy native answers it with missing_plugin and still works.
        Check(fixture.Transport.Count("describe") == 1);
        fixture.Transport.ReplyTo("signIn", "myapp://oauth/?error=access_denied&error_description=no&state=" + State(url));
        Expect<InvalidOperationException>(task, fixture);
    }

    private static void CancellationSendsOperationScopedCancel()
    {
        using var fixture = new Fixture(typed: true, Configuration());
        using var cancellation = new CancellationTokenSource();
        var task = fixture.Ui.SignInAsync(CognitoProvider.Apple, cancellation.Token);
        Pump(() => fixture.Transport.Has("signIn"), fixture);
        var operation = (string)fixture.Transport.Arguments("signIn")["operationId"]!;
        cancellation.Cancel();
        Expect<OperationCanceledException>(task, fixture);
        Pump(() => fixture.Transport.Has("cancel"), fixture);
        var arguments = fixture.Transport.Arguments("cancel");
        Check(arguments.Count == 1 && (string)arguments["operationId"]! == operation);
        // Kind 2 (the SDK cancellation message) is sent for the pending signIn as before.
        Check(fixture.Transport.Cancellations == 1);
    }

    private static void NativeErrorsKeepTheirCode()
    {
        foreach (var code in new[] { "authentication_cancelled", "authentication_busy", "invalid_authentication_url" })
        {
            using var fixture = new Fixture(typed: true, Configuration());
            var task = fixture.Ui.SignInAsync(CognitoProvider.Google);
            Pump(() => fixture.Transport.Has("signIn"), fixture);
            fixture.Transport.FailLast("signIn", code, "native message");
            try
            {
                Pump(task, fixture);
                throw new Exception("Expected failure");
            }
            catch (PluginException error)
            {
                Check(error.Code == code && error.Message == "native message");
            }
        }
    }

    private static void InvalidCallbackIsRejected()
    {
        using var fixture = new Fixture(typed: true, Configuration());
        var task = fixture.Ui.SignInAsync(CognitoProvider.Google);
        Pump(() => fixture.Transport.Has("signIn"), fixture);
        fixture.Transport.ReplyTo("signIn", "not a url");
        Expect<InvalidDataException>(task, fixture);
        using var other = new Fixture(typed: true, Configuration());
        var second = other.Ui.SignInAsync(CognitoProvider.Google);
        Pump(() => other.Transport.Has("signIn"), other);
        other.Transport.ReplyTo("signIn", "myapp://oauth/?code=abc&state=wrong");
        Expect<InvalidDataException>(second, other);
    }

    private static void ContractIdentity()
    {
        var contract = CognitoHostedUiApiRegistration.Contract;
        Check(contract.Name == "dotnative.cognito" && contract.Version == 1);
    }

    private static string State(Uri url) =>
        url.Query.TrimStart('?')
            .Split('&')
            .Select(part => part.Split('=', 2))
            .ToDictionary(part => part[0], part => Uri.UnescapeDataString(part[1]))["state"];

    private static void Expect<T>(Task task, Fixture fixture)
        where T : Exception
    {
        try
        {
            Pump(task, fixture);
        }
        catch (T)
        {
            return;
        }
        throw new Exception("Expected " + typeof(T).Name);
    }

    private static void Pump(Task task, Fixture fixture)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!task.IsCompleted && DateTime.UtcNow < deadline)
        {
            fixture.Dispatcher.Drain();
            Thread.Sleep(1);
        }
        task.WaitAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
    }

    private static void Pump(Func<bool> condition, Fixture fixture)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            fixture.Dispatcher.Drain();
            Thread.Sleep(1);
        }
        Check(condition());
    }

    private static void Check(bool condition)
    {
        if (!condition)
            throw new Exception("Hosted UI wire contract failed");
    }

    private sealed class Fixture : IDisposable
    {
        private readonly ServiceProvider services;

        public Fixture(bool typed, CognitoHostedUiConfiguration configuration)
        {
            Dispatcher = new TestDispatcher();
            Transport = new NativeTransport(typed);
            Channels = new PlatformChannels(Dispatcher, Transport);
            Transport.Channels = Channels;
            services = new ServiceCollection()
                .AddSingleton<IPlatformChannels>(Channels)
                .AddCognitoHostedUi(configuration)
                .BuildServiceProvider();
            Ui = services.GetRequiredService<ICognitoHostedUi>();
        }

        public TestDispatcher Dispatcher { get; }
        public NativeTransport Transport { get; }
        public PlatformChannels Channels { get; }
        public ICognitoHostedUi Ui { get; }

        public void Dispose()
        {
            services.Dispose();
            Channels.Dispose();
        }
    }

    private sealed class TestDispatcher : IUiDispatcher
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

    private sealed record Packet(uint Channel, uint Kind, string Method, byte[] Request, object? Arguments);

    private sealed class NativeTransport(bool typed) : IPluginTransport
    {
        public PlatformChannels Channels = null!;
        private readonly object gate = new();
        private readonly List<Packet> packets = [];
        public int Cancellations;

        public bool Has(string method) => Count(method) > 0;

        public int Count(string method)
        {
            lock (gate)
                return packets.Count(p => p.Method == method);
        }

        public Packet Packet(string method)
        {
            lock (gate)
                return packets.First(p => p.Method == method);
        }

        public Dictionary<string, object?> Arguments(string method) =>
            (Dictionary<string, object?>)Packet(method).Arguments!;

        public void ReplyTo(string method, object? value) => Send(Packet(method).Request, 0, value);

        public void FailLast(string method, string code, string message) =>
            Send(
                Packet(method).Request,
                1,
                new Dictionary<string, object?> { ["code"] = code, ["message"] = message }
            );

        public void SendPlugin(ReadOnlySpan<byte> message)
        {
            var request = message.ToArray();
            var channel = BinaryPrimitives.ReadUInt32LittleEndian(message[8..]);
            var kind = BinaryPrimitives.ReadUInt32LittleEndian(message[12..]);
            if (kind == 2)
            {
                Interlocked.Increment(ref Cancellations);
                return;
            }
            var call = (Dictionary<string, object?>)PluginCodec.Decode(message[16..])!;
            var method = (string)call["method"]!;
            lock (gate)
                packets.Add(new(channel, kind, method, request, call["arguments"]));
            if (channel == MetaId.Value)
            {
                if (typed)
                    Send(
                        request,
                        0,
                        new Dictionary<string, object?>
                        {
                            ["version"] = 1L,
                            ["hash"] = CognitoHostedUiApiRegistration.Contract.Hash,
                            ["generator"] = 1L,
                        }
                    );
                else
                    Send(
                        request,
                        1,
                        new Dictionary<string, object?>
                        {
                            ["code"] = "missing_plugin",
                            ["message"] = "No native plugin is registered for this channel.",
                        }
                    );
                return;
            }
            if (method == "cancel")
                Send(request, 0, null);
            // signIn stays pending until the test answers it.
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
}
