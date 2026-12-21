# ClipSquatter

ClipSquatter sits in your Windows system tray and shrinks new videos into small, shareable MP4s, automatically.
Point it at the folder your clips get saved to (game captures, phone imports, screen recordings) and every new
video gets a copy under 25 MB (or under 10 MB, if you pick that), ready to paste into a chat or an email.

It uses [HandBrake](https://handbrake.fr)'s "Social" presets under the hood, so the results look as good as they
can at that size. You don't need HandBrake installed.

## Install

1. Download `ClipSquatter-Setup-<version>.exe` from the [latest release](../../releases/latest).
2. Run it. Windows may show **"Windows protected your PC"** because the installer isn't code-signed.
   Click **More info → Run anyway**.
3. Pick the folder(s) to watch and where the shareable copies should go. That's it.

No admin rights needed. It installs for your user only and starts with Windows. To remove it, use
**Settings → Apps → Installed apps → ClipSquatter → Uninstall**.

## Using it

- **New videos are converted automatically.** ClipSquatter waits until a file has finished saving, then converts it
  in the background at low priority. A notification pops up when it's ready.
- **Left-click the tray icon** to open the window: what's converting now (with progress and time left), what's
  next in line, and everything converted so far.
- **Copy** next to a converted video puts the file on your clipboard. Paste it straight into Discord, an email or
  a chat.
- **Originals are never touched.** Shareable copies go to their own folder (default: `Videos\Shareable`).

### How it picks the format

By default (**Auto, under 25 MB**) it picks the best-looking HandBrake Social preset that still fits the clip's
length:

| Clip length    | Preset                           |
| -------------- | -------------------------------- |
| up to 30 s     | Social 25 MB 30 Seconds 1080p60  |
| up to 1 min    | Social 25 MB 1 Minute 720p60     |
| up to 2 min    | Social 25 MB 2 Minutes 540p60    |
| up to 5 min    | Social 25 MB 5 Minutes 360p60    |
| longer         | Social 25 MB 5 Minutes 360p60 (file will be over 25 MB) |

**Auto, under 10 MB** (for Discord without Nitro) uses the 10 MB presets instead: 720p60 up to 30 s, 540p60 up to
1 min, 360p60 up to 2 min, then the 25 MB presets for anything longer.

If a clip is already small for its length (a short, efficient recording), ClipSquatter lowers the bitrate so the
copy always comes out smaller than the original, never bigger.

### Advanced settings

Hidden under **Settings → Advanced**:

- **Format**: Auto under 25 MB (default), Auto under 10 MB (smaller, lower quality), or any single Social preset.
- **Use graphics card**: much faster encoding on NVIDIA, Intel or AMD GPUs, at slightly lower quality for the same
  size. Falls back to the CPU automatically if the GPU can't do it.
- **Subfolders**: per watched folder, choose whether folders inside it are watched too.
- **Open log**: the troubleshooting log.

Anything beyond that is HandBrake's job. Power users should use [HandBrake](https://handbrake.fr) directly.

## Building from source

Requirements: Windows, the [.NET 10 SDK](https://dotnet.microsoft.com/download), and
[Inno Setup 6](https://jrsoftware.org/isinfo.php) (`winget install JRSoftware.InnoSetup`).

```powershell
.\build.ps1                 # app + installer  -> dist\ClipSquatter-Setup-<version>.exe
.\build.ps1 -SkipInstaller  # app only         -> publish\
```

The script downloads HandBrakeCLI from HandBrake's official GitHub releases on first run and checks its SHA-256.

## Releasing

Releases are built by GitHub Actions ([`.github/workflows/build.yml`](.github/workflows/build.yml)).

1. Bump `<Version>` in `src/ClipSquatter.csproj` and commit.
2. Tag and push:
   ```powershell
   git tag v0.3.0
   git push origin v0.3.0
   ```
3. The workflow builds the installer and publishes a GitHub Release with it attached and auto-generated notes.

Every push to `main` and every pull request also builds the installer and keeps it as a downloadable workflow
artifact, so you can try a build before releasing it.

## License

ClipSquatter is released under the [MIT License](LICENSE).

ClipSquatter bundles [HandBrakeCLI](https://github.com/HandBrake/HandBrake) unmodified, as a separate program,
under the GNU GPL v2. See `THIRD-PARTY-NOTICES.txt` and `licenses\HandBrake-COPYING.txt` in the install folder.
