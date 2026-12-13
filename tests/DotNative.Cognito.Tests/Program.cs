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

foreach (var invalid in new[] {
    "myapp://oauth:999/?state=state-1&code=c",
    "myapp://user@oauth/?state=state-1&code=c",
    "myapp://oauth/?state=state-1&code=c#fragment",
    "myapp://oauth/?state=wrong&state=state-1&code=c",
    "myapp://oauth/?state=state-1&code=c&code=d",
    "myapp://oauth/?state=state-1&code=c&%73tate=state-1",
    "myapp://oauth/?state=state-1&code=c&error=x&error=y",
    "myapp://other/?state=state-1&code=c",
    "myapp://oauth/other?state=state-1&code=c"
}) Expect<InvalidDataException>(() => CognitoAuthorization.ReadAuthorizationCode(new Uri(invalid), redirect, "state-1"));
using (var request = new HttpRequestMessage(HttpMethod.Post, "https://fixture.execute-api.us-east-1.amazonaws.com/test/create"))
{
    request.Content = new StringContent("{\"value\":1}", System.Text.Encoding.UTF8, "application/json");
    var endpoint = new Uri("https://fixture.execute-api.us-east-1.amazonaws.com/test/");
    await CognitoExecuteApiSigner.SignWithCredentialsAsync(request, endpoint, "us-east-1",
        new Amazon.Runtime.ImmutableCredentials("TESTACCESS", "test-secret", "test-session"), default);
    if (!request.Headers.GetValues("Authorization").Single().StartsWith("AWS4-HMAC-SHA256 ")
        || !request.Headers.GetValues("Authorization").Single().Contains("/us-east-1/execute-api/aws4_request")
        || request.Headers.GetValues("x-amz-security-token").Single() != "test-session"
        || request.Headers.GetValues("x-amz-content-sha256").Single() !=
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(await request.Content.ReadAsByteArrayAsync())).ToLowerInvariant())
        throw new Exception("Payload/session token signing contract failed.");
    request.RequestUri = new Uri("https://other.example/test");
    try { await CognitoExecuteApiSigner.SignWithCredentialsAsync(request, endpoint, "us-east-1",
        new Amazon.Runtime.ImmutableCredentials("TESTACCESS", "test-secret", "test-session"), default); throw new Exception("Origin accepted"); }
    catch (ArgumentException) { }
}
foreach (var loopback in new[] { "http://127.0.0.1:53682/oauth", "http://localhost:53682/", "http://[::1]:53682/cb" })
{
    var desktop = new CognitoHostedUiConfiguration("example.auth.us-east-1.amazoncognito.com", "client", loopback);
    var desktopRedirect = new Uri(desktop.RedirectUri);
    CognitoAuthorization.ReadAuthorizationCode(
        new Uri(loopback.TrimEnd('/') + (loopback.EndsWith('/') ? "/" : "") + "?code=c&state=s"), desktopRedirect, "s");
}
foreach (var rejected in new[] { "http://127.0.0.1/oauth", "http://example.com:8080/oauth", "https://127.0.0.1:8443/oauth",
    "http://127.0.0.1:53682/oauth?x=1", "http://user@127.0.0.1:53682/oauth", "http://127.0.0.1:53682/oauth#f", "http://[::2]:53682/oauth" })
    Expect<ArgumentException>(() => new CognitoHostedUiConfiguration("example.auth.us-east-1.amazoncognito.com", "client", rejected));
HostedUiWireTests.Run();
Console.WriteLine("PASS hosted UI wire contract (untyped-compatible requests, cancellation, errors)");
Console.WriteLine("PASS hosted UI callback hardening and AWS SDK execute-api payload/session signing");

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
