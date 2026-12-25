namespace DotNative.Cognito;

/// <summary>
/// Hosted UI settings. <paramref name="host"/> is the Cognito domain without a scheme.
/// <paramref name="redirectUri"/> is the custom-scheme callback, for example <c>myapp://oauth/</c>.
/// Windows and Linux have no custom-scheme browser session: use a loopback callback with a fixed port,
/// for example <c>http://127.0.0.1:53682/oauth</c> (<c>127.0.0.1</c>, <c>localhost</c> or <c>[::1]</c>),
/// and register the same URL on the Cognito app client.
/// </summary>
public sealed class CognitoHostedUiConfiguration
{
    public static readonly IReadOnlyList<string> DefaultScopes =
    [
        "phone",
        "email",
        "openid",
        "profile",
        "aws.cognito.signin.user.admin",
    ];

    public CognitoHostedUiConfiguration(
        string host,
        string clientId,
        string redirectUri,
        IReadOnlyList<string>? scopes = null,
        bool preferPrivateSession = false
    )
    {
        if (
            string.IsNullOrWhiteSpace(host)
            || host.Contains("://", StringComparison.Ordinal)
            || host.Contains('/')
            || Uri.CheckHostName(host) == UriHostNameType.Unknown
        )
            throw new ArgumentException(
                "Host must be a DNS name or IP address, without a scheme.",
                nameof(host)
            );
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        if (
            !Uri.TryCreate(redirectUri, UriKind.Absolute, out var redirect)
            || (redirect.Scheme is "http" or "https" && !IsLoopbackRedirect(redirect))
        )
            throw new ArgumentException(
                "Redirect URI must be absolute and use a custom scheme, or be an http loopback address with an explicit port.",
                nameof(redirectUri)
            );
        var selected = scopes ?? DefaultScopes;
        if (selected.Count == 0 || selected.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Scopes must be a non-empty list.", nameof(scopes));
        Host = host;
        ClientId = clientId;
        RedirectUri = redirectUri;
        Scopes = selected;
        PreferPrivateSession = preferPrivateSession;
    }

    public string Host { get; }
    public string ClientId { get; }
    public string RedirectUri { get; }
    public IReadOnlyList<string> Scopes { get; }
    public bool PreferPrivateSession { get; }

    /// <summary>
    /// The desktop callback: plain http to a loopback host with an explicit port (the port is part of the
    /// URL registered on the app client) and no user info, query or fragment.
    /// </summary>
    private static bool IsLoopbackRedirect(Uri redirect) =>
        redirect.Scheme == "http"
        && redirect.Host is "127.0.0.1" or "localhost" or "[::1]"
        && !redirect.IsDefaultPort
        && redirect.UserInfo.Length == 0
        && redirect.Query.Length == 0
        && redirect.Fragment.Length == 0;
}
