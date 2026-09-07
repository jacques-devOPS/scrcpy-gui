# scrcpy GUI v1.0.20

User interface wrapper for [scrcpy](https://github.com/Genymobile/scrcpy). Idea and implementation by Jacques Sabah.

## Features

- **Device discovery** — list USB and WiFi devices with live connectivity verdict (green/red/gray).
- **One-click mirroring** — double-click a device to mirror. On green (reachable) USB devices, promotes to wireless automatically via `tcpip 5555`.
- **Wireless promote** — detects when a device IP is on your network and enables WiFi mode through the cable first; you can unplug after the mirror launches.
- **Virtual displays** — launch DeX or other VD modes with custom resolution/dpi.
- **Bookmarks** — save devices by name and IP. Drag-and-drop to bookmark from the device list.
- **Sessions** — live list of running scrcpy windows with kill controls (selected / all for device / all windows).
- **Window geometry** — saves and restores mirror window position and size per device.
- **Settings** — persistent preferences (session mode, DeX resolution, audio routing, console visibility).
- **Portable files** — `bookmarks.txt` and `pref.ini` are plain text, shared with the command-line tooling and Windows Dashboard if you keep them.
- **Minimal footprint** — standalone .exe, no installer, no runtime dependencies beyond .NET Framework 4.5+ (built-in on Win10/11).

## Build

Requirements:
- Windows 10 or 11
- .NET Framework 4.5+ (in-box)

Steps:
1. Save `scrcpy-gui.cs`, `build-gui.bat`, `scrcpy-gui.ico` in the same folder.
2. Double-click `build-gui.bat`.
3. Run the generated `scrcpy-gui.exe`.

First run downloads the latest `scrcpy` and `adb` if missing.

## Usage

**Devices** — plug in USB or connect WiFi. Hit Refresh to scan.

**Mirror** — double-click a device row (USB or WiFi) to open a mirror. Green IP → wireless adb. Red IP → USB cable required.

**Bookmarks** — drag a device row onto the Bookmarks panel, or select and click Bookmark. Right-click an entry to rename, change IP, or remove.

**DeX / Virtual displays** — select a device, click "DeX display". Up to 3 VDs per device.

**Sessions** — shows live scrcpy windows. Kill selected / all for device / all windows. Save window pos captures the current geometry.

**Console** — toggle on/off with the "Console" button in the toolbar. Off hides it and gives more space to devices/sessions for broker-facing simplicity.

**Settings** — Session mode (default / no-timeout / screen-off), DeX resolution/dpi, audio routing (on by default), console visibility. Hit Save to persist.

## Keyboard & Mouse

- **Double-click device** — launch mirror
- **Drag device row** → Bookmarks panel — save as bookmark
- **Right-click bookmark** — edit name, IP, or model
- **>> toggle** — collapse/expand side panel (bookmarks + settings)

## Files

- `scrcpy-gui.exe` — the app
- `bookmarks.txt` — saved devices (plain text: `name|ip|model`)
- `pref.ini` — settings, last target, mirror window positions

Both are created on first run with defaults and can be backed up or shared.

## Troubleshooting

**Device shows red IP** — the phone is on a different network from your PC, or the WiFi access point blocks client-to-client traffic (common on office/guest WiFi). Wireless won't work; use the USB cable.

**Mirror won't launch** — check the Console for error details. Common causes: adb server wedged (hit "Restart adb"), phone doesn't allow USB debugging, or scrcpy/adb download failed (check internet).

**Window geometry not saving** — save once after positioning the mirror window using the "Save window pos" button in Sessions.

## License

Free and open source. Created by Jacques Sabah.

---

Built on top of [scrcpy](https://github.com/Genymobile/scrcpy) by Genymobile (Apache 2.0).
