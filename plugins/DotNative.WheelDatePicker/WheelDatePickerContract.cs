using System.Threading;
using System.Threading.Tasks;
using DotNative.Plugins;

namespace DotNative.WheelDatePicker;

/// <summary>
/// The wire contract of <c>dotnative.wheeldatepicker</c>. Method names and argument and result
/// shapes are the original untyped protocol, byte for byte, so natives and managed code of
/// different releases stay compatible. Native sources are generated from this file with
/// <c>dotnative plugin generate --project .</c>.
/// <para>
/// Dates travel as ISO <c>yyyy-MM-dd</c> text, as before; the managed renderer converts them to
/// and from <see cref="System.DateOnly"/> and validates the native result. The arguments are
/// individual parameters (not one record) because the original protocol sent a flat map.
/// </para>
/// </summary>
[NativeChannel("dotnative.wheeldatepicker", Version = 1)]
internal interface IWheelDatePickerApi
{
    /// <summary>
    /// Shows the native wheel dialog. Returns the confirmed date, or null when the dialog was
    /// dismissed or cancelled. Cancelling the token dismisses the dialog natively.
    /// </summary>
    Task<string?> ShowAsync(
        string minimumDate,
        string maximumDate,
        string initialDate,
        string title,
        string confirmText,
        string cancelText,
        string? locale,
        bool looping,
        CancellationToken cancellationToken = default
    );

    /// <summary>Dismisses the open dialog (completing its show with null); a no-op when none is open.</summary>
    Task CancelAsync();
}
