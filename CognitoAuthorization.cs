using System.Security.Cryptography;
using System.Text;

namespace DotNative.Cognito;

public static class CognitoAuthorization
{
    private const string VerifierAlphabet =
        "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._~";

    public static string CreateState() => Base64Url(RandomNumberGenerator.GetBytes(24));

    public static string CreateCodeVerifier()
    {
        var bytes = RandomNumberGenerator.GetBytes(128);
        var verifier = new char[bytes.Length];
        for (var i = 0; i < bytes.Length; i++)
            verifier[i] = VerifierAlphabet[bytes[i] % VerifierAlphabet.Length];
        return new string(verifier);
    }

    public static string CreateCodeChallenge(string verifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(verifier);
        return Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
    }

    public static Uri CreateAuthorizeUri(
        CognitoHostedUiConfiguration configuration,
        CognitoProvider provider,
        string state,
        string codeChallenge
    )
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(codeChallenge);
        var query = new Dictionary<string, string>
        {
            ["response_type"] = "code",
            ["client_id"] = configuration.ClientId,
            ["redirect_uri"] = configuration.RedirectUri,
            ["identity_provider"] = provider.IdentityProvider,
            ["state"] = state,
            ["scope"] = string.Join(' ', configuration.Scopes),
            ["code_challenge"] = codeChallenge,
            ["code_challenge_method"] = "S256",
        };
        var encoded = string.Join(
            '&',
            query.Select(pair =>
                Uri.EscapeDataString(pair.Key) + "=" + Uri.EscapeDataString(pair.Value)
            )
        );
        return new Uri($"https://{configuration.Host}/oauth2/authorize?{encoded}");
    }

    public static string ReadAuthorizationCode(Uri callback, Uri redirect, string expectedState)
    {
        ArgumentNullException.ThrowIfNull(callback);
        ArgumentNullException.ThrowIfNull(redirect);
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedState);
        if (
            !callback.IsAbsoluteUri || !redirect.IsAbsoluteUri
            || callback.UserInfo.Length != 0 || callback.Fragment.Length != 0
            || redirect.UserInfo.Length != 0 || redirect.Fragment.Length != 0 || redirect.Query.Length != 0
            || callback.Port != redirect.Port
            || !string.Equals(callback.Scheme, redirect.Scheme, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(callback.Host, redirect.Host, StringComparison.OrdinalIgnoreCase)
            || callback.AbsolutePath != redirect.AbsolutePath
        )
            throw new InvalidDataException("Invalid authentication callback.");
        var query = ParseQuery(callback);
        if (!query.TryGetValue("state", out var state) || state != expectedState)
            throw new InvalidDataException("Invalid authentication state.");
        if (query.TryGetValue("error", out var error))
            throw new InvalidOperationException(
                query.GetValueOrDefault("error_description") ?? error
            );
        if (!query.TryGetValue("code", out var code) || code.Length == 0)
            throw new InvalidDataException("Missing authentication code.");
        return code;
    }

    private static Dictionary<string, string> ParseQuery(Uri uri)
    {
        var query = new Dictionary<string, string>(StringComparer.Ordinal);
        var text = uri.Query;
        if (text.Length <= 1)
            return query;
        foreach (var part in text[1..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var split = part.IndexOf('=');
            if (split <= 0) throw new InvalidDataException("Invalid authentication query.");
            var key = Uri.UnescapeDataString(part[..split].Replace("+", " ", StringComparison.Ordinal));
            var value = Uri.UnescapeDataString(part[(split + 1)..].Replace("+", " ", StringComparison.Ordinal));
            if (!query.TryAdd(key, value)) throw new InvalidDataException("Duplicate authentication query field.");
        }
        return query;
    }

    private static string Base64Url(byte[] value) =>
        Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
