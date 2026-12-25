# DotNative.DesktopShell (retired)

This prototype is archived. The source remains available for builds pinned to c1cbdee.

- Replace IDesktopShell.ListenAsync with DesktopMenuHost.RunAsync from [DotNative](https://github.com/kantagara/DotNative/pull/41). Define shortcuts on MenuCommand.
- Replace ChoosePathAsync with IFilePicker.PickFilePathAsync or IFilePicker.PickFolderAsync from [DotNative.FilePicker](https://github.com/kantagara/DotNative.FilePicker/pull/2).
- Remove the DesktopShell project reference and AddDesktopShell registration. The framework registers DesktopMenuHost. Register AddFilePicker for local path dialogs.

These changes target RC6. See the linked PRs for availability.
