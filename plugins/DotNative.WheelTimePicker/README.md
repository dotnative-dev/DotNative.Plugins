# DotNative.WheelTimePicker

The default package uses the [shared SDK](https://github.com/dotnative-dev/DotNative.Plugins/blob/main/docs/plugins.md) for MAUI, Avalonia and Uno. DotNative rc.7 apps use a project reference with `-p:UseFrameworkChannels=true`. Platform availability still depends on the native backend.

Shared hosts support the automatic native picker on Android and iOS. The custom wheel, safe-area styling and desktop overlay require the DotNative renderer. Other configurations report PlatformNotSupportedException.

Time selection with the same split as the date wheel. iOS uses `UIDatePicker` in
wheel time mode. Android uses native `NumberPicker` wheels. macOS, Windows and
Linux draw DotNative's shared `WheelPicker` through `IOverlayPresenter`.
`TimePickerRenderer.SharedWheel` forces that shared dialog on every platform.

```csharp
TimeOnly? selected = await picker.ShowAsync(
    new TimePickerOptions
    {
        MinuteInterval = 15,
        Is24Hour = true,
        Locale = "sr-Latn-RS",
        Title = chooseStartTime,
        ConfirmText = save,
        CancelText = cancel,
    },
    token
);
```

`Title`, `ConfirmText` and `CancelText` are the strings the screen already translated.
The plugin does not look up a catalog. A longer title wraps to two lines. `Locale`
selects the culture used for the AM/PM wheel and for the native picker.

`MinuteInterval` is the minute step. It must divide 60, so 1, 2, 3, 4, 5, 6,
10, 12, 15, 20 and 30 are valid. The initial time snaps down onto that step.
Dismissal returns null.

`services.WheelTimePicker` is a C# 14 extension property.
Requires .NET 10 SDK; targets net10.0.

## Desktop

Desktop apps should use DotNative's native time picker. This plugin's shared wheel
dialog on macOS, Windows and Linux is a fallback, and no desktop native code is
generated for it.

## Typed channel contract

The native channel `dotnative.wheeltimepicker` is declared in
`WheelTimePickerContract.cs`. `Platform/iOS/DotNative.WheelTimePicker.Contracts.g.swift`,
`Platform/Android/DotNative.WheelTimePicker.Contracts.g.kt` and `dotnative/contracts.lock` come from
`dotnative plugin generate` and are committed. The wire protocol is unchanged, so
older natives and newer C# retain the same protocol.
