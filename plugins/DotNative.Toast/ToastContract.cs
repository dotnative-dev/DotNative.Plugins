using System.Threading;
using System.Threading.Tasks;
using DotNative.Plugins;

namespace DotNative.Toast;

/// <summary>
/// The wire contract of <c>dotnative.toast</c>. The method name (<c>show</c>) and the argument
/// shape (<c>{message}</c>) are the original untyped protocol, so natives and managed code of
/// different releases stay compatible. Native sources are generated from this file with
/// <c>dotnative plugin generate</c>.
/// <para>
/// <c>show</c> is asynchronous: it is a UI operation and the native side replies once the toast
/// is on screen (it does not wait for the toast to disappear). A <see cref="CancellationToken"/>
/// is allowed because the call has no resource to hand back: cancelling completes the managed
/// task immediately and a toast that was already shown simply disappears on its own.
/// </para>
/// <para>
/// Native replies <c>invalid_argument</c> for a blank or over-long message or when there is no
/// window to show it in.
/// </para>
/// </summary>
[NativeChannel("dotnative.toast", Version = 1)]
internal interface IToastApi
{
    /// <summary>Shows <paramref name="message"/> (1 to 2000 characters) as a transient toast.</summary>
    Task ShowAsync(string message, CancellationToken cancellationToken = default);
}
