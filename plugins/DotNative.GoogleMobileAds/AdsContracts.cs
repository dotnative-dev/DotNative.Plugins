using DotNative.Plugins;

namespace DotNative.GoogleMobileAds;

/// <summary>
/// The wire contract of <c>dotnative.ads</c> (the legacy window-overlay banner and the single
/// cached app-open ad). Method names and argument shapes are the original untyped protocol.
/// Native sources are generated from this file with <c>dotnative plugin generate</c>.
/// <para>
/// Every method is asynchronous: each one waits for the Google SDK (initialisation, an ad load,
/// full-screen dismissal). All of them take the caller's token, as the public API does;
/// cancelling it completes the managed task and ignores the late native reply.
/// </para>
/// </summary>
[NativeChannel("dotnative.ads", Version = 1)]
internal interface IAdsApi
{
    /// <summary>Starts the SDK. A non-null <paramref name="applicationId"/> must equal the one packaged natively (<c>configuration_mismatch</c> otherwise).</summary>
    Task InitializeAsync(string? applicationId, CancellationToken cancellationToken = default);

    Task LoadAppOpenAsync(string adUnitId, CancellationToken cancellationToken = default);

    /// <summary>Completes when the full-screen ad is dismissed.</summary>
    Task ShowAppOpenAsync(CancellationToken cancellationToken = default);

    /// <summary>Completes when the banner loaded; a failed load removes it again.</summary>
    Task ShowBannerAsync(string adUnitId, CancellationToken cancellationToken = default);

    Task HideBannerAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// The wire contract of <c>dotnative.ads.placements</c> (consent, owned banner slots and
/// app-open handles). The banner platform views (<c>dotnative.ads.banner.N</c>) are not part of
/// the contract: their factories stay hand-written natively.
/// <para>
/// All methods are asynchronous; consent forms, ad loads and full-screen ads complete when the
/// Google SDK says so. Every method that can wait for the SDK takes a token, because the native
/// side acts on cancellation: a cancelled load discards the half-created ad, a cancelled consent
/// flow stops before presenting its form, a cancelled show suppresses the late completion
/// (Google owns the full-screen UI, it cannot be dismissed).
/// <c>DisposeAdAsync</c> has no token on purpose: disposal must always run to completion.
/// </para>
/// </summary>
[NativeChannel("dotnative.ads.placements", Version = 1)]
internal interface IAdsPlacementsApi
{
    Task ConfigureAsync(
        IReadOnlyList<string> testDevices,
        bool underAge,
        CancellationToken cancellationToken = default
    );

    Task<AdConsentStatus> ConsentStatusAsync(CancellationToken cancellationToken = default);

    Task<AdConsentStatus> GatherConsentAsync(CancellationToken cancellationToken = default);

    Task<AdConsentStatus> PrivacyOptionsAsync(CancellationToken cancellationToken = default);

    Task InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>Loads a banner into a native slot and returns the slot index (0 to 15).</summary>
    Task<long> LoadBannerAsync(
        string id,
        string adUnitId,
        CancellationToken cancellationToken = default
    );

    Task LoadAppOpenAsync(
        string id,
        string adUnitId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Completes on dismissal of the full-screen ad.</summary>
    Task ShowAppOpenAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>Releases an ad handle; waits for dismissal when it is showing. Unknown ids succeed.</summary>
    [NativeMethod("dispose")]
    Task DisposeAdAsync(string id);
}
