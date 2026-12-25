using Amazon;
using Amazon.CognitoIdentity;
using Amazon.Runtime;
using Amazon.Runtime.Internal;
using Amazon.Runtime.Internal.Auth;
using Amazon.Runtime.Internal.Util;
using System.Security.Cryptography;

namespace DotNative.Cognito;

/// <summary>Signs API Gateway requests with short-lived Cognito Identity credentials.
/// The endpoint origin is fixed by the host; no access keys are accepted from app configuration.</summary>
public sealed class CognitoExecuteApiSigner(Uri endpoint, string region, string identityPoolId,
    string userPoolIssuer, Func<CancellationToken, Task<string>> idToken)
{
    public async Task SignAsync(HttpRequestMessage request, CancellationToken token = default)
    {
        ValidateOrigin(request, endpoint);
        token.ThrowIfCancellationRequested();
        using var credentials = new CognitoAWSCredentials(identityPoolId, RegionEndpoint.GetBySystemName(region));
        credentials.AddLogin(userPoolIssuer, await idToken(token));
        var temporary = await credentials.GetCredentialsAsync().WaitAsync(token);
        await SignWithCredentialsAsync(request, endpoint, region, temporary, token);
    }

    internal static async Task SignWithCredentialsAsync(HttpRequestMessage request, Uri endpoint,
        string region, ImmutableCredentials temporary, CancellationToken token)
    {
        ValidateOrigin(request, endpoint);
        if (string.IsNullOrWhiteSpace(temporary.Token))
            throw new InvalidOperationException("Temporary session credentials are required.");
        var uri = request.RequestUri!;
        // This version deliberately accepts query-free REST operations only; never silently drop a query.
        if (uri.Query.Length != 0) throw new NotSupportedException("Query signing is not supported by this version.");
        var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(token);
        token.ThrowIfCancellationRequested();
        var aws = new DefaultRequest(new SigningRequest(), "execute-api")
        {
            Endpoint = new Uri(uri.GetLeftPart(UriPartial.Authority)),
            ResourcePath = uri.AbsolutePath,
            HttpMethod = request.Method.Method,
            Content = body,
            AuthenticationRegion = region,
            OverrideSigningServiceName = "execute-api",
        };
        if (request.Content?.Headers.ContentType is { } contentType)
            aws.Headers["content-type"] = contentType.ToString();
        aws.Headers["x-amz-security-token"] = temporary.Token;
        aws.Headers["x-amz-content-sha256"] = Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant();
        var config = new AmazonCognitoIdentityConfig { AuthenticationRegion = region, AuthenticationServiceName = "execute-api" };
        var signature = new AWS4Signer().SignRequest(aws, config, new RequestMetrics(), temporary.AccessKey, temporary.SecretKey);
        token.ThrowIfCancellationRequested();
        request.Headers.Authorization = null;
        foreach (var pair in aws.Headers.Where(x => !x.Key.Equals("content-type", StringComparison.OrdinalIgnoreCase) && !x.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase)))
        {
            request.Headers.Remove(pair.Key);
            request.Headers.TryAddWithoutValidation(pair.Key, pair.Value);
        }
        request.Headers.TryAddWithoutValidation("Authorization", signature.ForAuthorizationHeader);
    }

    private sealed class SigningRequest : AmazonWebServiceRequest;

    private static void ValidateOrigin(HttpRequestMessage request, Uri endpoint)
    {
        if (!endpoint.IsAbsoluteUri || endpoint.Scheme != "https" || endpoint.UserInfo.Length != 0
            || request.RequestUri is not { IsAbsoluteUri: true } uri || uri.Scheme != "https"
            || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0
            || uri.GetLeftPart(UriPartial.Authority) != endpoint.GetLeftPart(UriPartial.Authority))
            throw new ArgumentException("The request must target the configured HTTPS API origin.");
    }
}
