using DotNative;
using DotNative.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DotNative.AppTrackingTransparency;

// ─────────────────────────────────────────────────────────────
// Public API
// ─────────────────────────────────────────────────────────────

public enum TrackingStatus
{
    NotDetermined,
    Restricted,
    Denied,
    Authorized,
    NotSupported,
}

public interface IAppTrackingTransparency
{
    Task<TrackingStatus> StatusAsync(CancellationToken cancellationToken = default);

    Task<TrackingStatus> RequestAsync(CancellationToken cancellationToken = default);

    Task<string> AdvertisingIdentifierAsync(CancellationToken cancellationToken = default);
}

// ─────────────────────────────────────────────────────────────
// Dependency Injection
// ─────────────────────────────────────────────────────────────

public static class AppTrackingTransparencyServices
{
    public static IServiceCollection AddAppTrackingTransparency(this IServiceCollection services)
    {
        services.AddTrackingApi();
        services.TryAddSingleton<IAppTrackingTransparency, AppTrackingTransparencyService>();
        return services;
    }
}

// ─────────────────────────────────────────────────────────────
// Implementation
// ─────────────────────────────────────────────────────────────

internal sealed class AppTrackingTransparencyService(ITrackingApi api, PresentationTarget target)
    : IAppTrackingTransparency
{
    private const string UnavailableIdentifier = "00000000-0000-0000-0000-000000000000";

    private bool IsiOS => target.Platform == NativePlatform.IOS;

    public async Task<TrackingStatus> StatusAsync(CancellationToken cancellationToken = default)
    {
        if (!IsiOS)
            return TrackingStatus.NotSupported;

        return Parse(await api.StatusAsync(cancellationToken).ConfigureAwait(false));
    }

    public async Task<TrackingStatus> RequestAsync(CancellationToken cancellationToken = default)
    {
        if (!IsiOS)
            return TrackingStatus.NotSupported;

        return Parse(await api.RequestAsync(cancellationToken).ConfigureAwait(false));
    }

    public async Task<string> AdvertisingIdentifierAsync(
        CancellationToken cancellationToken = default
    )
    {
        if (!IsiOS)
            return UnavailableIdentifier;

        var identifier = await api.AdvertisingIdentifierAsync(cancellationToken)
            .ConfigureAwait(false);

        return identifier.Length is > 0 and <= 64
            ? identifier
            : throw new InvalidDataException("Invalid advertising identifier.");
    }

    private static TrackingStatus Parse(string value) =>
        value switch
        {
            "notDetermined" => TrackingStatus.NotDetermined,
            "restricted" => TrackingStatus.Restricted,
            "denied" => TrackingStatus.Denied,
            "authorized" => TrackingStatus.Authorized,
            "notSupported" => TrackingStatus.NotSupported,
            _ => throw new InvalidDataException("Invalid tracking status."),
        };
}

[NativeChannel("dotnative.tracking-transparency", Version = 1)]
internal interface ITrackingApi
{
    Task<string> StatusAsync(CancellationToken cancellationToken = default);
    Task<string> RequestAsync(CancellationToken cancellationToken = default);
    Task<string> AdvertisingIdentifierAsync(CancellationToken cancellationToken = default);
}
