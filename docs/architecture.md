# How it works: module notes

What each part of the GUI does, who calls it, and where it lives. These notes are facts read
from the code; they are not designs. Each section records the commit it was read at. When you
read a module to work on it, add or correct its section here in the same pull request.

| Path | Role |
|---|---|
| `scrcpy-gui.cs` | Main window (`MainForm`), launching, sessions, preferences, crop |
| `FileExplorer.cs` | Files window (`FileExplorerForm`): browse, copy to and from the phone over adb |
| `build-gui.bat` / `build-gui.sh` | Build both executables (Windows `csc` / Mono `mcs`) |
| `build-msi.bat`, `scrcpy-gui.wxs` | MSI installer, WiX v5 |

## Builds and data folder (read at 7e10d5e)

- Two executables from one source: portable (`scrcpy-gui.exe`, data beside the exe) and
  profile (`scrcpy-gui-profile.exe`, compiled with `PROFILE_BUILD`, data in
  `%APPDATA%\scrcpyGUI`). `baseDir` is set in the `MainForm` constructor (lines 225 and 228).
- `baseDir` holds scrcpy, adb, `pref.ini` and `bookmarks.txt`; scrcpy and adb fall back to
  PATH when absent (`ResolveTool`, line 670).

## Launching and sessions (read at 7e10d5e)

- `LaunchScrcpy(serial, label, role, extraArgs)` (line 1404) starts every scrcpy window. Its
  title is `[label] role`, role `Mirror` or `VD1`–`VD3`. The title is the only session record.
- `Sessions()` (line 1545) lists live sessions by enumerating visible windows owned by
  `scrcpy.exe` and parsing their titles. Windows only.
- `VdFreeSlot(label)` (line 1576) picks the first free `VD` slot; three per device.
- `KillSession(label, role)` (line 1607) kills the process that owns the matching window.
- DeX options come from `DexArgs()` (line 2162), session mode from `ModeArgs()` (line 2154).

## Reaching a device (read at 96d2d81)

- `ResolveLaunchSerial(name, ip, log)` (line 2520): already-connected endpoint, else ping
  (`Reachable`, line 1255) then `AcquireSmart`, else the USB cable matched by IP, then by
  the bookmark's model. Used by Mirror, DeX, Crop, Files, Connect All and Reconnect last.
- `OpenFiles()` (line 2179), from a bookmark: resolves the serial in `RunBg` and opens the
  Files window at once with no serial; `FileExplorerForm.Connected(serial, error)`
  (`FileExplorer.cs` line 211) then lists the phone, or shows the last line of the reach log.
  The device pane is disabled and push refused while there is no serial. From a device row
  it opens directly with the listed serial.
- Long adb work runs through `RunBg(what, work, refreshAfter)` (line 1810), one exclusive
  operation at a time (`opBusy`), cleared by a `BeginInvoke` after the work returns. Kill
  operations skip the `opBusy` check. Returns false when it refuses the work.

## Window layout (read at 773127f)

- "Save layout" (`SaveAllGeometry`, line 1467; `SaveGeometryFor`, line 1513) stores position
  and size of open Mirror and DeX windows, as `--window-x/-y/-width/-height` flags, read with
  `GetWindowRect` (outer frame; see #8).
- Mirror: stored under `GeomKey(label)` (line 1794), the bookmark's serial when known, else
  its name. DeX: one layout per device under `GeomKey(label) + "|DeX"`, shared by VD1–VD3;
  with several open, VD1's is kept. Both in pref.ini `[geometry]`.
- Applied by `LaunchScrcpy` (line 1404) to every role; crop to Mirror only. DeX with
  `--flex-display`: scrcpy refuses `--window-width/-height`, so only the position is passed
  and the saved size replaces the size in `--new-display=WxH` (#11). When a bookmark
  gains its serial, both keys move with it.

## Crop (read at 7e10d5e)

- `OnBmCrop()` (line 2978): screenshot with `adb exec-out screencap -p`, with `-d <id>` from
  the `DisplayViewport … displayId=0` line of `dumpsys display` (foldables have several
  screens). Refused when `wm size` shows the still is rotated.
- `CropDialog` (line 3025) returns `W:H:X:Y` in device pixels; stored per `GeomKey`, passed as
  `--crop` to `Mirror` launches only.

## Preferences (read at 7e10d5e)

- `pref.ini`, read by `LoadPref()` (line 2832), written whole by `WritePref()` (line 2916).
  Sections: `[settings]`, `[last]`, `[geometry]`, `[crop]`.
