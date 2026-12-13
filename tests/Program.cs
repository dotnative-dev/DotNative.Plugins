using System.Buffers.Binary;
using DotNative;
using DotNative.GoogleMobileAds;
using DotNative.Plugins;

// Run the scenario against a generated native (answers the contract handshake) and against a
// hand-written native from before the port (no meta channel: describe answers missing_plugin).
await Run(legacyNative: false);
await Run(legacyNative: true);
await LegacyChannel();
await ContractMismatch();
Console.WriteLine(
    "PASS Ads: configure, consent/privacy contract, ad-unit validation, native view, idempotent disposal, malformed-result cleanup, cancellation, app-open single use, disposal retry, unsupported platform, wire shapes of both channels, handshake against typed and untyped natives, contract mismatch. No live requests."
);

static async Task Run(bool legacyNative)
{
    var transport = new Transport { LegacyNative = legacyNative };
    using var channels = new PlatformChannels(new Dispatcher(), transport);
    transport.Channels = channels;
    var ads = new PlacementMobileAds(channels, new(NativePlatform.Android));
    await ads.ConfigureAsync(new(["TEST-DEVICE"]));
    Check(transport.Calls.Single().Method == "configure", "configuration absent");
    // Wire shape of the original untyped protocol: {testDevices: [...], underAge: bool}.
    var configure = transport.Calls.Single().Args!;
    Check(
        configure.Count == 2
            && configure["testDevices"] is IReadOnlyList<object?> { Count: 1 } devices
            && (string?)devices[0] == "TEST-DEVICE"
            && configure["underAge"] is false,
        "configure wire shape"
    );
    Check(transport.Calls.Single().Channel == "dotnative.ads.placements", "placements channel");
    var status = await ads.GatherAsync();
    Check(!status.CanRequestAds && status.PrivacyOptionsRequired, "consent contract");
    transport.CanRequest = true;
    Check((await ads.GetStatusAsync()).CanRequestAds, "consent state ignored");
    await ads.ShowPrivacyOptionsAsync();
    await ads.InitializeAsync();
    Check(transport.Calls.Last().Method == "initialize", "initialization absent");
    const string unit = "ca-app-pub-3940256099942544/6300978111";
    await Throws<ArgumentException>(() => ads.LoadBannerAsync("bad"));
    await Throws<ArgumentException>(() => ads.ConfigureAsync(new([""])));
    var banner = await ads.LoadBannerAsync(unit);
    var load = transport.Calls.Last(c => c.Method == "loadBanner").Args!;
    Check(
        load.Count == 2 && load["id"] is string { Length: 32 } && (string?)load["adUnitId"] == unit,
        "loadBanner wire shape"
    );
    Check(banner.View is PlatformView, "not a real platform view");
    await banner.DisposeAsync();
    await banner.DisposeAsync();
    Check(transport.Calls.Count(c => c.Method == "dispose") == 1, "duplicate disposal");
    await Throws<ObjectDisposedException>(() =>
    {
        _ = banner.View;
        return Task.CompletedTask;
    });
    transport.Slot = long.MaxValue;
    await Throws<InvalidDataException>(() => ads.LoadBannerAsync(unit));
    Check(transport.Calls.Count(c => c.Method == "dispose") == 2, "invalid slot leaked");
    transport.Slot = 0;
    transport.SlotReply = "not a slot";
    await Throws<InvalidDataException>(() => ads.LoadBannerAsync(unit));
    Check(transport.Calls.Count(c => c.Method == "dispose") == 3, "non-integer slot leaked");
    transport.SlotReply = null;
    transport.Hold = "loadBanner";
    using var cts = new CancellationTokenSource();
    var pending = ads.LoadBannerAsync(unit, cts.Token);
    cts.Cancel();
    await Throws<OperationCanceledException>(() => pending);
    Check(transport.Cancels == 1, "load cancellation not sent to native");
    transport.Hold = null;
    var appOpen = await ads.LoadAppOpenAdAsync("ca-app-pub-3940256099942544/9257395921");
    Check(appOpen.LoadedAt != default, "load time absent");
    await appOpen.ShowAsync();
    await appOpen.DisposeAsync();
    Check(transport.Calls.Count(c => c.Method == "showAppOpen") == 1, "fullscreen show mismatch");
    await Throws<ObjectDisposedException>(() => appOpen.ShowAsync());
    transport.FailDispose = true;
    var retry = await ads.LoadBannerAsync(unit);
    await Throws<PluginException>(() => retry.DisposeAsync().AsTask());
    transport.FailDispose = false;
    await retry.DisposeAsync();
    await Throws<PlatformNotSupportedException>(() =>
        new PlacementMobileAds(channels, new(NativePlatform.Linux)).GatherAsync()
    );
    Check(
        transport.Describes.SequenceEqual(["dotnative.ads.placements"]),
        "handshake runs once per session and contract"
    );
}

// The legacy window-overlay service and its dotnative.ads channel.
static async Task LegacyChannel()
{
    var transport = new Transport();
    using var channels = new PlatformChannels(new Dispatcher(), transport);
    transport.Channels = channels;
    var service = new MobileAdsService(
        channels,
        new(NativePlatform.IOS),
        () => new AdMobAdsOptions("ca-app-pub-3940256099942544~1458002511")
    );
    await service.InitializeAsync();
    var initialize = transport.Calls.Single(c => c.Method == "initialize");
    Check(initialize.Channel == "dotnative.ads", "legacy channel name");
    Check(
        initialize.Args is { Count: 1 }
            && (string?)initialize.Args["applicationId"] == "ca-app-pub-3940256099942544~1458002511",
        "initialize wire shape"
    );
    const string unit = "ca-app-pub-3940256099942544/6300978111";
    await service.LoadAppOpenAsync(unit);
    await service.ShowAppOpenAsync();
    await service.ShowBannerAsync(unit);
    await service.HideBannerAsync();
    Check(
        transport
            .Calls.Select(c => c.Method)
            .SequenceEqual(["initialize", "loadAppOpen", "showAppOpen", "showBanner", "hideBanner"]),
        "legacy method names"
    );
    var show = transport.Calls.Single(c => c.Method == "showBanner").Args!;
    Check(show.Count == 1 && (string?)show["adUnitId"] == unit, "showBanner wire shape");
    // Native-packaged configuration (AddMobileAds): initialize without an application id.
    var packaged = new MobileAdsService(channels, new(NativePlatform.Android));
    await packaged.InitializeAsync();
    Check(
        transport.Calls.Last(c => c.Method == "initialize").Args!["applicationId"] is null,
        "packaged initialize carries no application id"
    );
    // Desktop targets skip the SDK entirely.
    var before = transport.Calls.Count;
    await new MobileAdsService(channels, new(NativePlatform.Linux)).InitializeAsync();
    Check(transport.Calls.Count == before, "desktop must not reach native");
}

// A native generated from another contract version is refused before any call is made.
static async Task ContractMismatch()
{
    var transport = new Transport { Mismatch = true };
    using var channels = new PlatformChannels(new Dispatcher(), transport);
    transport.Channels = channels;
    var ads = new PlacementMobileAds(channels, new(NativePlatform.Android));
    await Throws<NativeContractMismatchException>(() => ads.InitializeAsync());
    await Throws<NativeContractMismatchException>(() => ads.ConfigureAsync(new()));
    Check(transport.Calls.Count == 0, "call sent despite mismatch");
    Check(transport.Describes.Count == 1, "mismatch is cached for the session");
}

static void Check(bool ok, string message)
{
    if (!ok)
        throw new Exception(message);
}
static async Task Throws<T>(Func<Task> run)
    where T : Exception
{
    try
    {
        await run();
    }
    catch (T)
    {
        return;
    }
    throw new Exception("Expected " + typeof(T).Name);
}

sealed class Dispatcher : IUiDispatcher
{
    public bool CheckAccess() => true;

    public void Post(Action action) => action();
}

sealed class Transport : IPluginTransport
{
    public PlatformChannels Channels = null!;
    public long Slot;
    public object? SlotReply;
    public bool CanRequest;
    public string? Hold;
    public int Cancels;
    public bool FailDispose;
    public List<string> Describes = new();
    public bool LegacyNative;
    public bool Mismatch;
    public List<(string Channel, string Method, Dictionary<string, object?>? Args)> Calls = new();
    private static readonly Dictionary<uint, (string Name, string Hash)> Contracts = new()
    {
        [NamedChannels.GetId("dotnative.ads#contract", 1).Value] = (
            "dotnative.ads",
            AdsApiRegistration.Contract.Hash
        ),
        [NamedChannels.GetId("dotnative.ads.placements#contract", 1).Value] = (
            "dotnative.ads.placements",
            AdsPlacementsApiRegistration.Contract.Hash
        ),
    };
    private static readonly Dictionary<uint, string> Names = new()
    {
        [NamedChannels.GetId("dotnative.ads", 1).Value] = "dotnative.ads",
        [NamedChannels.GetId("dotnative.ads.placements", 1).Value] = "dotnative.ads.placements",
    };

    public void SendPlugin(ReadOnlySpan<byte> bytes)
    {
        if (BinaryPrimitives.ReadUInt32LittleEndian(bytes[12..]) == 2)
        {
            Cancels++;
            return;
        }
        var call = (Dictionary<string, object?>)PluginCodec.Decode(bytes[16..])!;
        var method = (string)call["method"]!;
        var channel = BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]);
        if (Contracts.TryGetValue(channel, out var contract))
        {
            Describes.Add(contract.Name);
            if (LegacyNative)
                Reply(bytes, new Dictionary<string, object?>
                {
                    ["code"] = "missing_plugin",
                    ["message"] = "No native plugin is registered for this channel.",
                }, failure: true);
            else
                Reply(bytes, new Dictionary<string, object?>
                {
                    ["version"] = 1L,
                    ["hash"] = Mismatch ? "0000000000000000" : contract.Hash,
                    ["generator"] = 1L,
                });
            return;
        }
        Calls.Add((Names[channel], method, call["arguments"] as Dictionary<string, object?>));
        if (method == Hold)
            return;
        object? result = method switch
        {
            "loadBanner" => SlotReply ?? Slot,
            "consentStatus" or "privacyOptions" or "gatherConsent" => new Dictionary<
                string,
                object?
            >
            {
                ["canRequestAds"] = CanRequest,
                ["privacyOptionsRequired"] = true,
            },
            _ => null,
        };
        var failure = method == "dispose" && FailDispose;
        if (failure)
            result = new Dictionary<string, object?>
            {
                ["code"] = "error",
                ["message"] = "dispose failed",
            };
        Reply(bytes, result, failure);
    }

    private void Reply(ReadOnlySpan<byte> request, object? result, bool failure = false)
    {
        var payload = PluginCodec.Encode(result);
        var reply = new byte[12 + payload.Length];
        request[..8].CopyTo(reply);
        BinaryPrimitives.WriteUInt32LittleEndian(reply.AsSpan(8), failure ? 1u : 0u);
        payload.CopyTo(reply, 12);
        Channels.AcceptReply(reply);
    }
}
