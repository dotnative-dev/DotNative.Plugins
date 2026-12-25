using System.Runtime.CompilerServices;
using DotNative.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DotNative.Geolocator;

public sealed record Position(
    double Latitude,
    double Longitude,
    double AccuracyMeters,
    double AltitudeMeters,
    DateTimeOffset Timestamp
);

public interface IGeolocator
{
    Task<Position> GetCurrentPositionAsync(
        bool highAccuracy = false,
        CancellationToken cancellationToken = default
    );
}

public interface IPositionWatcher
{
    IAsyncEnumerable<Position> WatchAsync(
        bool highAccuracy = false,
        CancellationToken cancellationToken = default
    );
}

public static class GeolocatorServices
{
    public static IServiceCollection AddGeolocator(this IServiceCollection services)
    {
        services.AddPositionApi();
        services.TryAddSingleton<ChannelGeolocator>();
        services.TryAddSingleton<IGeolocator>(sp => sp.GetRequiredService<ChannelGeolocator>());
        services.TryAddSingleton<IPositionWatcher>(sp =>
            sp.GetRequiredService<ChannelGeolocator>()
        );
        return services;
    }
}

internal sealed class ChannelGeolocator(IPositionApi api, IApplicationLifecycle lifecycle)
    : IGeolocator,
        IPositionWatcher
{
    private static Position Decode(LocationFix fix) =>
        new(
            fix.Latitude,
            fix.Longitude,
            fix.Accuracy,
            fix.Altitude,
            DateTimeOffset.FromUnixTimeMilliseconds(fix.Timestamp)
        );

    public async Task<Position> GetCurrentPositionAsync(
        bool highAccuracy = false,
        CancellationToken cancellationToken = default
    )
    {
        using var session = new ForegroundRequest(lifecycle, cancellationToken);
        var fix = await api.GetCurrentPositionAsync(highAccuracy, session.Token)
            .ConfigureAwait(false);
        session.Token.ThrowIfCancellationRequested();
        return Decode(fix);
    }

    public async IAsyncEnumerable<Position> WatchAsync(
        bool highAccuracy = false,
        [EnumeratorCancellation] CancellationToken cancellationToken = default
    )
    {
        using var session = new ForegroundRequest(lifecycle, cancellationToken);
        await foreach (var fix in api.WatchAsync(highAccuracy, session.Token).ConfigureAwait(false))
        {
            session.Token.ThrowIfCancellationRequested();
            yield return Decode(fix);
        }
    }

    private sealed class ForegroundRequest : IDisposable
    {
        private readonly IApplicationLifecycle lifecycle;
        private readonly CancellationTokenSource source;
        internal CancellationToken Token => source.Token;

        internal ForegroundRequest(IApplicationLifecycle lifecycle, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            this.lifecycle = lifecycle;
            source = CancellationTokenSource.CreateLinkedTokenSource(token);
            lifecycle.Changed += Changed;
            if (
                lifecycle.Activity is ApplicationActivity.Background or ApplicationActivity.Stopping
            )
            {
                Dispose();
                throw new PluginException(
                    "background",
                    "Location requires a foreground application."
                );
            }
        }

        private void Changed(ApplicationActivity activity)
        {
            if (activity is ApplicationActivity.Background or ApplicationActivity.Stopping)
            {
                try
                {
                    source.Cancel();
                }
                catch (ObjectDisposedException)
                { /* The request completed concurrently. */
                }
            }
        }

        public void Dispose()
        {
            lifecycle.Changed -= Changed;
            source.Dispose();
        }
    }
}
