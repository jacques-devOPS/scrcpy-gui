# scrcpy GUI v1.1.41

A user interface wrapper for [scrcpy](https://github.com/Genymobile/scrcpy) — mirror and control Android devices from Windows without touching a command line.

Created by **Jacques Sabah**, with interface design input from **Sam Trindade**. The code is LLM-generated — see [AI-generated code](#ai-generated-code). Free and open source under the [MIT licence](LICENSE).

## Features

- **Device discovery** — list USB and WiFi devices with live connectivity verdict (green/red/gray).
- **One-click mirroring** — double-click a device to mirror. On green (reachable) USB devices, promotes to wireless automatically via `tcpip 5555`.
- **Wireless promote** — detects when a device IP is on your network and enables WiFi mode through the cable first; you can unplug after the mirror launches.
- **Virtual displays** — launch DeX or other VD modes. Resolution and DPI are independent, writable fields: presets or any custom value.
- **Bookmarks** — save devices by name and IP. Name and IP are yours to edit; serial and model are read from the device whenever it connects, so the serial column always shows which physical phone answers at that address.
- **Sessions** — live list of running scrcpy windows with kill controls (selected / all for device / all windows).
- **File explorer** — two-pane ADB file browser: local drives on the left, device storage on the right. Drag-and-drop both directions (including to and from Windows Explorer, with no wait before the drag), a transfer queue (new requests join while one runs, up to three in parallel) with a real byte-based progress bar, an Overwrite / Skip / Rename prompt when a name already exists, speed and time left, Cancel, shell icons, Back/Forward/Up navigation, right-click menus with transfer, new folder, copy path and delete. Opened with the **Files** button in the Console strip, or **Files** in a bookmark's right-click menu.
- **Window geometry** — "Save layout" in the main window records the position and size of every open mirror at once, and restores them on the next launch.
- **Settings** — persistent preferences (session mode, DeX resolution and DPI, audio routing, console visibility, aspect-ratio lock, window fit, click forwarding).
- **scrcpy updates** — monthly check against the latest official scrcpy release, plus a **Check for scrcpy updates** button in Settings. Installs only with consent, never while a mirror is open.
- **Portable files** — `bookmarks.txt` and `pref.ini` are plain text, shared with the command-line tooling and Windows Dashboard if you keep them.
- **Minimal footprint** — standalone .exe, no installer, no runtime dependencies beyond .NET Framework 4.5+ (built-in on Win10/11).

## Build

Requirements:
- Windows 10 or 11
- .NET Framework 4.5+ (in-box)

Steps:
1. Save `scrcpy-gui.cs`, `build-gui.bat`, `scrcpy-gui.ico` in the same folder.
2. Double-click `build-gui.bat`. It produces two executables from the same source.
3. Run the one that suits how you want to use it:

| Build | Data and scrcpy live in | Use when |
|---|---|---|
| `scrcpy-gui.exe` | the folder the executable is in | you want one self-contained folder to carry around |
| `scrcpy-gui-profile.exe` | `%APPDATA%\scrcpyGUI` | you want to run the executable from anywhere — desktop, downloads, a share — with every copy seeing the same bookmarks and layouts |

The console shows the active data folder on the second line at startup.

On first run, if `scrcpy.exe` and `adb.exe` are not found in the data folder, the app asks for permission before downloading anything. Decline and it tells you how to supply your own copy — nothing is fetched without consent.

**Updates.** Once a month the app compares the installed scrcpy against the latest official release, and offers the update if a newer one exists — again only with your consent. **Check for scrcpy updates** in Settings runs the same check on demand. Updates are refused while any mirror window is open, since Windows locks a running scrcpy.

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

**Bookmarks** — the main window. Double-click an entry to connect and mirror. Right-click to mirror, open DeX, rename, change IP, or delete. To add one, open the Devices panel and drag a device row across, or select it and click Bookmark.

**DeX / Virtual displays** — select a device, click "DeX display". Up to 3 VDs per device.

**Active sessions** — in the Devices panel: shows live scrcpy windows, with Kill selected / all for device / all windows.

**Console** — toggle on/off with the "Console v" button at the right of the bookmark button row. Hiding it shrinks the window rather than stretching the other panels, for a compact view.

**Settings** — Session mode (default / no-timeout / screen-off), DeX resolution and DPI (separate fields: pick a preset or type any value), audio routing (off by default: sound stays on the phone), console visibility. **Lock aspect ratio** and **Window fit** (Letterbox, Stretched, Unscaled) control how mirror windows resize — these need scrcpy 4.0 or later, and add nothing to the command line while left at their defaults. **Forward all mouse clicks** sends right and middle clicks to the device (useful for remote-desktop apps such as aRDP) instead of mapping them to BACK and HOME; Shift+right-click and Shift+middle-click still do BACK and HOME. Needs scrcpy 2.5 or later; off by default. Hit Save to persist. **Check for scrcpy updates** compares the installed scrcpy with the latest release and offers the update.

## Keyboard & Mouse

- **Double-click device** — launch mirror
- **Drag device row** → Bookmarks panel — save as bookmark
- **Right-click bookmark** — Mirror, DeX, edit name or IP, Delete (serial and model come from the device)
- **Devices >> toggle** — slide out the devices and sessions panel

## Files

- `scrcpy-gui.exe` — the app
- `bookmarks.txt` — saved devices (plain text: `name|ip|model|serial`)
- `pref.ini` — settings, last target, mirror window positions

Both are created on first run with defaults and can be backed up or shared.

## Troubleshooting

**Device shows red IP** — the phone is on a different network from your PC, or the WiFi access point blocks client-to-client traffic (common on office/guest WiFi). Wireless won't work; use the USB cable.

**Mirror won't launch** — check the Console for error details. Common causes: adb server wedged (hit "Restart adb"), phone doesn't allow USB debugging, or scrcpy/adb download failed (check internet).

**Window geometry not saving** — position the mirror windows, then click **Save layout** in the main window. It records every open mirror at once.

## License

MIT — see [LICENSE](LICENSE). Use it, modify it, ship it commercially; the only condition is that the copyright notice travels with it.

## AI-generated code

The source code of scrcpy GUI is generated by a large language model (Anthropic Claude), from the author's specifications and feedback. Jacques Sabah directs the design, tests every release on his own devices, and takes full responsibility for the code as published. Review it as you would any third-party code before relying on it.

## Third-party

[scrcpy](https://github.com/Genymobile/scrcpy) and `adb` are separate programs by Genymobile and the Android Open Source Project, licensed Apache-2.0. This GUI launches them as external processes — it does not link, embed or redistribute them, and downloads them from the official releases page only with your consent. Their licence terms apply to those binaries, not to this wrapper.
