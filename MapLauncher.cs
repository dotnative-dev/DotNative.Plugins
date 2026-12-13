using System.Diagnostics;
using System.Globalization;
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
        if (IsDesktop)
            return [new(MapApp.Google, "Google Maps")];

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

        if (IsDesktop)
        {
            if (app != MapApp.Google)
                throw new InvalidOperationException(
                    "Apple Maps is not available on this platform.");

            OpenBrowser(MarkerUrl(latitude, longitude));
            return Task.CompletedTask;
        }

        return api.ShowMarkerAsync(
            app == MapApp.Apple ? "apple" : "google",
            latitude,
            longitude,
            title,
            cancellationToken);
    }

    internal static void Validate(double latitude, double longitude, string title)
    {
        if (latitude is < -90 or > 90 || longitude is < -180 or > 180)
            throw new ArgumentOutOfRangeException(nameof(latitude));

        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        if (title.Length > 200)
            throw new ArgumentOutOfRangeException(nameof(title));
    }

    internal static string MarkerUrl(double latitude, double longitude)
    {
        var query = string.Format(
            CultureInfo.InvariantCulture,
            "{0},{1}",
            latitude,
            longitude
        );
        return "https://www.google.com/maps/search/?api=1&query=" + Uri.EscapeDataString(query);
    }

    private static void OpenBrowser(string url)
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
}
