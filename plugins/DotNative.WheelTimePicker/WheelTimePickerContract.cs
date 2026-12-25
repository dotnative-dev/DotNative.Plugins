using DotNative.Plugins;

namespace DotNative.WheelTimePicker;

/// <summary>
/// The wire contract of <c>dotnative.wheeltimepicker</c>: the method names and argument and result
/// shapes of the original untyped protocol, byte for byte. The native sources in
/// <c>Platform/*/DotNative.WheelTimePicker.Contracts.g.*</c> are generated from this file with <c>dotnative plugin generate</c>.
/// </summary>
[NativeChannel("dotnative.wheeltimepicker", Version = 1)]
internal interface IWheelTimePickerApi
{
    /// <summary>
    /// Shows the native wheel dialog and returns the chosen time as <c>HH:mm</c>, or null when it was
    /// dismissed. Cancelling the token dismisses the dialog natively.
    /// </summary>
    Task<string?> ShowAsync(
        string initialTime,
        int minuteInterval,
        bool is24Hour,
        string? locale,
        string title,
        string confirmText,
        string cancelText,
        bool looping,
        CancellationToken cancellationToken = default
    );

    /// <summary>Dismisses the dialog that is open, if any.</summary>
    Task CancelAsync();
}
