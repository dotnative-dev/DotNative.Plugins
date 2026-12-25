# DotNative.ImagePicker

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

Selects an existing raster image through DotNative.FilePicker and exposes a
bounded native read stream.

```csharp
builder.Services.AddImagePicker();
await using var image = await services.ImagePicker
    .PickImageAsync(cancellationToken);
if (image is not null)
{
    await using var stream = await image.OpenReadAsync(cancellationToken);
}
```

This release supports existing images on every platform where the referenced
DotNative.FilePicker implementation is installed. It checks the file extension
after selection, so the system picker may display non-image files; those are
rejected with `InvalidDataException`. Camera capture, video, native image-type
filters, multiple selection, and image metadata are not implemented. The package
is an independently authored MIT implementation.

## Service access

Import `DotNative.ImagePicker` to access the plugin through `IServiceProvider`:

```csharp
using DotNative.ImagePicker;

var plugin = services.ImagePicker;
```

The getter calls `GetRequiredService<IImagePicker>()` on every access, preserving
DI lifetimes and the usual missing-registration error. Register the plugin with
`AddImagePicker(...)` before building the provider.

Requires .NET 10 SDK; targets `net10.0` (C# 14 or later).
