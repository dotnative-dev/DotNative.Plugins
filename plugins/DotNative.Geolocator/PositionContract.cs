using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DotNative.Plugins;

namespace DotNative.Geolocator;

internal sealed record LocationFix(
    double Latitude,
    double Longitude,
    double Accuracy,
    double Altitude,
    long Timestamp
);

[NativeChannel("dotnative.geolocator", Version = 1)]
internal interface IPositionApi
{
    Task<LocationFix> GetCurrentPositionAsync(
        bool highAccuracy,
        CancellationToken cancellationToken = default
    );
    IAsyncEnumerable<LocationFix> WatchAsync(
        bool highAccuracy,
        CancellationToken cancellationToken = default
    );
}
