using DotNative;
using DotNative.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DotNative.MapLauncher;

// ─────────────────────────────────────────────────────────────
// Public API
// ─────────────────────────────────────────────────────────────

public enum MapApp
{
    Apple,
    Google,
}

public readonly record struct InstalledMap(MapApp App, string Name);

public interface IMapLauncher
{
    Task<IReadOnlyList<InstalledMap>> InstalledMapsAsync(
        CancellationToken cancellationToken = default);

    Task ShowMarkerAsync(
        MapApp app,
        double latitude,
        double longitude,
        string title,
        CancellationToken cancellationToken = default);
}

// ─────────────────────────────────────────────────────────────
// Dependency Injection
// ─────────────────────────────────────────────────────────────

public static class MapLauncherServices
{
    public static IServiceCollection AddMapLauncher(
        this IServiceCollection services)
    {
        services.AddMapLauncherApi();
        services.TryAddSingleton<IMapLauncher, MapLauncherService>();
        return services;
    }
}

// ─────────────────────────────────────────────────────────────
// Implementation
// ─────────────────────────────────────────────────────────────

internal sealed class MapLauncherService(IMapLauncherApi api, PresentationTarget target)
    : IMapLauncher
{
    private bool IsDesktop =>
        target.Platform is NativePlatform.Windows or NativePlatform.Linux;

    public async Task<IReadOnlyList<InstalledMap>> InstalledMapsAsync(
        CancellationToken cancellationToken = default)
    {
        var items = await api.InstalledAsync(cancellationToken).ConfigureAwait(false);

        var maps = new List<InstalledMap>();
        foreach (var name in items)
        {
            maps.Add(
                name switch
                {
                    "apple" => new InstalledMap(MapApp.Apple, "Apple Maps"),
                    "google" => new InstalledMap(MapApp.Google, "Google Maps"),
                    _ => throw new InvalidDataException("Unknown map."),
                }
            );
        }

        return maps;
    }

    public Task ShowMarkerAsync(
        MapApp app,
        double latitude,
        double longitude,
        string title,
        CancellationToken cancellationToken = default)
    {
        Validate(latitude, longitude, title);

        // Apple Maps does not exist on Windows and Linux; the native side only knows Google Maps.
        if (IsDesktop && app != MapApp.Google)
            throw new InvalidOperationException("Apple Maps is not available on this platform.");

        return api.ShowMarkerAsync(
            app == MapApp.Apple ? "apple" : "google",
            latitude,
            longitude,
            title,
            cancellationToken);
    }

    internal static void Validate(double latitude, double longitude, string title)
    {
        // NaN fails every comparison, so finiteness has to be checked explicitly.
        if (!double.IsFinite(latitude) || latitude is < -90 or > 90)
            throw new ArgumentOutOfRangeException(nameof(latitude));
        if (!double.IsFinite(longitude) || longitude is < -180 or > 180)
            throw new ArgumentOutOfRangeException(nameof(longitude));

        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        if (title.Length > 200)
            throw new ArgumentOutOfRangeException(nameof(title));
    }
}
