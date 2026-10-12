namespace DotNative.Cognito;

/// <summary>
/// Cognito <c>identity_provider</c> value for hosted UI.
/// Names match the hosted UI query parameter, such as <c>Google</c> and <c>SignInWithApple</c>.
/// </summary>
public sealed class CognitoProvider
{
    private CognitoProvider(string identityProvider) => IdentityProvider = identityProvider;

    public string IdentityProvider { get; }

    public static CognitoProvider Google { get; } = new("Google");
    public static CognitoProvider Apple { get; } = new("SignInWithApple");
    public static CognitoProvider Facebook { get; } = new("Facebook");
    public static CognitoProvider Amazon { get; } = new("LoginWithAmazon");
    public static CognitoProvider Cognito { get; } = new("COGNITO");

    public static CognitoProvider Custom(string identityProvider)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identityProvider);
        return new(identityProvider);
    }
}
