# DotNative.Cognito

Cognito hosted UI sign-in for DotNative apps. The package builds the authorize URL, keeps the PKCE verifier, opens the browser, and exchanges the authorization code at `/oauth2/token`. The application stores the returned tokens.

`host` and the callback scheme are arguments. The package does not embed an application domain or URL scheme.

```csharp
builder.Services.AddCognitoHostedUi(
    new CognitoHostedUiConfiguration(
        "your-domain.auth.us-east-1.amazoncognito.com",
        clientId,
        "myapp://oauth/"
    )
);

var tokens = await services.GetRequiredService<ICognitoHostedUi>()
    .SignInAsync(CognitoProvider.Google, cancellationToken);
```

`SignInAsync` returns access, refresh and id tokens. A dismissed browser throws `PluginException` with code `authentication_cancelled`. A second sign-in while one is open uses `authentication_busy`.

| Platform | Browser session |
| --- | --- |
| iOS | `ASWebAuthenticationSession` |
| Android | System browser, callback delivered to `CognitoRedirectActivity` |

Register the callback scheme in the app. iOS `Info.plist`:

```xml
<key>CFBundleURLTypes</key>
<array>
  <dict>
    <key>CFBundleURLSchemes</key>
    <array><string>myapp</string></array>
  </dict>
</array>
```

Android manifest, with the same scheme, host and path as the redirect URI:

```xml
<activity
  android:name="com.dotnative.plugins.CognitoRedirectActivity"
  android:exported="true"
  android:launchMode="singleTask"
  android:theme="@android:style/Theme.Translucent.NoTitleBar">
  <intent-filter>
    <action android:name="android.intent.action.VIEW" />
    <category android:name="android.intent.category.DEFAULT" />
    <category android:name="android.intent.category.BROWSABLE" />
    <data android:scheme="myapp" android:host="oauth" android:path="/" />
  </intent-filter>
</activity>
```

Build locally: `dotnet build -p:DotNativeSourceRoot=../dotNative`.

API Gateway IAM requests can use `CognitoExecuteApiSigner`. Supply the fixed HTTPS API endpoint, AWS region, Cognito Identity pool ID, user-pool issuer and an ID-token callback. `SignAsync` exchanges the token for temporary credentials and signs the final JSON body through the AWS SDK; static access keys are never stored in app configuration. This version supports query-free requests and rejects other origins.
