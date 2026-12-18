# DotNative.NativeDatePicker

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
The Linux implementation requires GTK 4. Windows uses the common controls library.

## Source development

Set `DotNativeSourceRoot` in ignored `dotnative.local.props` to a DotNative checkout,
or place this repository next to `dotNative`. Otherwise the package reference is used.

```sh
dotnet build DotNative.NativeDatePicker.csproj
dotnative plugin run ios --project .
dotnative plugin run android --project .
```

The `example` app opens the real picker. Native sources use the named
`dotnative.nativedatepicker` channel and are included through buildTransitive
when packaged. The package includes the generated Swift, Kotlin and C++ bindings.

License: MIT.

## GTK integration test

Run in a graphical Linux session with GTK 4 development files and the
framework checkout path in `DotNativeSourceRoot`. The test opens a dialog,
cancels it, reopens it and accepts a leap day.

```sh
g++ -std=c++20 -I"$DotNativeSourceRoot/native/plugins/cpp" $(pkg-config --cflags gtk4) \
  Platform/Linux/*.cpp tests/gtk.cpp $(pkg-config --libs gtk4) -o /tmp/dotnative-picker-test
/tmp/dotnative-picker-test
```

## Generated native bindings

The C# channel interface defines the wire format. After changing it, run
`dotnative plugin generate --project .` and commit the generated sources
with `dotnative/contracts.lock`. Check freshness with
`dotnative plugin generate --project . --check` and verify the packaged
files with `bash tests/pack.sh`. Run `dotnet restore` in the consuming app
after changing the package reference, then rebuild the native host.
