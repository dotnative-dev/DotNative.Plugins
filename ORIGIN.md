# Source origin

This package is an independently authored MIT-licensed DotNative implementation.
It follows the Cognito hosted UI authorization-code contract: PKCE (RFC 7636),
the `/oauth2/authorize` endpoint, and the `/oauth2/token` exchange. The browser
session uses DotNative channels. iOS presents `ASWebAuthenticationSession`.
Android opens the system browser and returns through `CognitoRedirectActivity`.

No Amplify source is copied into this repository.
