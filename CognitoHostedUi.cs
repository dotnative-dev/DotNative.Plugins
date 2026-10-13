using System.Text.Json;
using System.Text.Json.Serialization;
using DotNative.Plugins;

namespace DotNative.Cognito;

public sealed class CognitoHostedUi(IPlatformChannels channels, CognitoHostedUiConfiguration configuration)
    : ICognitoHostedUi
{
    private const string Channel = "dotnative.cognito";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    public async Task<CognitoTokens> SignInAsync(
        CognitoProvider provider,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(provider);
        var state = CognitoAuthorization.CreateState();
        var verifier = CognitoAuthorization.CreateCodeVerifier();
        var authorize = CognitoAuthorization.CreateAuthorizeUri(
            configuration,
            provider,
            state,
            CognitoAuthorization.CreateCodeChallenge(verifier)
        );
        var redirect = new Uri(configuration.RedirectUri);
        var operationId = Guid.NewGuid().ToString("N");
        object? result;
        try
        {
        result = await channels
            .Get(Channel)
            .InvokeAsync(
                "signIn",
                new Dictionary<string, object?>
                {
                    ["operationId"] = operationId,
                    ["url"] = authorize.AbsoluteUri,
                    ["host"] = configuration.Host,
                    ["scheme"] = redirect.Scheme,
                    ["private"] = configuration.PreferPrivateSession,
                },
                cancellationToken
            );
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            try { await channels.Get(Channel).InvokeAsync("cancel", new Dictionary<string, object?> { ["operationId"] = operationId }, cleanup.Token); }
            catch { /* Cancellation remains the result even if the native host has already gone away. */ }
            throw;
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (result is not string callback || !Uri.TryCreate(callback, UriKind.Absolute, out var callbackUri))
            throw new InvalidDataException("Invalid authentication callback.");
        var code = CognitoAuthorization.ReadAuthorizationCode(callbackUri, redirect, state);
        using var response = await Http.PostAsync(
            $"https://{configuration.Host}/oauth2/token",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = "authorization_code",
                    ["client_id"] = configuration.ClientId,
                    ["code"] = code,
                    ["redirect_uri"] = configuration.RedirectUri,
                    ["code_verifier"] = verifier,
                }
            ),
            cancellationToken
        );
        response.EnsureSuccessStatusCode();
        var tokens = await JsonSerializer.DeserializeAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken),
            CognitoJson.Default.TokenResponse,
            cancellationToken
        );
        if (
            tokens?.AccessToken is not { Length: > 0 } access
            || tokens.RefreshToken is not { Length: > 0 } refresh
            || tokens.IdToken is not { Length: > 0 } id
            || tokens.ExpiresIn <= 0
        )
            throw new InvalidDataException("Invalid authentication tokens.");
        return new CognitoTokens(access, refresh, tokens.ExpiresIn, id);
    }
}

internal sealed record TokenResponse(
    [property: JsonPropertyName("access_token")] string? AccessToken,
    [property: JsonPropertyName("refresh_token")] string? RefreshToken,
    [property: JsonPropertyName("expires_in")] int ExpiresIn,
    [property: JsonPropertyName("id_token")] string? IdToken
);

[JsonSerializable(typeof(TokenResponse))]
internal partial class CognitoJson : JsonSerializerContext;
