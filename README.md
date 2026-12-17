# DotNative.DesktopShell

Native application menus and project path dialogs for DotNative desktop apps.
The current native backend is AppKit. Check `IDesktopShell.Supported` before using it.
Other hosts can keep a portable command bar and path field.

Reference the project and import `buildTransitive/DotNative.DesktopShell.targets` for source builds.
Call `builder.Services.AddDesktopShell()` and inject `IDesktopShell`.

```csharp
var folder = await shell.ChoosePathAsync("Choose", foldersOnly: true);
var project = await shell.ChoosePathAsync("Open Project");
```

Both calls return a local path or null on dismissal. The second accepts files and folders.
The application validates the selected type. No persistent sandbox grant is created.
Use FilePicker for scoped streams and multiple selection.

Call `ListenAsync` once per application session. Pass a sequence of ShellCommand records,
a UI command handler and the session cancellation token. IDs must be unique. The empty
group targets the application menu. The Edit group includes system clipboard actions.
Roles undo and redo yield to focused native text. The layout role skips shortcuts
while typing. The host must supply a main menu and an active desktop window.
