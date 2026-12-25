# DotNative.NativeDatePicker

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

Operating-system calendar date controls: inline UIDatePicker on iOS, calendar
DatePickerDialog on Android, NSDatePicker on macOS, GTK Calendar on Linux,
and the Windows native date control with its drop-down calendar.

## Usage

```csharp
using DotNative.NativeDatePicker;

builder.Services.AddNativeDatePicker(new DatePickerOptions
{
    MinimumDate = new(1930, 1, 1),
    MaximumDate = DateOnly.FromDateTime(DateTime.Today),
    Title = "Datum rođenja",
    ConfirmText = "Sačuvaj",
    CancelText = "Otkaži",
});

// Inject INativeDatePicker into a component or service.
DateOnly? selected = await picker.ShowAsync(cancellationToken: token);
// Override registration defaults for one dialog with ShowAsync(options, token).
```

Dismissal returns null. Invalid bounds throw before opening a dialog. Dates are
calendar dates, without a time zone. Calls through one service are serialized;
only one dialog per native plugin can be open. Cancellation dismisses the dialog.

This version targets .NET 10 only. Use C# 14 and the
`services.NativeDatePicker` extension property instead of the old method.

## Platforms

Implementations are included for Android (DatePickerDialog), iOS (UIDatePicker),
macOS (NSDatePicker), Linux (GTK Calendar), and Windows (OS date control).
Windows and Linux require runtime verification on their own operating systems.

## Source development

Build the SDK packages from the repository root first.

```sh
dotnet build DotNative.NativeDatePicker.csproj
dotnative plugin run ios --project .
dotnative plugin run android --project .
```

The `example` app opens the real picker. Native sources use the named
`dotnative.nativedatepicker` channel and are included through buildTransitive
when packaged. No generated channel-descriptor files are required.

License: MIT.
