namespace DotNative.Cognito;

public interface ICognitoHostedUi
{
    /// <summary>
    /// Opens the hosted UI and returns the tokens from the authorization-code exchange.
    /// A cancelled browser session throws <see cref="DotNative.Plugins.PluginException"/>
    /// with code <c>authentication_cancelled</c>.
    /// </summary>
    Task<CognitoTokens> SignInAsync(
        CognitoProvider provider,
        CancellationToken cancellationToken = default
    );
}
