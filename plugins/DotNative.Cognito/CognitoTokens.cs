namespace DotNative.Cognito;

public sealed record CognitoTokens(
    string AccessToken,
    string RefreshToken,
    int ExpiresIn,
    string IdToken
);
