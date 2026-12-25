# DotNative.VideoPlayer

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

Open a native video player with system playback controls:

```csharp
builder.Services.AddVideoPlayer();
await services.VideoPlayer.OpenAsync(new Uri("https://example.com/movie.mp4"));
```

Android and iOS open the player as a top-level native surface. The renderer does
not yet support inline native views. Supported source schemes are file, HTTP
and HTTPS. This first release has no playlist, subtitles, playback events,
background audio or Windows/macOS/Linux backend. Remote URLs require network
access; iOS app transport security rules still apply.

## Service access

Import `DotNative.VideoPlayer` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.VideoPlayer;

var plugin = services.VideoPlayer;
```

The getter calls `GetRequiredService<IVideoPlayer>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddVideoPlayer(...)` before building the provider.

This version targets .NET 10 only. Use the .NET 10 SDK and C# 14.
When upgrading from .NET 9, replace the service method call with the
extension property shown above. Run `dotnet pack -c Release` to verify the build.
