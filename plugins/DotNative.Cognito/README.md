# DotNative.Cognito

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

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
| macOS | `ASWebAuthenticationSession` (custom-scheme redirect URI) |
| Android | System browser, callback delivered to `CognitoRedirectActivity` |
| Windows | Default browser (`ShellExecute`); loopback redirect, see below |
| Linux | Default browser (`xdg-open`); loopback redirect, see below |

The channel is a typed contract (`CognitoHostedUiContract.cs`, channel `dotnative.cognito` v1) and the native protocol sources `Platform/*/DotNative.Cognito.Contracts.g.*` are generated with `dotnative plugin generate`.

### Windows and Linux

Desktop has no custom-scheme browser session. Use a loopback redirect URI with a fixed port and register exactly that URL as a callback URL of the Cognito app client (Cognito does not accept a wildcard port):

```csharp
new CognitoHostedUiConfiguration(host, clientId, "http://127.0.0.1:53682/oauth")
```

`127.0.0.1`, `localhost` and `[::1]` are accepted, with an explicit port and no query. The plugin listens on that address while the browser is open, answers the one request to the path with a "you can close this window" page, and hands the callback URL to managed code, which checks state and code as on every platform. `PreferPrivateSession` has no effect there (the default browser decides). A sign-in left open stops after ten minutes with `authentication_cancelled`; a busy port fails with `authentication_failed`. Linux needs `xdg-open`.

On macOS and iOS keep a custom-scheme redirect URI; choose the redirect URI per platform in the application.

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

Build locally: `dotnet build -c Release`.

API Gateway IAM requests can use `CognitoExecuteApiSigner`. Supply the fixed HTTPS API endpoint, AWS region, Cognito Identity pool ID, user-pool issuer and an ID-token callback. `SignAsync` exchanges the token for temporary credentials and signs the final JSON body through the AWS SDK; static access keys are never stored in app configuration. This version supports query-free requests and rejects other origins.
