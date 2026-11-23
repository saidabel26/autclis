# autclis

[![Latest release](https://img.shields.io/github/v/release/saidabel26/autclis)](https://github.com/saidabel26/autclis/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![Windows 10/11](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D6)

A small Windows app to auto-click and to record and replay keyboard and mouse macros ("behaviors"), with optional on-screen detection so a macro can wait for something to appear instead of relying on fixed delays.

> Transparency: this project was created entirely with AI from its author's requirements and decisions.

<p align="center">
  <img src="docs/images/auto-click.png" alt="Auto click tab" width="380">
  <img src="docs/images/behaviors.png" alt="Behaviors tab" width="380">
</p>

## Download

Get the latest version from the [**Releases page**](https://github.com/saidabel26/autclis/releases/latest):

| File | What it is |
| --- | --- |
| [**autclis-setup.exe**](https://github.com/saidabel26/autclis/releases/latest/download/autclis-setup.exe) (recommended) | Installer. Installs for your user only (no administrator rights), adds autclis to the Start menu and, optionally, the desktop, and can be uninstalled from **Settings → Apps**. |
| [**autclis.exe**](https://github.com/saidabel26/autclis/releases/latest/download/autclis.exe) | Portable version. No installation: put it anywhere and double-click it. |

Requirements: Windows 10 or 11 (64-bit). Nothing else is needed; the .NET runtime is included.

**Windows SmartScreen:** releases are not code-signed yet, so Windows may show *"Windows protected your PC"* the first time. Click **More info → Run anyway**. You can confirm the file is the official one by checking its hash, as described in [SECURITY.md](SECURITY.md).

## Features

**Auto click**
- Left or right click every N milliseconds, seconds, minutes, or hours.
- A fixed number of repeats (1–100) or infinite, with a configurable start countdown.

**Behaviors (macros)**
- Record keyboard keys, mouse buttons, wheel, and cursor movement, then replay them once, several times, or in a loop.
- Timing is replayed with about 1 ms precision, including the pause between your last action and the moment you stopped recording (useful to wait for animations before the next loop).
- Each recording is saved as a local `.autclis` file (JSON) in a folder you choose.

**Detection (optional)**
- Turn on the **Detection** switch in the Behaviors tab to make a behavior wait for something on screen (a prompt, a button, a bar) instead of a fixed delay. See [Using detection](#using-detection).

**General**
- Five global hotkeys, all configurable in **Settings** by clicking a field and pressing a combination.
- English and Spanish interface, 10 color palettes, a compact mode, and an always-on-top window.

| Action | Default hotkey |
| --- | --- |
| Start / stop auto click | Ctrl+F6 |
| Start recording | Ctrl+F7 |
| Stop recording | Ctrl+F8 |
| Play / stop behavior | Ctrl+F9 |
| Capture signal | Ctrl+F10 |

## Using detection

1. Set a recordings folder in **Settings**, then start recording in **Behaviors**.
2. When something you want to wait for appears on screen, press **Capture signal** (Ctrl+F10). autclis takes a screenshot and marks that moment; the recording keeps going. You can do this several times.
3. Stop the recording. For each mark, autclis shows the screenshot inside its window: drag a rectangle over the part to wait for (choose something that does not change, such as a label) and pick what happens when it appears:
   - **Wait, then continue as recorded** — plays the rest of the recording as recorded, starting when the signal appears. Works for any macro.
   - **Click while visible** — replaces your burst of clicks with clicks at the same rhythm for as long as the signal is visible. Made for rapid-click minigames.
4. Turn on **Detection** and play the behavior.

For a recording that was made without marks, press Capture signal outside a recording while the signal is visible: it is placed at the recording's longest pause.

If a signal does not appear within the **Signal wait limit** set in Settings (30 seconds by default, up to 999 hours), that loop is cut and the next one starts. Keep the autclis window from covering the area of the signal.

## Where your data is stored

- Settings: `%APPDATA%\autclis\settings.json`
- Recordings: the folder chosen in Settings (`.autclis` files)
- Errors, if any: `%APPDATA%\autclis\error.log`

Nothing is sent over the network.

## Build from source

Requires Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet build
dotnet run
```

To build the self-contained portable executable (`dist\win-x64\autclis.exe`):

```powershell
.\scripts\Publish-Windows.ps1
```

Add `-Installer` to also build `autclis-setup.exe` (requires [Inno Setup 6](https://jrsoftware.org/isinfo.php)). `.\scripts\New-DesktopShortcut.ps1` creates a desktop shortcut to the portable build.

See [ARCHITECTURE.md](ARCHITECTURE.md) for how the code is organized.

## Releasing

1. Update `<Version>` in `autclis.csproj`.
2. Push a tag with the same version:

   ```powershell
   git tag v0.1.0
   git push origin v0.1.0
   ```

GitHub Actions builds the installer and the portable executable and publishes a release with both files and `SHA256SUMS.txt`.

## License

[MIT](LICENSE). Use automation only where it is allowed, including the rules of any game or service you use it with.
