using System.Globalization;
using System.Runtime.CompilerServices;
using DotNative.Plugins;

namespace DotNative.WheelDatePicker;

internal sealed class NativeDateRenderer(IPlatformChannels channels, DatePickerOptions defaults)
    : IWheelDatePicker
{
    private readonly IWheelDatePickerApi api = new WheelDatePickerApiClient(channels);
    private static readonly ConditionalWeakTable<IPlatformChannels, SemaphoreSlim> Gates = new();
    private readonly SemaphoreSlim gate = Gates.GetValue(channels, _ => new(1, 1));

    public async Task<DateOnly?> ShowAsync(
        DatePickerOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        var value = options ?? defaults;
        if (value.MinimumDate > value.MaximumDate)
            throw new ArgumentException(
                "MinimumDate must not exceed MaximumDate.",
                nameof(options)
            );
        if (value.MaximumDate.Year - value.MinimumDate.Year > 500)
            throw new ArgumentException(
                "The supported range is at most 500 years.",
                nameof(options)
            );
        var date = value.InitialDate ?? DateOnly.FromDateTime(DateTime.Today);
        if (date < value.MinimumDate)
            date = value.MinimumDate;
        if (date > value.MaximumDate)
            date = value.MaximumDate;
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        var sent = false;
        try
        {
            // Complete the contract handshake first so that the show request, and the cancel
            // that may follow it, are handed to the dispatcher in order (it is FIFO), and so
            // that a cancellation during the handshake sends nothing at all.
            await TypedChannel
                .Get(channels, WheelDatePickerApiRegistration.Contract)
                .VerifyAsync(cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            sent = true;
            var result = await api.ShowAsync(
                    value.MinimumDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    value.MaximumDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    value.Title,
                    value.ConfirmText,
                    value.CancelText,
                    value.Locale,
                    value.Looping,
                    cancellationToken
                )
                .ConfigureAwait(false);
            if (result is null)
                return null;
            if (
                !DateOnly.TryParseExact(
                    result,
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var selected
                )
                || selected < value.MinimumDate
                || selected > value.MaximumDate
            )
                throw new InvalidDataException("The native picker returned an invalid date.");
            return selected;
        }
        finally
        {
            try
            {
                if (sent && cancellationToken.IsCancellationRequested)
                    await api.CancelAsync().ConfigureAwait(false);
            }
            finally
            {
                gate.Release();
            }
        }
    }
}
