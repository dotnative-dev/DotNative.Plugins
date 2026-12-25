using DotNative.Plugins;

namespace DotNative.Cognito;

/// <summary>
/// The wire contract of <c>dotnative.cognito</c>. Method names and argument and result shapes are the
/// original untyped protocol, byte for byte, so natives and managed code of different releases stay
/// compatible. Native sources are generated from this file with <c>dotnative plugin generate</c>.
/// <para>
/// Both methods are asynchronous: <see cref="SignInAsync"/> completes only when the user finishes or
/// dismisses the browser session. The callback URL comes back as the result and managed code validates
/// it (state, redirect, code), the native side never parses it.
/// </para>
/// <para>
/// Cancelling the token of <see cref="SignInAsync"/> completes the managed task as cancelled at once;
/// the caller then sends the operation-scoped <see cref="CancelAsync"/> so that the browser session of
/// that operation is dismissed. Native code treats both signals as the same cancellation.
/// </para>
/// </summary>
[NativeChannel("dotnative.cognito", Version = 1)]
internal interface ICognitoHostedUiApi
{
    /// <summary>
    /// Opens the browser session for <paramref name="url"/> and returns the callback URL that uses
    /// <paramref name="scheme"/>. Fails with <c>authentication_cancelled</c> when the user dismisses
    /// the session, <c>authentication_busy</c> when another sign-in is open and
    /// <c>invalid_authentication_url</c> when the URL, host or scheme are not acceptable.
    /// </summary>
    Task<string> SignInAsync(
        string operationId,
        string url,
        string host,
        string scheme,
        [NativeName("private")] bool preferPrivate = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>Dismisses the browser session of <paramref name="operationId"/>; a no-op for any other operation.</summary>
    Task CancelAsync(string operationId);
}
