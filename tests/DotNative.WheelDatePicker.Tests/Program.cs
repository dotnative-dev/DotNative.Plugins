// Fake-transport checks (no device): run with
//   dotnet run --project tests/DotNative.WheelDatePicker.Tests -p:DotNativeSourceRoot=<dotNative checkout>
using System.Buffers.Binary;
using DotNative;
using DotNative.Plugins;
using DotNative.WheelDatePicker;

var failures = 0;
void Check(bool ok, string name)
{
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}");
    if (!ok)
        failures++;
}

foreach (var typed in new[] { false, true })
{
    var label = typed ? "typed native" : "legacy native";
    var native = new FakeNative(typed);
    var channels = new PlatformChannels(new InlineDispatcher(), native);
    native.Channels = channels;
    var options = new DatePickerOptions
    {
        MinimumDate = new(2023, 1, 1),
        MaximumDate = new(2025, 12, 31),
        InitialDate = new(2024, 1, 31),
        Title = "T",
        ConfirmText = "OK",
        CancelText = "No",
        Locale = "en-US",
        Looping = false,
    };
    var target = new PresentationTarget(NativePlatform.IOS);

    var date = await WheelDatePicker.ShowAsync(null!, new InlineDispatcher(), channels, target, options);
    Check(date == new DateOnly(2024, 2, 29), $"{label}: show returns the native date");

    // Wire compatibility: the request is exactly what the untyped client sent.
    var show = native.Show!;
    var expected = new Dictionary<string, object?>
    {
        ["minimumDate"] = "2023-01-01",
        ["maximumDate"] = "2025-12-31",
        ["initialDate"] = "2024-01-31",
        ["title"] = "T",
        ["confirmText"] = "OK",
        ["cancelText"] = "No",
        ["locale"] = "en-US",
        ["looping"] = false,
    };
    var actual = (Dictionary<string, object?>)show["arguments"]!;
    Check(
        actual.Count == expected.Count && expected.All(p => actual.TryGetValue(p.Key, out var v) && Equals(v, p.Value)),
        $"{label}: show arguments are the original flat map"
    );
    Check(native.Channel == NamedChannels.GetId("dotnative.wheeldatepicker", 1).Value, $"{label}: original channel id");
    Check(!native.Methods.Contains("cancel"), $"{label}: no cancel after a completed show");
    Check(native.Methods.Count(m => m == "describe") == (typed ? 1 : 1), $"{label}: handshake once");

    // Dismissal is null.
    native.Result = null;
    date = await WheelDatePicker.ShowAsync(null!, new InlineDispatcher(), channels, target, options);
    Check(date is null, $"{label}: null reply is dismissal");

    // An out-of-range native date is rejected as before.
    native.Result = "2030-01-01";
    try
    {
        await WheelDatePicker.ShowAsync(null!, new InlineDispatcher(), channels, target, options);
        Check(false, $"{label}: out-of-range result rejected");
    }
    catch (InvalidDataException)
    {
        Check(true, $"{label}: out-of-range result rejected");
    }

    // Native errors keep their code and stay PluginException.
    native.Fail = ("picker_unavailable", "Another dialog is already presented");
    try
    {
        await WheelDatePicker.ShowAsync(null!, new InlineDispatcher(), channels, target, options);
        Check(false, $"{label}: error surfaces");
    }
    catch (PluginException error)
    {
        Check(error.Code == "picker_unavailable" && error is NativeChannelException, $"{label}: error code kept");
    }

    // Cancellation: the call is cancelled, a kind 2 goes to native, then "cancel" is sent.
    native.Result = "2024-02-29";
    native.Hold = true;
    native.Methods.Clear();
    using var cts = new CancellationTokenSource();
    var pending = WheelDatePicker.ShowAsync(null!, new InlineDispatcher(), channels, target, options, cts.Token);
    cts.Cancel();
    try
    {
        await pending;
        Check(false, $"{label}: cancelled");
    }
    catch (OperationCanceledException)
    {
        Check(true, $"{label}: cancelled");
    }
    Check(native.CancelKinds == 1, $"{label}: native received the cancellation message");
    var order = native.Methods.Where(m => m is "show" or "cancel").ToList();
    Check(order.SequenceEqual(["show", "cancel"]), $"{label}: show then cancel order");
    native.Hold = false;
}

Console.WriteLine(failures == 0 ? "all passed" : $"{failures} failed");
return failures;

internal sealed class InlineDispatcher : IUiDispatcher
{
    public bool CheckAccess() => true;

    public void Post(Action action) => action();
}

internal sealed class FakeNative(bool typed) : IPluginTransport
{
    private static readonly ChannelId Meta = NamedChannels.GetId("dotnative.wheeldatepicker#contract");
    public PlatformChannels? Channels;
    public Dictionary<string, object?>? Show;
    public uint Channel;
    public string? Result = "2024-02-29";
    public (string Code, string Message)? Fail;
    public bool Hold;
    public int CancelKinds;
    public readonly List<string> Methods = [];

    public void SendPlugin(ReadOnlySpan<byte> message)
    {
        var id = BinaryPrimitives.ReadInt64LittleEndian(message);
        var channel = BinaryPrimitives.ReadUInt32LittleEndian(message[8..]);
        var kind = BinaryPrimitives.ReadUInt32LittleEndian(message[12..]);
        if (kind == 2)
        {
            CancelKinds++;
            return;
        }
        var call = (Dictionary<string, object?>)PluginCodec.Decode(message[16..])!;
        var method = (string)call["method"]!;
        uint status = 0;
        object? value = null;
        if (channel == Meta.Value)
        {
            Methods.Add("describe");
            if (!typed)
            {
                status = 1;
                value = new Dictionary<string, object?> { ["code"] = "missing_plugin", ["message"] = "none" };
            }
            else
                value = new Dictionary<string, object?>
                {
                    ["version"] = 1L,
                    ["hash"] = WheelDatePickerApiRegistration.Contract.Hash,
                    ["generator"] = 1L,
                };
        }
        else
        {
            Methods.Add(method);
            Channel = channel;
            if (method == "show")
            {
                Show = call;
                if (Hold)
                    return; // never answered: the caller cancels
                if (Fail is { } f)
                {
                    Fail = null;
                    status = 1;
                    value = new Dictionary<string, object?> { ["code"] = f.Code, ["message"] = f.Message };
                }
                else
                    value = Result;
            }
        }
        var body = PluginCodec.Encode(value);
        var reply = new byte[12 + body.Length];
        BinaryPrimitives.WriteInt64LittleEndian(reply, id);
        BinaryPrimitives.WriteUInt32LittleEndian(reply.AsSpan(8), status);
        body.CopyTo(reply, 12);
        Channels!.AcceptReply(reply);
    }
}
