using System.Threading;
using System.Threading.Tasks;
using DotNative.Plugins;

namespace DotNative.MapLauncher;

/// <summary>
/// The wire contract of <c>dotnative.map-launcher</c>. Method names and argument and result shapes
/// are the original untyped protocol, byte for byte, so natives and managed code of different
/// releases stay compatible. Native sources are generated from this file:
/// <c>dotnative plugin generate --project .</c>.
/// <para>
/// The map is the wire string (<c>"apple"</c> or <c>"google"</c>), not an enum: an enum is sent as
/// its integer value, which the original protocol never did.
/// </para>
/// <para>
/// Both methods are asynchronous. <c>installed</c> asks the OS which apps handle a URL scheme and
/// <c>showMarker</c> completes when the OS has (or has not) opened the map app. The cancellation
/// token of each call cancels the call on the managed side, as before.
/// </para>
/// </summary>
[NativeChannel("dotnative.map-launcher", Version = 1)]
internal interface IMapLauncherApi
{
    /// <summary>The installed map apps as wire names (<c>"apple"</c>, <c>"google"</c>).</summary>
    Task<string[]> InstalledAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens <paramref name="map"/> at the coordinate. Fails with <c>invalid_argument</c> for an
    /// unsupported map or an empty title and with <c>map_unavailable</c> when the app cannot be opened.
    /// </summary>
    Task ShowMarkerAsync(
        string map,
        double latitude,
        double longitude,
        string title,
        CancellationToken cancellationToken = default
    );
}
