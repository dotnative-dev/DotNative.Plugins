using DotNative.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DotNative.GoogleMobileAds;

public sealed record AdConsentStatus(bool CanRequestAds, bool PrivacyOptionsRequired);

public sealed record AdsRequestConfiguration(
    IReadOnlyList<string>? TestDeviceIds = null,
    bool TagForUnderAgeOfConsent = false
);

public interface IAdConsent
{
    Task<AdConsentStatus> GatherAsync(CancellationToken cancellationToken = default);
    Task<AdConsentStatus> GetStatusAsync(CancellationToken cancellationToken = default);
    Task<AdConsentStatus> ShowPrivacyOptionsAsync(CancellationToken cancellationToken = default);
}

public interface IPlacementMobileAds
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
    Task ConfigureAsync(
        AdsRequestConfiguration configuration,
        CancellationToken cancellationToken = default
    );
    Task<IBannerAd> LoadBannerAsync(string adUnitId, CancellationToken cancellationToken = default);
    Task<IAppOpenAd> LoadAppOpenAdAsync(
        string adUnitId,
        CancellationToken cancellationToken = default
    );
}

public interface IBannerAd : IAsyncDisposable
{
#if !SHARED_PLUGIN_SDK
    Element View { get; }
#endif
}

public interface IAppOpenAd : IAsyncDisposable
{
    DateTimeOffset LoadedAt { get; }

    /// <summary>Completes on dismissal. The SDK owns fullscreen dismissal; DisposeAsync waits for it.
    /// Cancellation cannot forcibly close a Google fullscreen ad.</summary>
    Task ShowAsync(CancellationToken cancellationToken = default);
}

public static class PlacementAdsServices
{
    public static IServiceCollection AddPlacementMobileAds(this IServiceCollection services)
    {
        services.TryAddSingleton<PlacementMobileAds>();
        services.TryAddSingleton<IPlacementMobileAds>(sp =>
            sp.GetRequiredService<PlacementMobileAds>()
        );
        services.TryAddSingleton<IAdConsent>(sp => sp.GetRequiredService<PlacementMobileAds>());
        return services;
    }
}

public sealed class PlacementMobileAds : IPlacementMobileAds, IAdConsent
{
    private readonly IAdsPlacementsApi api;
    private readonly PresentationTarget target;

    public PlacementMobileAds(IPlatformChannels channels, PresentationTarget target)
        : this(new AdsPlacementsApiClient(channels), target) { }

    internal PlacementMobileAds(IAdsPlacementsApi api, PresentationTarget target) =>
        (this.api, this.target) = (api, target);

    private void RequireMobile()
    {
        if (target.Platform is not (NativePlatform.Android or NativePlatform.IOS))
            throw new PlatformNotSupportedException(
                "Google Mobile Ads placements require Android or iOS."
            );
    }

    public Task ConfigureAsync(
        AdsRequestConfiguration configuration,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var ids = configuration.TestDeviceIds ?? [];
        if (
            ids.Count > 100
            || ids.Any(id =>
                string.IsNullOrWhiteSpace(id) || id.Length > 128 || id.Any(char.IsControl)
            )
        )
            throw new ArgumentException("Invalid test device identifiers.");
        RequireMobile();
        return api.ConfigureAsync(ids, configuration.TagForUnderAgeOfConsent, cancellationToken);
    }

    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        RequireMobile();
        return api.InitializeAsync(cancellationToken);
    }

    // Async on purpose: an unsupported platform is a faulted task, as it always was.
    public async Task<AdConsentStatus> GatherAsync(CancellationToken cancellationToken = default)
    {
        RequireMobile();
        return await api.GatherConsentAsync(cancellationToken);
    }

    public async Task<AdConsentStatus> GetStatusAsync(
        CancellationToken cancellationToken = default
    )
    {
        RequireMobile();
        return await api.ConsentStatusAsync(cancellationToken);
    }

    public async Task<AdConsentStatus> ShowPrivacyOptionsAsync(
        CancellationToken cancellationToken = default
    )
    {
        RequireMobile();
        return await api.PrivacyOptionsAsync(cancellationToken);
    }

#if !SHARED_PLUGIN_SDK
    public async Task<IBannerAd> LoadBannerAsync(
        string adUnitId,
        CancellationToken cancellationToken = default
    )
    {
        ValidateUnit(adUnitId);
        RequireMobile();
        var id = Guid.NewGuid().ToString("N");
        long rawSlot;
        try
        {
            rawSlot = await api.LoadBannerAsync(id, adUnitId, cancellationToken);
        }
        catch (NativeChannelException error) when (error.Code == "invalid_data")
        {
            // The native side created the banner but its reply is not a slot: release it.
            await api.DisposeAdAsync(id);
            throw new InvalidDataException("Invalid banner slot.");
        }
        if (rawSlot is < 0 or >= 16)
        {
            await api.DisposeAdAsync(id);
            throw new InvalidDataException("Invalid banner slot.");
        }
        var banner = new Banner(api, id, (int)rawSlot);
        if (cancellationToken.IsCancellationRequested)
        {
            await banner.DisposeAsync();
            cancellationToken.ThrowIfCancellationRequested();
        }
        return banner;
    }

#else
    public Task<IBannerAd> LoadBannerAsync(string adUnitId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        throw new PlatformNotSupportedException("Embedded banner views require the DotNative renderer. Use the native banner service.");
    }

#endif
    public async Task<IAppOpenAd> LoadAppOpenAdAsync(
        string adUnitId,
        CancellationToken cancellationToken = default
    )
    {
        ValidateUnit(adUnitId);
        RequireMobile();
        var id = Guid.NewGuid().ToString("N");
        await api.LoadAppOpenAsync(id, adUnitId, cancellationToken);
        var ad = new AppOpen(api, id);
        if (cancellationToken.IsCancellationRequested)
        {
            await ad.DisposeAsync();
            cancellationToken.ThrowIfCancellationRequested();
        }
        return ad;
    }

    public static void ValidateUnit(string id)
    {
        if (
            string.IsNullOrWhiteSpace(id)
            || !System.Text.RegularExpressions.Regex.IsMatch(
                id,
                @"^ca-app-pub-[0-9]{16}/[0-9]{10}$"
            )
        )
            throw new ArgumentException("A valid AdMob ad unit ID is required.");
    }

    private abstract class Lease(IAdsPlacementsApi api, string id) : IAsyncDisposable
    {
        protected IAdsPlacementsApi Api { get; } = api;
        protected string Id { get; } = id;
        protected bool Disposed { get; private set; }
        private Task? disposal;

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            if (disposal is null || disposal.IsFaulted || disposal.IsCanceled)
                disposal = Api.DisposeAdAsync(Id);
            return new(disposal);
        }
    }

#if !SHARED_PLUGIN_SDK
    private sealed class Banner(IAdsPlacementsApi api, string id, int slot)
        : Lease(api, id),
            IBannerAd
    {
        public Element View
        {
            get
            {
                ObjectDisposedException.ThrowIf(Disposed, this);
                return new PlatformView("dotnative.ads.banner." + slot).Width(320).Height(100);
            }
        }
    }

#endif
    private sealed class AppOpen(IAdsPlacementsApi api, string id) : Lease(api, id), IAppOpenAd
    {
        private int shown;
        public DateTimeOffset LoadedAt { get; } = DateTimeOffset.UtcNow;

        public async Task ShowAsync(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(Disposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            if (DateTimeOffset.UtcNow - LoadedAt >= TimeSpan.FromHours(4))
            {
                await DisposeAsync();
                throw new InvalidOperationException("App-open ad expired.");
            }
            if (Interlocked.Exchange(ref shown, 1) != 0)
                throw new InvalidOperationException("An app-open ad can only be shown once.");
            try
            {
                await Api.ShowAppOpenAsync(Id, cancellationToken);
            }
            finally
            {
                await DisposeAsync();
            }
        }
    }
}
