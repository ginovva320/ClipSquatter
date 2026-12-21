# ClipSquatter

Windows tray app that watches folders and converts new videos into small shareable MP4s with a bundled
HandBrakeCLI. Distributed to friends via an Inno Setup installer published on GitHub Releases.

## Product principles

- **Minimal and automatic.** Users pick watch folders and an output folder, and that's all. Everything else has a
  sensible default. Extra knobs go under Settings → Advanced, and only if they're cheap. Anything deeper is out
  of scope ("power users can use HandBrake").
- **Never touch originals.** Outputs go to the output folder as `name.mp4`, or `name (2).mp4` on a collision.
- **Runs in the background.** Closing the main window hides it to the tray. Only "Quit" exits.

## Layout

```
src/
  Program.cs          entry point, single-instance mutex; a second launch signals the first to show its window
  App.xaml(.cs)       WPF app, Fluent theme (ThemeMode="System"), shared styles, migration from old name
  AppController.cs    the hub: tray icon (WinForms NotifyIcon), watcher, converter, history, windows, notifications
  Converter.cs        queue + HandBrakeCLI runner (probe duration, pick preset, encode, GPU fallback, progress/ETA)
  FolderWatcher.cs    FileSystemWatcher per folder (per-folder subfolder option); PathUtil helpers
  Presets.cs          HandBrake "Social" presets and the Auto picker (by clip length)
  AppSettings.cs      settings.json (+ WatchFolder with a converter that also reads the old plain-string format)
  History.cs          history.json (newest first, capped at 200)
  ViewModels.cs       MainViewModel / QueueItem / HistoryItem (hand-rolled INotifyPropertyChanged, no MVVM lib)
  MainWindow.xaml     activity window: Converting now / Up next / Converted
  SettingsWindow.xaml settings dialog (also the first-run setup)
  AppIcons.cs         tray icons drawn at runtime (blue idle, amber busy, gray paused)
  Native.cs           job object (kills HandBrake if the app dies), start-with-Windows Run key
  assets/             app.ico + make-icon.ps1 that generates it
installer/ClipSquatter.iss   Inno Setup script (per-user install, no admin)
build.ps1                  downloads HandBrakeCLI (pinned version + SHA-256), publishes, builds installer
.github/workflows/build.yml  CI build on push/PR; tag v* → GitHub Release
```

User data lives in `%APPDATA%\ClipSquatter` (`settings.json`, `history.json`, `log.txt`).

## Build & run

```powershell
.\build.ps1 -SkipInstaller                 # publish\ClipSquatter.exe + HandBrakeCLI.exe
.\build.ps1                                # + dist\ClipSquatter-Setup-<version>.exe (needs Inno Setup 6)
dotnet build src\ClipSquatter.csproj         # quick compile check (needs vendor\handbrake from build.ps1 once)
```

## Testing without disturbing the real install

The developer usually has ClipSquatter installed and running. Always test with an isolated data folder:

```powershell
$env:CLIPSQUATTER_DATA = "<scratch dir>\data"   # settings/history/log go here instead of %APPDATA%
```

When `CLIPSQUATTER_DATA` is set, the single-instance mutex and show-window event get a suffix, so a test copy runs
alongside the installed one and never signals it. Write a `settings.json` with `"StartWithWindows": false` so
the test doesn't rewrite the real startup entry. Launch with `--background` to skip opening the window.

## Gotchas

- **WPF + WinForms in one project.** WinForms is only there for `NotifyIcon`. The csproj removes the
  `System.Windows.Forms` and `System.Drawing` global usings (name clashes) and re-adds `System.IO` (WPF drops it).
  Refer to WinForms types through a `Forms =` alias.
- **Fluent theme** (`ThemeMode`) is marked experimental: `WPF0001` is suppressed. Theme brushes are referenced with
  `DynamicResource` (e.g. `TextFillColorSecondaryBrush`, `CardBackgroundFillColorDefaultBrush`).
- **HandBrake progress** is written to stdout with `\r` (no newlines), so `Converter.ReadProgress` reads raw chars.
  Duration comes from `--scan` output on stderr.
- **Files still being written** stay in the queue until their size is stable for ~2 s *and* they can be opened with
  `FileShare.Read`. The worker takes the first *ready* file, so a long recording doesn't block others.
- **Temp files** are `<name>.converting.mp4` in the output folder. The watcher ignores them and the output folder
  itself, and leftovers are deleted at startup.
- **GPU mode** tries `nvenc_h264` → `qsv_h264` → `vce_h264` → CPU, and remembers which one works.
- **Renamed from VideoWatcher.** The installer silently uninstalls the old VideoWatcher install (old AppId), and
  `AppSettings.MigrateFromOldName` copies its settings/history once. Don't reuse the old AppId.

## Releasing

Bump `<Version>` in `src/ClipSquatter.csproj`, commit, then `git tag vX.Y.Z && git push origin vX.Y.Z`.
The workflow builds with that version and creates the GitHub Release. Upgrading HandBrake means updating both
`$hbVersion` and `$hbSha256` in `build.ps1` and the version in `THIRD-PARTY-NOTICES.txt`.
