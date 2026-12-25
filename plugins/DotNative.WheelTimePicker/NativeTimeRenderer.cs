using System.Globalization;
using DotNative.Plugins;

namespace DotNative.WheelTimePicker;

internal sealed class NativeTimeRenderer(IWheelTimePickerApi api, TimePickerOptions defaults)
    : IWheelTimePicker
{
    private readonly SemaphoreSlim gate = new(1, 1);

    public async Task<TimeOnly?> ShowAsync(
        TimePickerOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        var value = options ?? defaults;
        TimeWheel.ValidateInterval(value.MinuteInterval);
        var time = TimeWheel.Snap(
            value.InitialTime ?? TimeOnly.FromDateTime(DateTime.Now),
            value.MinuteInterval
        );
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await api.ShowAsync(
                    time.ToString("HH:mm", CultureInfo.InvariantCulture),
                    value.MinuteInterval,
                    value.Is24Hour,
                    value.Locale,
                    value.Title,
                    value.ConfirmText,
                    value.CancelText,
                    value.Looping,
                    cancellationToken
                )
                .ConfigureAwait(false);
            if (result is null)
                return null;
            if (
                !TimeOnly.TryParseExact(
                    result,
                    "HH:mm",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var selected
                )
                || selected.Minute % value.MinuteInterval != 0
            )
                throw new InvalidDataException("The native picker returned an invalid time.");
            return selected;
        }
        finally
        {
            try
            {
                if (cancellationToken.IsCancellationRequested)
                    await api.CancelAsync().ConfigureAwait(false);
            }
            finally
            {
                gate.Release();
            }
        }
    }
}
