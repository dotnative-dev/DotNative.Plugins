namespace DotNative.Cognito;

/// <summary>
/// Hosted UI settings. <paramref name="host"/> is the Cognito domain without a scheme.
/// <paramref name="redirectUri"/> is the custom-scheme callback, for example <c>myapp://oauth/</c>.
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
            || redirect.Scheme is "http" or "https"
        )
            throw new ArgumentException(
                "Redirect URI must be absolute and use a custom scheme.",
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
}
