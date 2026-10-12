using DotNative.Cognito;

var configuration = new CognitoHostedUiConfiguration(
    "example.auth.us-east-1.amazoncognito.com",
    "client",
    "myapp://oauth/"
);
const string verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
var challenge = CognitoAuthorization.CreateCodeChallenge(verifier);
if (challenge != "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM")
    throw new InvalidOperationException($"Unexpected challenge {challenge}");

var authorize = CognitoAuthorization.CreateAuthorizeUri(
    configuration,
    CognitoProvider.Apple,
    "state-1",
    challenge
);
var query = authorize
    .Query.TrimStart('?')
    .Split('&')
    .Select(part => part.Split('=', 2))
    .ToDictionary(part => Uri.UnescapeDataString(part[0]), part => Uri.UnescapeDataString(part[1]));
if (authorize.Host != configuration.Host || authorize.AbsolutePath != "/oauth2/authorize")
    throw new InvalidOperationException(authorize.ToString());
if (
    query["identity_provider"] != "SignInWithApple"
    || query["code_challenge_method"] != "S256"
    || query["code_challenge"] != challenge
    || query["redirect_uri"] != configuration.RedirectUri
    || query["client_id"] != "client"
    || query["state"] != "state-1"
)
    throw new InvalidOperationException("Authorize URL is missing hosted UI parameters.");

var redirect = new Uri(configuration.RedirectUri);
var code = CognitoAuthorization.ReadAuthorizationCode(
    new Uri("myapp://oauth/?code=abc&state=state-1"),
    redirect,
    "state-1"
);
if (code != "abc")
    throw new InvalidOperationException("Authorization code was not read.");
Expect<InvalidDataException>(() =>
    CognitoAuthorization.ReadAuthorizationCode(
        new Uri("myapp://oauth/?code=abc&state=other"),
        redirect,
        "state-1"
    )
);
Expect<InvalidOperationException>(() =>
    CognitoAuthorization.ReadAuthorizationCode(
        new Uri("myapp://oauth/?error=access_denied&error_description=no&state=state-1"),
        redirect,
        "state-1"
    )
);
if (CognitoAuthorization.CreateCodeVerifier().Length != 128)
    throw new InvalidOperationException("Verifier length drifted from the hosted UI flow.");

Console.WriteLine("PASS hosted UI authorize URL, PKCE and callback");

static void Expect<T>(Action action)
    where T : Exception
{
    try
    {
        action();
    }
    catch (T)
    {
        return;
    }
    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}
