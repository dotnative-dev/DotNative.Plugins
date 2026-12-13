using System.Threading.Tasks;
using DotNative.Plugins;

namespace DotNative.Share;

/// <summary>
/// The wire contract of <c>dotnative.share</c>. Method names and argument shapes are the original
/// untyped protocol, byte for byte, so natives and managed code of different releases stay
/// compatible. Native sources are generated from this file with <c>dotnative plugin generate</c>.
/// <para>
/// The method is asynchronous: it completes when the system share UI is dismissed (iOS, macOS,
/// Windows) or once it has been presented (Android, Linux). It has no <c>CancellationToken</c>
/// parameter on the wire; the C# caller's token still cancels the task, which sends the SDK's
/// cancel message so natives can dismiss their UI.
/// </para>
/// </summary>
[NativeChannel("dotnative.share", Version = 1)]
internal interface IShareApi
{
    /// <summary>Shows the system share UI for <paramref name="text"/>, with an optional <paramref name="subject"/>.</summary>
    [NativeMethod("shareText")]
    Task ShareTextAsync(
        string text,
        string? subject = null,
        CancellationToken cancellationToken = default
    );
}
