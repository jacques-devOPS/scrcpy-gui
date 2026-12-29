# scrcpy GUI v1.1.51

A user interface wrapper for [scrcpy](https://github.com/Genymobile/scrcpy) — mirror and control Android devices from Windows, or from Linux with Mono, without touching a command line.

The code is LLM-generated — see [AI-generated code](#ai-generated-code). Free and open source under the [MIT licence](LICENSE).

## Features

- **Device discovery** — list USB and WiFi devices with live connectivity verdict (green/red/gray).
- **One-click mirroring** — double-click a device to mirror. On green (reachable) USB devices, promotes to wireless automatically via `tcpip 5555`.
- **Wireless promote** — detects when a device IP is on your network and enables WiFi mode through the cable first; you can unplug after the mirror launches.
- **Virtual displays** — launch DeX or other VD modes. Resolution and DPI are independent, writable fields: presets or any custom value.
- **Bookmarks** — save devices by name and IP. Name and IP are yours to edit; serial and model are read from the device whenever it connects, so the serial column always shows which physical phone answers at that address. Connected bookmarks are color-coded by link type (USB blue, WiFi green) and active sessions are bold; the app shows this legend under the bookmark list.
- **Sessions** — live list of running scrcpy windows with kill controls (selected / all for device / all windows).
- **File explorer** — two-pane ADB file browser: local drives on the left, device storage on the right. Drag-and-drop both directions (including to and from Windows Explorer, with no wait before the drag), a transfer queue (new requests join while one runs, up to three in parallel) with a real byte-based progress bar, an Overwrite / Skip / Rename prompt when a name already exists, speed and time left, Cancel, shell icons, Back/Forward/Up navigation, right-click menus with transfer, new folder, copy path and delete. Opened with **Files** in a bookmark's right-click menu.
- **Window geometry** — "Save layout" in the main window records the position and size of every open mirror and DeX window at once, and restores them on the next launch. DeX windows share one saved layout per device.
- **Settings** — persistent preferences (session mode, DeX resolution and DPI, audio routing, console visibility, aspect-ratio lock, window fit, click forwarding, flex DeX display, hiding the on-screen keyboard in DeX, hardware decoding).
- **scrcpy updates** — on Windows, monthly check against the latest official scrcpy release, plus a **Check for scrcpy updates** button in Settings. Installs only with consent, never while a mirror is open. The status line shows the version in use ("Ready - scrcpy 5.2"). On Linux, use your package manager for scrcpy/adb updates.
- **Portable files** — `bookmarks.txt` and `pref.ini` are plain text, shared with the command-line tooling and Windows Dashboard if you keep them.
- **Minimal footprint** — standalone .exe, no installer. Windows uses .NET Framework 4.5+ (built-in on Win10/11); Linux uses Mono.

## Build

Requirements:
- Windows 10 or 11 with .NET Framework 4.5+ (in-box), or Linux with Mono (`mono-devel` to build, `mono-runtime` to run)
- `scrcpy` and `adb` available. Windows can auto-download them; Linux expects native `scrcpy` / `adb` in `PATH` or beside the GUI.

Steps:
1. Save `scrcpy-gui.cs`, `FileExplorer.cs`, `build-gui.bat`, `build-gui.sh`, `scrcpy-gui.ico` in the same folder.
2. On Windows, double-click `build-gui.bat`. On Linux, run `./build-gui.sh`. Both produce two executables from the same source.
3. Run the one that suits how you want to use it:

| Build | Data and scrcpy live in | Use when |
|---|---|---|
| `scrcpy-gui.exe` | the folder the executable is in | you want one self-contained folder to carry around |
| `scrcpy-gui-profile.exe` | `%APPDATA%\scrcpyGUI` | you want to run the executable from anywhere — desktop, downloads, a share — with every copy seeing the same bookmarks and layouts |

The console shows the active data folder on the second line at startup.

On first run, Windows looks for `scrcpy.exe` and `adb.exe` in the data folder, then in `PATH`; if missing, it asks before downloading anything. Linux looks for native `scrcpy` and `adb` beside the GUI or in `PATH`; install them with your package manager, for example `sudo apt install scrcpy adb`.

**Updates.** On Windows, once a month the app compares the installed scrcpy against the latest official release, and offers the update if a newer one exists — again only with your consent. **Check for scrcpy updates** in Settings runs the same check on demand. Updates are refused while any mirror window is open, since Windows locks a running scrcpy. On Linux, update scrcpy and adb with the system package manager.

## Installer (MSI)

`build-msi.bat` packages the profile build into a per-user MSI. It installs to `%LOCALAPPDATA%\Programs\scrcpy GUI` without administrator rights, adds a Start menu entry and a desktop shortcut, upgrades in place, and is removable from Settings > Apps. Data stays in `%APPDATA%\scrcpyGUI` and survives uninstall.

One-time setup on the build machine:

```
winget install Microsoft.DotNet.SDK.8
dotnet tool install --global wix --version 5.0.2
```

Then run `build-gui.bat`, followed by `build-msi.bat`. The MSI takes its version from `scrcpy-gui.cs`. The .NET SDK is needed only to build the installer — neither the app nor the MSI requires it on the machines it installs to.

## Usage

**Devices** — open the "Devices >>" panel from the toolbar. Plug in USB or connect WiFi, hit Refresh to scan. The panel also holds Active sessions.

**Mirror** — double-click a device row (USB or WiFi) to open a mirror. Green IP → wireless adb. Red IP → USB cable required.

**Bookmarks** — the main window. Double-click an entry to connect and mirror. Right-click an entry to mirror, open DeX, rename, change IP, or delete; right-click empty space for Refresh, Mirror all, Add and Devices. To add one, open the Devices panel and drag a device row across, or select it and click Bookmark.

**Crop** — right-click a bookmark, Crop... The GUI takes a still of the phone screen; drag the region to keep (hold Shift to keep the screen's shape, which is a zoom with no black bars). OK saves it for that device and reopens the mirror on that region; Reset goes back to full screen. scrcpy fixes the crop when it starts, so each change reopens the window. The phone must be in its normal orientation (portrait for a phone) when the still is taken.

**DeX / Virtual displays** — select a device, click "DeX display". Up to 3 VDs per device. With scrcpy 5.2 or later, DeX windows get `--vd-desktop-mode`, so on Android 17 apps open in floating windows as with scrcpy 5.1 (scrcpy 5.2 made this opt-in).

**Active sessions** — in the Devices panel: shows live scrcpy windows, with Kill selected / all for device / all windows.

**Console** — toggle on/off with the "Console v" button at the right of the bookmark button row. Hiding it shrinks the window rather than stretching the other panels, for a compact view.

**Settings** — Session mode (default / no-timeout / screen-off), DeX resolution and DPI (separate fields: pick a preset or type any value), audio routing (off by default: sound stays on the phone), console visibility. **Lock aspect ratio** and **Window fit** (Letterbox, Stretched, Unscaled) control how mirror and DeX windows resize — these need scrcpy 4.0 or later, and add nothing to the command line while left at their defaults. **Flex DeX display** makes the DeX virtual display itself resize with its window (`--flex-display`), so the content always fills the window; the DeX resolution becomes the starting size. Needs scrcpy 4.0 or later; off by default. **Hide on-screen keyboard in DeX** stops the phone's keyboard from popping up when a text box is clicked in a DeX window (`--display-ime-policy=hide`); type with the PC keyboard. Mirror windows and the phone's own screen keep their keyboard. Off by default; scrcpy 4.0 has the option. **Forward all mouse clicks** sends right and middle clicks to the device (useful for remote-desktop apps such as aRDP) instead of mapping them to BACK and HOME; Shift+right-click and Shift+middle-click still do BACK and HOME. Needs scrcpy 2.5 or later; off by default. **Hardware decoding (GPU)** is on by default and passes nothing, leaving scrcpy's own choice (`--hwdec=auto`); untick it to force software decoding (`--hwdec=disabled`) if mirroring lags or the window stays gray. Unticking needs scrcpy 5.0 or later. Hit Save to persist. **Check for scrcpy updates** compares the installed scrcpy with the latest release and offers the update.

## Keyboard & Mouse

- **Double-click device** — launch mirror
- **Drag device row** → Bookmarks panel — save as bookmark
- **Right-click bookmark** — Mirror, Crop, DeX, edit name or IP, Delete (serial and model come from the device)
- **Right-click empty space in Bookmarks** — Refresh, Mirror all, Add, Devices (opens or closes the panel)
- **Devices >> toggle** — slide out the devices and sessions panel

## Files

- `scrcpy-gui.exe` — the app
- `bookmarks.txt` — saved devices (plain text: `name|ip|model|serial`)
- `pref.ini` — settings, last target, mirror window positions

Both are created on first run with defaults and can be backed up or shared.

## Troubleshooting

**Device shows red IP** — the phone is on a different network from your PC, or the WiFi access point blocks client-to-client traffic (common on office/guest WiFi). Wireless won't work; use the USB cable.

**Mirror won't launch** — check the Console for error details. Common causes: adb server wedged (hit "Restart adb"), phone doesn't allow USB debugging, or scrcpy/adb download failed (check internet).

**Mirror or DeX window never appears** — the status line reports when scrcpy closes straight after launch. The usual cause is an option the installed scrcpy does not know (Flex DeX display, Hide on-screen keyboard in DeX, Window fit and Lock aspect ratio need scrcpy 4.0; unticking Hardware decoding needs scrcpy 5.0). Tick **Show scrcpy console** in Settings and launch again to read scrcpy's own message.

**Window geometry not saving** — position the mirror and DeX windows, then click **Save layout** in the main window. It records every open window at once; a new DeX window opens at the last saved DeX layout, not where an unsaved DeX window was moved.

## Linux status

The Windows build is the supported one. Under Mono the app starts, lists devices, keeps bookmarks and settings, and launches mirror and DeX windows. Not available on Linux yet, because they read window titles through Windows: the Active sessions list, killing a single session (Kill all works), the three-display limit per device, the "already mirrored" check in Mirror all, and Save layout. Downloading and updating scrcpy is Windows-only by design.

## License

MIT — see [LICENSE](LICENSE). Use it, modify it, ship it commercially; the only condition is that the copyright notice travels with it.

## AI-generated code

The source code of scrcpy GUI is generated by a large language model (Anthropic Claude), from the author's specifications and feedback. Jacques Sabah directs the design, tests every release on his own devices, and takes full responsibility for the code as published. Review it as you would any third-party code before relying on it.

## Third-party

[scrcpy](https://github.com/Genymobile/scrcpy) and `adb` are separate programs by Genymobile and the Android Open Source Project, licensed Apache-2.0. This GUI launches them as external processes — it does not link, embed or redistribute them, and downloads them from the official releases page only with your consent. Their licence terms apply to those binaries, not to this wrapper.
