using System.Buffers.Binary;
using DotNative;
using DotNative.Plugins;
using DotNative.WheelTimePicker;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

/// <summary>
/// Drives the native renderer through the generated client against a fake native, and compares the
/// bytes it sends with what the untyped MethodChannel client sent before the port.
/// </summary>
internal static class WireTests
{
    private static readonly ChannelId PickerId = NamedChannels.GetId("dotnative.wheeltimepicker", 1);
    private static readonly ChannelId MetaId = NamedChannels.GetId(
        "dotnative.wheeltimepicker#contract",
        1
    );

    public static void Run()
    {
        ShowIsWireCompatible(typed: false);
        ShowIsWireCompatible(typed: true);
        CancelDismissesNativeDialog();
        InvalidResultIsRejected();
        NativeErrorSurfaces();
        Console.WriteLine("PASS wire");
    }

    private static void ShowIsWireCompatible(bool typed)
    {
        using var fixture = new Fixture(typed);
        var pending = fixture.Renderer.ShowAsync(
            new TimePickerOptions
            {
                InitialTime = new TimeOnly(9, 7),
                MinuteInterval = 5,
                Is24Hour = false,
                Locale = "sr-Latn-RS",
                Title = "Start",
                ConfirmText = "Save",
                CancelText = "Back",
                Looping = false,
            }
        );
        fixture.Pump(() => fixture.Transport.Show is not null);
        // The untyped client sent exactly this map: same keys, same value types, kind 1.
        var show = fixture.Transport.Show!;
        Assert.Equal(PickerId.Value, show.Channel);
        Assert.Equal(1u, show.Kind);
        var expected = PluginCodec.Encode(
            new Dictionary<string, object?>
            {
                ["method"] = "show",
                ["arguments"] = new Dictionary<string, object?>
                {
                    ["initialTime"] = "09:05",
                    ["minuteInterval"] = 5L,
                    ["is24Hour"] = false,
                    ["locale"] = "sr-Latn-RS",
                    ["title"] = "Start",
                    ["confirmText"] = "Save",
                    ["cancelText"] = "Back",
                    ["looping"] = false,
                }
            }
        );
        Assert.Equal(expected.Length, show.Payload.Length);
        Assert.True(Same(PluginCodec.Decode(show.Payload), PluginCodec.Decode(expected)));
        fixture.Transport.Reply(show, "09:10");
        Assert.Equal(new TimeOnly(9, 10), fixture.Pump(pending));
        // A legacy native never sees the meta channel's describe except as a missing plugin.
        Assert.Equal(1, fixture.Transport.Describes);
    }

    private static void CancelDismissesNativeDialog()
    {
        using var fixture = new Fixture(typed: true);
        using var cancellation = new CancellationTokenSource();
        var pending = fixture.Renderer.ShowAsync(
            new TimePickerOptions { InitialTime = new TimeOnly(1, 2) },
            cancellation.Token
        );
        fixture.Pump(() => fixture.Transport.Show is not null);
        cancellation.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => fixture.Pump(pending));
        // Kind 2 for the show call, then an explicit "cancel" call, as before the port.
        fixture.Pump(() => fixture.Transport.Methods.Contains("cancel"));
        Assert.Contains(fixture.Transport.Kinds, kind => kind == 2);
        Assert.True(
            fixture.Transport.Methods.IndexOf("cancel") > fixture.Transport.Methods.IndexOf("show")
        );
    }

    private static void InvalidResultIsRejected()
    {
        foreach (var bad in new[] { "25:00", "09:07", "nope" })
        {
            using var fixture = new Fixture(typed: true);
            var pending = fixture.Renderer.ShowAsync(
                new TimePickerOptions { InitialTime = new TimeOnly(9, 0), MinuteInterval = 5 }
            );
            fixture.Pump(() => fixture.Transport.Show is not null);
            fixture.Transport.Reply(fixture.Transport.Show!, bad);
            Assert.Throws<InvalidDataException>(() => fixture.Pump(pending));
        }
        using var dismissed = new Fixture(typed: true);
        var none = dismissed.Renderer.ShowAsync(new TimePickerOptions());
        dismissed.Pump(() => dismissed.Transport.Show is not null);
        dismissed.Transport.Reply(dismissed.Transport.Show!, null);
        Assert.Null(dismissed.Pump(none));
    }

    private static void NativeErrorSurfaces()
    {
        using var fixture = new Fixture(typed: true);
        var pending = fixture.Renderer.ShowAsync(new TimePickerOptions());
        fixture.Pump(() => fixture.Transport.Show is not null);
        fixture.Transport.Fail(fixture.Transport.Show!, "picker_unavailable", "busy");
        var error = Assert.Throws<NativeChannelException>(() => fixture.Pump(pending));
        Assert.Equal("picker_unavailable", error.Code);
        Assert.IsAssignableFrom<PluginException>(error);
    }

    private static bool Same(object? left, object? right) =>
        (left, right) switch
        {
            (null, null) => true,
            (Dictionary<string, object?> a, Dictionary<string, object?> b) => a.Count == b.Count
                && a.All(pair => b.TryGetValue(pair.Key, out var other) && Same(pair.Value, other)),
            _ => left is not null && left.GetType() == right?.GetType() && left.Equals(right),
        };

    internal sealed record Packet(uint Channel, uint Kind, string? Method, byte[] Message)
    {
        public byte[] Payload => Message[16..];
    }

    private sealed class Fixture : IDisposable
    {
        private readonly ServiceProvider services;
        private readonly PlatformChannels channels;

        public Fixture(bool typed)
        {
            Dispatcher = new PumpDispatcher();
            Transport = new FakeNative(typed);
            channels = new PlatformChannels(Dispatcher, Transport);
            Transport.Channels = channels;
            services = new ServiceCollection()
                .AddSingleton<IPlatformChannels>(channels)
                .AddWheelTimePicker()
                .BuildServiceProvider();
            Renderer = new NativeTimeRenderer(
                services.GetRequiredService<IWheelTimePickerApi>(),
                new TimePickerOptions()
            );
        }

        public PumpDispatcher Dispatcher { get; }
        public FakeNative Transport { get; }
        public NativeTimeRenderer Renderer { get; }

        public T Pump<T>(Task<T> task)
        {
            Pump((Task)task);
            return task.GetAwaiter().GetResult();
        }

        public void Pump(Task task)
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (!task.IsCompleted && DateTime.UtcNow < deadline)
            {
                Dispatcher.Drain();
                Thread.Sleep(1);
            }
            task.WaitAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
        }

        public void Pump(Func<bool> condition)
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (!condition() && DateTime.UtcNow < deadline)
            {
                Dispatcher.Drain();
                Thread.Sleep(1);
            }
            Assert.True(condition());
        }

        public void Dispose()
        {
            services.Dispose();
            channels.Dispose();
        }
    }

    internal sealed class FakeNative(bool typed) : IPluginTransport
    {
        private readonly object gate = new();
        private readonly List<Packet> packets = [];
        public PlatformChannels Channels = null!;

        public Packet? Show
        {
            get
            {
                lock (gate)
                    return packets.FirstOrDefault(p => p.Method == "show");
            }
        }

        public List<string?> Methods
        {
            get
            {
                lock (gate)
                    return packets.Select(p => p.Method).ToList();
            }
        }

        public List<uint> Kinds
        {
            get
            {
                lock (gate)
                    return packets.Select(p => p.Kind).ToList();
            }
        }

        public int Describes
        {
            get
            {
                lock (gate)
                    return packets.Count(p => p.Method == "describe");
            }
        }

        public void SendPlugin(ReadOnlySpan<byte> message)
        {
            var packet = message.ToArray();
            var channel = BinaryPrimitives.ReadUInt32LittleEndian(message[8..]);
            var kind = BinaryPrimitives.ReadUInt32LittleEndian(message[12..]);
            string? method = null;
            if (kind == 1)
                method = (string)
                    ((Dictionary<string, object?>)PluginCodec.Decode(message[16..])!)["method"]!;
            var entry = new Packet(channel, kind, method, packet);
            lock (gate)
                packets.Add(entry);
            if (channel == MetaId.Value)
            {
                if (!typed)
                    Fail(entry, "missing_plugin", "No native plugin is registered for this channel.");
                else
                    Reply(
                        entry,
                        new Dictionary<string, object?>
                        {
                            ["version"] = 1L,
                            ["hash"] = WheelTimePickerApiRegistration.Contract.Hash,
                            ["generator"] = 1L,
                        }
                    );
                return;
            }
            if (method == "cancel")
                Reply(entry, null);
        }

        public void Reply(Packet request, object? value) => Send(request, 0, value);

        public void Fail(Packet request, string code, string message) =>
            Send(
                request,
                1,
                new Dictionary<string, object?> { ["code"] = code, ["message"] = message }
            );

        private void Send(Packet request, uint status, object? value)
        {
            var payload = PluginCodec.Encode(value);
            var reply = new byte[12 + payload.Length];
            request.Message.AsSpan(0, 8).CopyTo(reply);
            BinaryPrimitives.WriteUInt32LittleEndian(reply.AsSpan(8), status);
            payload.CopyTo(reply, 12);
            Channels.AcceptReply(reply);
        }
    }
}
