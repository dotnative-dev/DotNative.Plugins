using System.Buffers.Binary;
using System.Net;
using System.Text;
using DotNative;
using DotNative.PdfView;
using DotNative.Plugins;

var root = Path.Combine(Path.GetTempPath(), "pdf-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var source = new Uri("https://documents.example.com/policy.pdf");
    var options = new PdfViewOptions("Policy", MaxBytes: 1024, MaxCachedFiles: 2);
    foreach (
        var uri in new[]
        {
            "http://example.com/a",
            "file:///etc/passwd",
            "https://u:p@example.com/a",
            "https://localhost/a",
        }
    )
        await Throws<ArgumentException>(() =>
        {
            PdfCache.Validate(new(uri), options);
            return Task.CompletedTask;
        });
    var handler = new HttpStub();
    var clock = new Clock();
    using var cache = new PdfCache(root, handler, clock);
    var path = await cache.GetAsync(source, options, null, default);
    Check(File.Exists(path) && handler.Calls == 1, "download failed");
    var hits = await Task.WhenAll(
        Enumerable.Range(0, 10).Select(_ => cache.GetAsync(source, options, null, default))
    );
    Check(hits.All(x => x == path) && handler.Calls == 1, "cache/concurrent dedupe failed");
    clock.Now = clock.Now.AddDays(8);
    await cache.GetAsync(source, options, null, default);
    Check(handler.Calls == 2, "expired cache not refreshed");
    File.WriteAllText(path, "html");
    await cache.GetAsync(source, options, null, default);
    Check(handler.Calls == 3, "corrupt cache reused");
    handler.Bytes = Encoding.ASCII.GetBytes("not a pdf");
    await Throws<InvalidDataException>(() =>
        cache.GetAsync(new("https://documents.example.com/bad.pdf"), options, null, default)
    );
    handler.Bytes = Encoding.ASCII.GetBytes("%PDF-1.7\n" + new string('x', 2048));
    handler.Chunked = true;
    await Throws<InvalidDataException>(() =>
        cache.GetAsync(new("https://documents.example.com/large.pdf"), options, null, default)
    );
    Check(Directory.GetFiles(root, "*.partial").Length == 0, "partial file leaked");
    handler.Redirect = new("http://documents.example.com/downgrade.pdf");
    await Throws<ArgumentException>(() =>
        cache.GetAsync(new("https://documents.example.com/redirect.pdf"), options, null, default)
    );
    handler.Redirect = source;
    await Throws<HttpRequestException>(() =>
        cache.GetAsync(new("https://documents.example.com/loop.pdf"), options, null, default)
    );
    handler.Redirect = null;
    handler.Bytes = "%PDF-1.7\nbody"u8.ToArray();
    handler.Chunked = false;
    using var cancel = new CancellationTokenSource();
    cancel.Cancel();
    await Throws<OperationCanceledException>(() =>
        cache.GetAsync(source, options, null, cancel.Token)
    );
    await cache.GetAsync(new("https://documents.example.com/2.pdf"), options, null, default);
    await cache.GetAsync(new("https://documents.example.com/3.pdf"), options, null, default);
    Check(Directory.GetFiles(root, "*.pdf").Length <= 2, "cache bound ignored");
    // The same native scenario against a legacy native (no contract handshake: the meta channel
    // answers missing_plugin) and a generated native that answers the handshake.
    foreach (var typed in new[] { false, true })
        await NativeScenario(typed, source, options, cache, root);
    Console.WriteLine(
        "PASS PDF: typed wire compatibility (legacy and handshaking native), validation, download, concurrent cache, expiry, corrupt cache, bounded chunked stream, redirect validation/limit, cancellation, eviction, exclusive native presentation, native failure invalidation, unsupported platform."
    );
}
finally
{
    Directory.Delete(root, true);
}
static async Task NativeScenario(
    bool typed,
    Uri source,
    PdfViewOptions options,
    PdfCache cache,
    string root
)
{
    var transport = new Transport
    {
        Typed = typed,
        Directory = Path.Combine(root, "native-cache" + (typed ? "-typed" : "-legacy")),
    };
    using var channels = new PlatformChannels(new Dispatcher(), transport);
    transport.Channels = channels;
    var viewer = new PdfViewer(channels, new(NativePlatform.Android), cache);
    using var presentCancel = new CancellationTokenSource();
    var labelled = options with
    {
        InitialPage = 3,
        Labels = new("Zatvori", "Prethodna", "Sljedeca"),
    };
    var present = viewer.PresentAsync(source, labelled, cancellationToken: presentCancel.Token);
    await Wait(() => transport.Requests == 1);
    Check(
        Path.GetDirectoryName(transport.PresentedPath) == transport.Directory,
        "native cache directory ignored"
    );
    // Wire compatibility: the arguments are exactly the untyped protocol's map.
    var sent = transport.PresentArguments!;
    Check(
        sent.Count == 6
            && (string)sent["path"]! == transport.PresentedPath
            && (string)sent["title"]! == "Policy"
            && (long)sent["initialPage"]! == 3
            && (string)sent["closeLabel"]! == "Zatvori"
            && (string)sent["previousLabel"]! == "Prethodna"
            && (string)sent["nextLabel"]! == "Sljedeca",
        "present arguments differ from the untyped protocol"
    );
    Check(transport.Methods.Contains("cacheDirectory"), "cacheDirectory not sent");
    Check(!typed || transport.Handshakes == 1, "handshake count");
    await Throws<InvalidOperationException>(() => viewer.PresentAsync(source, options));
    presentCancel.Cancel();
    await Throws<OperationCanceledException>(() => present);
    Check(transport.Cancels == 1, "native cancellation missing");
    transport.Fail = true;
    var failure = await Throws<PluginException>(() => viewer.PresentAsync(source, options));
    Check(failure.Code == "invalid_pdf", "invalid_pdf code lost");
    Check(
        !typed || failure is NativeChannelException,
        "typed native error is not a NativeChannelException"
    );
    Check(!File.Exists(transport.PresentedPath), "native corrupt PDF retained in cache");
    transport.Fail = false;
    transport.BusyNext = true;
    var busy = await Throws<PluginException>(() => viewer.PresentAsync(source, options));
    Check(busy.Code == "busy", "busy code lost");
    await Throws<PlatformNotSupportedException>(() =>
        new PdfViewer(channels, new(NativePlatform.Linux), cache).PresentAsync(source, options)
    );
}
static void Check(bool ok, string message)
{
    if (!ok)
        throw new Exception(message);
}
static async Task<T> Throws<T>(Func<Task> run)
    where T : Exception
{
    try
    {
        await run();
    }
    catch (T error)
    {
        return error;
    }
    throw new Exception("Expected " + typeof(T).Name);
}
static async Task Wait(Func<bool> condition)
{
    for (var i = 0; i < 1000 && !condition(); i++)
        await Task.Delay(1);
    Check(condition(), "timeout");
}

sealed class Clock : TimeProvider
{
    public DateTimeOffset Now = DateTimeOffset.UtcNow;

    public override DateTimeOffset GetUtcNow() => Now;
}

sealed class HttpStub : HttpMessageHandler
{
    public int Calls;
    public byte[] Bytes = "%PDF-1.7\nbody"u8.ToArray();
    public bool Chunked;
    public Uri? Redirect;

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken token
    )
    {
        token.ThrowIfCancellationRequested();
        Calls++;
        var response = new HttpResponseMessage(
            Redirect is null ? HttpStatusCode.OK : HttpStatusCode.Redirect
        );
        if (Redirect is not null)
            response.Headers.Location = Redirect;
        response.Content = Chunked ? new Chunked(Bytes) : new ByteArrayContent(Bytes);
        return Task.FromResult(response);
    }
}

sealed class Chunked(byte[] bytes) : HttpContent
{
    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return false;
    }

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
        stream.WriteAsync(bytes).AsTask();
}

sealed class Dispatcher : IUiDispatcher
{
    public bool CheckAccess() => true;

    public void Post(Action action) => action();
}

sealed class Transport : IPluginTransport
{
    private static readonly uint MetaId = NamedChannels.GetId("dotnative.pdf-view#contract", 1).Value;
    public PlatformChannels Channels = null!;
    public bool Typed;
    public bool BusyNext;
    public int Requests;
    public int Cancels;
    public int Handshakes;
    public bool Fail;
    public string Directory = "";
    public string PresentedPath = "";
    public Dictionary<string, object?>? PresentArguments;
    public List<string> Methods = [];

    public void SendPlugin(ReadOnlySpan<byte> bytes)
    {
        if (BinaryPrimitives.ReadUInt32LittleEndian(bytes[12..]) == 2)
        {
            Cancels++;
            return;
        }
        var call = (Dictionary<string, object?>)PluginCodec.Decode(bytes[16..])!;
        var method = (string)call["method"]!;
        if (BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]) == MetaId)
        {
            if (!Typed)
                Send(
                    bytes,
                    1,
                    new Dictionary<string, object?>
                    {
                        ["code"] = "missing_plugin",
                        ["message"] = "No native plugin is registered for this channel.",
                    }
                );
            else
            {
                Handshakes++;
                Send(
                    bytes,
                    0,
                    new Dictionary<string, object?>
                    {
                        ["version"] = 1L,
                        ["hash"] = PdfViewApiRegistration.Contract.Hash,
                        ["generator"] = 1L,
                    }
                );
            }
            return;
        }
        Methods.Add(method);
        if (method == "cacheDirectory")
        {
            Send(bytes, 0, Directory);
            return;
        }
        var arguments = (Dictionary<string, object?>)call["arguments"]!;
        PresentedPath = (string)arguments["path"]!;
        PresentArguments = arguments;
        if (BusyNext)
        {
            BusyNext = false;
            Send(
                bytes,
                1,
                new Dictionary<string, object?>
                {
                    ["code"] = "busy",
                    ["message"] = "A PDF viewer is already open",
                }
            );
            return;
        }
        Requests++;
        if (!Fail)
            return;
        Send(
            bytes,
            1,
            new Dictionary<string, object?>
            {
                ["code"] = "invalid_pdf",
                ["message"] = "Corrupt PDF",
            }
        );
    }

    private void Send(ReadOnlySpan<byte> request, uint status, object? value)
    {
        var payload = PluginCodec.Encode(value);
        var reply = new byte[12 + payload.Length];
        request[..8].CopyTo(reply);
        BinaryPrimitives.WriteUInt32LittleEndian(reply.AsSpan(8), status);
        payload.CopyTo(reply, 12);
        Channels.AcceptReply(reply);
    }
}
