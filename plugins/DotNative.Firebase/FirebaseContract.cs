using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DotNative.Plugins;

namespace DotNative.Firebase;

/// <summary>
/// The wire contract of <c>dotnative.firebase</c>. Method names and argument and result shapes
/// are the original untyped protocol, byte for byte, so natives and managed code of different
/// releases stay compatible. Native sources are generated from this file with
/// <c>dotnative plugin generate --project &lt;this directory&gt;</c>.
/// <para>
/// Every method is asynchronous: each one reaches a Firebase SDK, and several complete later
/// (token, permission prompt, Remote Config fetch). The interface is not named
/// <c>IFirebaseApp</c> because <c>FirebaseApp</c> is a type of the Firebase native SDKs.
/// </para>
/// <para>
/// The notification stream <c>dotnative.firebase.messages</c> is deliberately not part of this
/// contract: a typed stream lives on the channel <c>dotnative.firebase#messages</c>, which an
/// older native would not serve. It stays an untyped <c>EventChannel</c> on both sides.
/// </para>
/// </summary>
[NativeChannel("dotnative.firebase", Version = 1)]
internal interface IFirebaseBridge
{
    /// <summary>Configures the default Firebase app; a no-op when one already exists. All options but <paramref name="bundleId"/> are required (<c>invalid_argument</c> otherwise).</summary>
    Task InitializeAsync(
        string apiKey,
        string applicationId,
        string projectId,
        string messagingSenderId,
        string storageBucket,
        string bundleId,
        CancellationToken cancellationToken = default
    );

    Task LogEventAsync(
        string name,
        IReadOnlyDictionary<string, string> parameters,
        CancellationToken cancellationToken = default
    );

    Task LogAsync(string message, CancellationToken cancellationToken = default);

    Task RecordErrorAsync(string message, CancellationToken cancellationToken = default);

    Task SetCustomKeyAsync(string key, string value, CancellationToken cancellationToken = default);

    /// <summary>The FCM registration token.</summary>
    Task<string> GetTokenAsync(CancellationToken cancellationToken = default);

    /// <summary>"authorized" or "denied".</summary>
    Task<string> RequestNotificationPermissionAsync(CancellationToken cancellationToken = default);

    Task FetchRemoteConfigAsync(CancellationToken cancellationToken = default);

    Task<string> GetRemoteStringAsync(string key, CancellationToken cancellationToken = default);
}
