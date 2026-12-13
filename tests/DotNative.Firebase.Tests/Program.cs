using System.Buffers.Binary;
using DotNative;
using DotNative.Firebase;
using DotNative.Plugins;
using Microsoft.Extensions.DependencyInjection;

// Fake-transport tests: they pin the wire format of dotnative.firebase to the original untyped
// protocol (method names, argument maps, reply shapes) and the C# validation around it.
Run(Wire(typed: false), "wire (legacy native without handshake)");
Run(Wire(typed: true), "wire (generated native with handshake)");
Run(ErrorsAndValidation(), "errors and validation");
Run(DesktopIsNoop(), "Windows and Linux never reach native");
Run(MacOsUsesNative(), "macOS reaches native");
Run(ContractMismatch(), "contract mismatch");
Console.WriteLine("All Firebase contract tests passed.");

static void Run(Task test, string name)
{
    test.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
    Console.WriteLine("ok: " + name);
}

static void Check(bool condition, string what)
{
    if (!condition)
        throw new Exception("Failed: " + what);
}

static Fixture Create(bool typed, NativePlatform platform = NativePlatform.IOS)
{
    var fixture = new Fixture(typed, platform);
    return fixture;
}

static async Task Wire(bool typed)
{
    using var f = Create(typed);
    var options = new FirebaseAppOptions("key", "app", "proj", "sender", "bucket", "bundle");
    await f.App.InitializeAsync(options);
    await f.Analytics.LogEventAsync("open", new Dictionary<string, string> { ["a"] = "b" });
    await f.Crashlytics.LogAsync("hello");
    await f.Crashlytics.RecordErrorAsync("boom");
    await f.Crashlytics.SetCustomKeyAsync("k", "v");
    Check(await f.Messaging.GetTokenAsync() == "token-123", "token");
    Check(await f.Messaging.RequestNotificationPermissionAsync() == "authorized", "permission");
    await f.Remote.FetchRemoteConfigAsync();
    Check(await f.Remote.GetRemoteStringAsync("flag") == "on", "remote string");

    var t = f.Transport;
    t.Expect("initialize", new()
    {
        ["apiKey"] = "key", ["applicationId"] = "app", ["projectId"] = "proj",
        ["messagingSenderId"] = "sender", ["storageBucket"] = "bucket", ["bundleId"] = "bundle",
    });
    t.Expect("logEvent", new()
    {
        ["name"] = "open",
        ["parameters"] = new Dictionary<string, object?> { ["a"] = "b" },
    });
    t.Expect("log", new() { ["message"] = "hello" });
    t.Expect("recordError", new() { ["message"] = "boom" });
    t.Expect("setCustomKey", new() { ["key"] = "k", ["value"] = "v" });
    // Methods without parameters send an empty map where the untyped client sent null; no
    // native reads arguments for them (generated glue accepts both).
    t.Expect("getToken", new());
    t.Expect("requestNotificationPermission", new());
    t.Expect("fetchRemoteConfig", new());
    t.Expect("getRemoteString", new() { ["key"] = "flag" });
    // Only the original channel (plus the handshake channel for a generated native).
    Check(
        t.Packets.All(p => p.Channel == Fixture.Main.Value || p.Channel == Fixture.Meta.Value),
        "channels used"
    );
    Check(t.Packets.Count(p => p.Channel == Fixture.Meta.Value) == 1, "one handshake per session");
}

static async Task ErrorsAndValidation()
{
    using var f = Create(typed: true);
    // Native error codes pass through unchanged as PluginException subclasses.
    f.Transport.Failure = ("invalid_argument", "Firebase options are incomplete");
    try
    {
        await f.App.InitializeAsync(new FirebaseAppOptions("k", "a", "p", "s", "b"));
        throw new Exception("expected failure");
    }
    catch (PluginException error)
    {
        Check(error is NativeChannelException && error.Code == "invalid_argument", "error code");
    }
    // The permission request is cancellable like any other call.
    using var cancellation = new CancellationTokenSource();
    f.Transport.Hold = "requestNotificationPermission";
    var pending = f.Messaging.RequestNotificationPermissionAsync(cancellation.Token);
    for (var i = 0; i < 500 && !f.Transport.Packets.Any(p => p.Method == "requestNotificationPermission"); i++)
        await Task.Delay(1);
    cancellation.Cancel();
    try
    {
        await pending;
        throw new Exception("expected cancellation");
    }
    catch (OperationCanceledException) { }
    Check(f.Transport.Packets.Any(p => p.Kind == 2), "cancel sent to native");
    f.Transport.Hold = null;
    // A token outside 1..4096 characters and an oversized permission status are rejected.
    f.Transport.Token = "";
    try { await f.Messaging.GetTokenAsync(); throw new Exception("expected invalid token"); }
    catch (InvalidDataException) { }
    f.Transport.Token = new string('x', 4097);
    try { await f.Messaging.GetTokenAsync(); throw new Exception("expected invalid token"); }
    catch (InvalidDataException) { }
    f.Transport.Permission = new string('x', 33);
    try { await f.Messaging.RequestNotificationPermissionAsync(); throw new Exception("expected invalid status"); }
    catch (InvalidDataException) { }
    // Argument validation happens in C# before anything is sent.
    var before = f.Transport.Packets.Count;
    await Assert<ArgumentException>(() => f.Remote.GetRemoteStringAsync(" "));
    await Assert<ArgumentOutOfRangeException>(() => f.Analytics.LogEventAsync(new string('n', 41), new Dictionary<string, string>()));
    await Assert<ArgumentException>(() => f.Crashlytics.LogAsync(""));
    await Assert<ArgumentOutOfRangeException>(() => f.Crashlytics.RecordErrorAsync(new string('m', 2001)));
    await Assert<ArgumentException>(() => f.App.InitializeAsync(new FirebaseAppOptions("", "a", "p", "s", "b")));
    Check(f.Transport.Packets.Count == before, "validation sends nothing");
}

static async Task Assert<T>(Func<Task> action) where T : Exception
{
    try { await action(); }
    catch (T) { return; }
    throw new Exception("expected " + typeof(T).Name);
}

static async Task DesktopIsNoop()
{
    foreach (var platform in new[] { NativePlatform.Windows, NativePlatform.Linux, NativePlatform.Unknown })
    {
        using var f = Create(typed: true, platform);
        await f.App.InitializeAsync(new FirebaseAppOptions("k", "a", "p", "s", "b"));
        await f.Analytics.LogEventAsync("x", new Dictionary<string, string>());
        Check(await f.Messaging.GetTokenAsync() == "", "no token");
        Check(await f.Messaging.RequestNotificationPermissionAsync() == "notSupported", "not supported");
        Check(await f.Remote.GetRemoteStringAsync("k") == "", "empty remote string");
        Check(f.Transport.Packets.Count == 0, "nothing sent");
    }
}

static async Task MacOsUsesNative()
{
    using var f = Create(typed: true, NativePlatform.MacOS);
    await f.App.InitializeAsync(new FirebaseAppOptions("k", "a", "p", "s", "b", "com.example"));
    Check(await f.Messaging.GetTokenAsync() == "token-123", "macOS token");
    Check(await f.Remote.GetRemoteStringAsync("flag") == "on", "macOS remote config");
    f.Transport.Expect("initialize", new()
    {
        ["apiKey"] = "k", ["applicationId"] = "a", ["projectId"] = "p",
        ["messagingSenderId"] = "s", ["storageBucket"] = "b", ["bundleId"] = "com.example",
    });
}

static async Task ContractMismatch()
{
    using var f = Create(typed: true);
    f.Transport.MetaHash = "ffffffffffffffff";
    try
    {
        await f.Messaging.GetTokenAsync();
        throw new Exception("expected mismatch");
    }
    catch (NativeContractMismatchException error)
    {
        Check(error.ActualHash == "ffffffffffffffff", "hash reported");
    }
    Check(!f.Transport.Packets.Any(p => p.Channel == Fixture.Main.Value), "nothing sent after mismatch");
}

internal sealed record Packet(uint Channel, uint Kind, string Method, byte[] Payload);

internal sealed class Fixture : IDisposable
{
    public static readonly ChannelId Main = NamedChannels.GetId("dotnative.firebase", 1);
    public static readonly ChannelId Meta = NamedChannels.GetId("dotnative.firebase#contract", 1);
    private readonly ServiceProvider services;
    private readonly PlatformChannels channels;

    public Fixture(bool typed, NativePlatform platform)
    {
        Transport = new FakeTransport(typed);
        channels = new PlatformChannels(new ImmediateDispatcher(), Transport);
        Transport.Owner = channels;
        services = new ServiceCollection()
            .AddSingleton<IPlatformChannels>(channels)
            .AddSingleton(new PresentationTarget(platform))
            .AddFirebase()
            .BuildServiceProvider();
    }

    public FakeTransport Transport { get; }
    public IFirebaseApp App => services.GetRequiredService<IFirebaseApp>();
    public IFirebaseAnalytics Analytics => services.GetRequiredService<IFirebaseAnalytics>();
    public IFirebaseCrashlytics Crashlytics => services.GetRequiredService<IFirebaseCrashlytics>();
    public IFirebaseMessaging Messaging => services.GetRequiredService<IFirebaseMessaging>();
    public IFirebaseRemoteConfig Remote => services.GetRequiredService<IFirebaseRemoteConfig>();

    public void Dispose()
    {
        services.Dispose();
        channels.Dispose();
    }
}

internal sealed class ImmediateDispatcher : IUiDispatcher
{
    public bool CheckAccess() => true;

    public void Post(Action action) => action();
}

internal sealed class FakeTransport(bool typed) : IPluginTransport
{
    public PlatformChannels Owner = null!;
    public readonly List<Packet> Packets = [];
    public (string Code, string Message)? Failure;
    public string? Hold;
    public string? MetaHash;
    public string Token = "token-123";
    public string Permission = "authorized";

    public void SendPlugin(ReadOnlySpan<byte> message)
    {
        var request = message.ToArray();
        var channel = BinaryPrimitives.ReadUInt32LittleEndian(message[8..]);
        var kind = BinaryPrimitives.ReadUInt32LittleEndian(message[12..]);
        var body = message[16..].ToArray();
        var call = body.Length > 0 ? PluginCodec.Decode(body) as Dictionary<string, object?> : null;
        var method = (string?)call?["method"] ?? "";
        Packets.Add(new(channel, kind, method, body));
        if (kind == 2)
            return;
        if (channel == Fixture.Meta.Value)
        {
            if (!typed)
                Send(request, 1, new Dictionary<string, object?>
                {
                    ["code"] = "missing_plugin",
                    ["message"] = "No native plugin is registered for this channel.",
                });
            else
                Send(request, 0, new Dictionary<string, object?>
                {
                    ["version"] = 1L,
                    ["hash"] = MetaHash ?? FirebaseBridgeRegistration.Contract.Hash,
                    ["generator"] = 1L,
                });
            return;
        }
        if (method == Hold)
            return;
        if (Failure is { } failure)
        {
            Failure = null;
            Send(request, 1, new Dictionary<string, object?>
            {
                ["code"] = failure.Code,
                ["message"] = failure.Message,
            });
            return;
        }
        object? value = method switch
        {
            "getToken" => Token,
            "requestNotificationPermission" => Permission,
            "getRemoteString" => "on",
            _ => null,
        };
        Send(request, 0, value);
    }

    public void Expect(string method, Dictionary<string, object?>? arguments)
    {
        var packet = Packets.First(p => p.Method == method);
        Check(packet.Channel == Fixture.Main.Value && packet.Kind == 1, method + " channel/kind");
        // What the untyped client sent: MethodChannel.InvokeAsync(method, arguments).
        var expected = PluginCodec.Encode(
            new Dictionary<string, object?> { ["method"] = method, ["arguments"] = arguments });
        Check(packet.Payload.Length == expected.Length, method + " size");
        Check(Same(PluginCodec.Decode(packet.Payload), PluginCodec.Decode(expected)), method + " shape");
    }

    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("Wire mismatch: " + what);
    }

    private static bool Same(object? left, object? right) =>
        (left, right) switch
        {
            (null, null) => true,
            (Dictionary<string, object?> a, Dictionary<string, object?> b) => a.Count == b.Count
                && a.All(pair => b.TryGetValue(pair.Key, out var other) && Same(pair.Value, other)),
            _ => left is not null && left.GetType() == right?.GetType() && left.Equals(right),
        };

    private void Send(byte[] request, uint status, object? value)
    {
        var payload = PluginCodec.Encode(value);
        var reply = new byte[12 + payload.Length];
        request.AsSpan(0, 8).CopyTo(reply);
        BinaryPrimitives.WriteUInt32LittleEndian(reply.AsSpan(8), status);
        payload.CopyTo(reply, 12);
        Owner.AcceptReply(reply);
    }
}
