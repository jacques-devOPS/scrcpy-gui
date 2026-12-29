# Changelog

All notable changes to scrcpy GUI, newest first. Each version lists what was added, changed, fixed or removed relative to the one before it.

The repository history starts at 1.0.20 and then jumps to 1.1.28: versions 1.0.21 to 1.1.27 were released but not committed individually. Entries before 1.0.20 predate the repository. This file is the record for all of them.

The code is LLM-generated; see the README.

---

## 1.1.62

### Added
- **scrcpy version in the status line** (#40). When idle, the status line reads "Ready - scrcpy 5.2" (the installed version, read when scrcpy is ready and after an update); "scrcpy not found" when scrcpy is unavailable.

## 1.1.61

### Fixed
- **DeX with scrcpy 5.2: apps opened full screen and clicks in the launcher did nothing** (Android 17) (#39). scrcpy 5.1 made a new display eligible for Android's desktop mode by default; scrcpy 5.2 made it opt-in with `--vd-desktop-mode`. DeX launches now pass `--vd-desktop-mode` when the installed scrcpy is 5.2 or later (older versions do not know it; 5.1 does it by default), so apps open in floating windows again. Before Android 17, scrcpy ignores it. The installed version is read once when scrcpy is ready and after an update.

## 1.1.60

### Added
- **Hide on-screen keyboard in DeX** (Settings, under Flex DeX display; off by default) (#35). Ticked, clicking a text box in a DeX window no longer opens the phone's on-screen keyboard, so typing goes through the PC keyboard only. Passes `--display-ime-policy=hide`, which scrcpy accepts on a new display only, so Mirror windows and the phone's own screen keep their keyboard. Saved as `dex_hide_ime` in `pref.ini`.

## 1.1.57

### Changed
- **Failures that were silent now say so** (#26). In the console: the data folder could not be created. In the console and status line: the device list or one device could not be read, a ping failed, a scrcpy window could not be ended, or `pref.ini` could not be saved; Save settings and Save layout no longer report success when it was not saved. In Files, the status says when Copy path could not use the clipboard. Nothing changes while everything works.

## 1.1.56

### Changed
- Unused and unreachable code removed; the app works as before (#22). One console message is reworded: Files with no bookmark selected now says "Select a bookmark first."

## 1.1.55

### Fixed
- **Files from a bookmark opened only after several seconds, with no sign of activity.** It ran `adb connect <bookmark ip>:5555` first and waited for adb's timeout when the phone was not on the network. It now reaches the phone the same way as Mirror (ping first, then the USB cable matched by IP or model) on the shared worker, and the Files window opens at once showing "Connecting to [name]...", then lists the phone, or shows why it could not reach it (#3).

## 1.1.54

### Added
- **DeX window layout.** "Save layout" now also saves the open DeX window: position and size on the computer, stored once per device (`<key>|DeX` in the `[geometry]` section of pref.ini). Every DeX window of that device opens there, whichever slot (VD1 to VD3). With several DeX windows open, the lowest slot's is kept. Moved with the mirror layout when a bookmark gains its serial (#4).

## 1.1.53

### Added
- **Crop...** in the bookmark right-click menu. Takes a screenshot of the phone (`adb exec-out screencap -p`, with `-d <id>` for the screen behind display 0 on phones with several screens, such as foldables), the region is dragged on it (Shift keeps the screen's aspect ratio, i.e. a zoom), and mirror windows for that device launch with `--crop=W:H:X:Y`. Saved per device in a new `[crop]` section of pref.ini, under the same key as the window layout, and moved with it when a bookmark gains its serial. OK reopens the mirror on the region; Reset clears it. Mirror only: DeX and virtual displays are not cropped. Refused while the phone is rotated, since `--crop` uses the natural orientation.

## 1.1.52

### Added
- **Hardware decoding (GPU)** setting, ticked by default. Ticked passes nothing, so scrcpy keeps its own default (`--hwdec=auto`, D3D11VA on Windows). Unticked launches mirror and DeX windows with `--hwdec=disabled` (software decoding), for systems where scrcpy 5.0's hardware decoding adds latency or shows a gray window. Persisted as `hwdec` in pref.ini. Unticking needs scrcpy 5.0 or later.

### Changed
- **Refresh** is now the first item in the Bookmarks empty-space menu.

## 1.1.51

### Fixed
- Opening Files from a bookmark could crash the app when adb did not answer in time.
- A refused wireless connect restarted the adb server whenever no mirror window was open. That dropped every other wireless connection and any file transfer in progress. The server is now restarted only when it has stopped answering.
- Updating scrcpy stopped the adb server under a running file transfer. The update now asks for the Files windows to be closed first.
- Starting a launch or connect while another was still running (a second Mirror all, a double double-click) opened duplicate windows. The second request is now refused with a "Busy" note; kills still run at any time.
- Overlapping refreshes no longer run side by side: one asked for during a refresh becomes a single follow-up pass.
- `bookmarks.txt` is written to a temporary file and swapped in, under a lock, and retried briefly if another program holds it. A background refresh can no longer overwrite a rename made at the same moment, and a failed save is reported instead of crashing.
- A device serial could match a longer serial that starts with it.
- Linux: dragging from the device pane no longer watches the whole filesystem for the drop. Drags stay inside the Files window (drop on the local pane).

## 1.1.50

### Added
- Right-clicking empty space in the Bookmarks list opens a menu with **Mirror all**, **Add**, **Devices** (opens or closes the device panel, ticked while open) and **Refresh**. Right-clicking a bookmark still shows the bookmark menu. A right-click on empty space clears the selection, so no action runs on a bookmark that is out of sight.

## 1.1.49

### Fixed
- File explorer: device paths containing a space were split in two before reaching the device, because adb joins the words after `shell` without quoting. Listing, New folder, Delete and the size checks were affected; **Delete on a name with a space could remove a different item** (deleting `DCIM Backup` ran `rm -rf` on `DCIM`). Each device command is now passed as one argument with every path single-quoted, which also keeps `$`, backticks and quotes in names literal.
- File explorer: a listing that produced a lot of error output could hang forever; the two output pipes are now read concurrently.
- File explorer: upload and download paths ending in a backslash or containing a quote were passed to adb incorrectly.
- A mirror or DeX window that closed straight after launch (for example an older scrcpy rejecting a 4.0 option such as Flex DeX display) was still reported as "Launched". The status line and console now say that scrcpy closed, with its exit code.
- Closing the main window while an operation was still running could crash the app. A refresh that hit an error (a locked `bookmarks.txt`, for instance) could do the same.
- Saved window layouts were read and written from several threads without a lock.
- A bookmark name containing `]` was cut short in the sessions list. A name containing a double quote broke the scrcpy command line and is now refused.
- Linux: the app crashed at the first refresh (`EnumWindows` is a Windows call). Session listing, per-session kill and Save layout are now skipped on Linux; see "Linux status" in the README.

### Changed
- Faster refresh: devices are queried side by side instead of one after another, and so are the reachability pings — an unreachable device no longer adds its 1.5 s timeout to every other device's.
- Faster mirror: launching a bookmark that adb already holds a connection to takes one `adb devices` call instead of first querying every attached device.

## 1.1.48

### Added
- **Flex DeX display** setting. When on, DeX windows launch with `--flex-display`: the virtual display resizes with its window instead of being letterboxed or scaled. The DeX resolution sets the starting size. Persisted as `dex_flex` in pref.ini, off by default. Requires scrcpy 4.0 or later.

### Fixed
- Documentation: **Lock aspect ratio** and **Window fit** apply to DeX windows as well as mirror windows, as they have since 1.1.26. The 1.1.26 entry and the README said mirror windows only.

## 1.1.47

### Fixed
- Windows .NET Framework startup crash from Mono-built executables by using the .NET 4.x-safe `string.Split(char[])` overload everywhere.

## 1.1.46

### Added
- Bookmark legend in the app: USB=blue, WiFi=green, USB+WiFi=cyan, bold=active session.

## 1.1.45

### Fixed
- Bookmark columns: the new Link column no longer squeezes the Serial column. Serial width is measured with the actual row font, including bold active-session rows.

## 1.1.44

### Added
- Bookmark link status: a new **Link** column shows USB, WiFi or USB+WiFi using the existing refresh data. USB bookmarks are blue, WiFi bookmarks are green, and bookmarks with active scrcpy sessions are bold.

## 1.1.43

### Added
- Linux runtime preparation: the GUI now resolves native `scrcpy` and `adb` names (beside the GUI or in `PATH`) instead of requiring `.exe` files. Windows still prefers `scrcpy.exe` and `adb.exe`.

### Changed
- Dependency download and self-update remain Windows-only. On Linux, missing tools now show package-manager instructions instead of trying to download the Windows zip.
- File explorer icon loading now falls back to generic icons on non-Windows systems instead of calling Windows shell APIs.

## 1.1.42

### Removed
- The **Files** button in the Console strip. The file explorer is still available from a bookmark's right-click menu; the strip keeps only **Clear** again.

## 1.1.41

### Added
- **Forward all mouse clicks** setting. When on, mirror and DeX windows pass `--mouse-bind=++++:bhsn`: right and middle clicks reach the device (for example, right-click in aRDP) instead of acting as BACK and HOME. Shift+right-click and Shift+middle-click keep BACK and HOME. Off by default, saved as `forward_clicks` in pref.ini. Needs scrcpy 2.5 or later.

## 1.1.40

### Added
- **Files** in the bookmark right-click menu, below Mirror and DeX. It opens the file explorer for that bookmark, using the same WiFi-then-USB connection as the Files button, and always acts on the bookmark clicked, even if a device row is still selected in the hidden Devices panel.

## 1.1.39

### Fixed
- Conflict prompt: **Overwrite** held keyboard focus, so Enter overwrote despite Skip being the default button. **Skip** now has focus and leads the tab order; Enter and Esc both skip.
- Pulled files got the copy time as their modification date, so a previously pulled file always looked newer than the original in the conflict prompt. Pulls now run `adb pull -a` and keep the device timestamp. Files pulled before this version keep their copy-time date.

## 1.1.38

### Added
- File explorer asks before replacing anything. When a pushed or pulled item already exists at the destination, a prompt offers **Overwrite**, **Skip** or **Rename** (`name (1).ext`), with **Apply to all** for the rest of the transfer. It shows the size and modification date of both the existing and the incoming item and marks the newer one. Enter and Esc choose Skip, so nothing is overwritten by accident.
- The check covers every route: buttons, context menus, drag between panes, drag in from Windows Explorer, and drag out to Windows Explorer (which is handled as a pull into the drop folder).

### Fixed
- Pushing or pulling over existing files replaced them silently.

## 1.1.37

### Added
- File explorer transfer queue. Pull, push and drag requests made while a transfer runs join the queue instead of being refused; up to three items still run in parallel. The status line shows done / total, the number queued, and progress, speed and time left across the whole queue. Upload and Download stay enabled during transfers.

### Changed
- The version number lives in one place: `AppVersion.GuiVersion` in `scrcpy-gui.cs`. The assembly version, window title, console banner and `build-msi.bat` all read it. README title and this changelog are still edited by hand.

## 1.1.36

### Changed
- File explorer transfers rebuilt for speed and feedback:
  - Up to three `adb pull` / `adb push` processes run in parallel for multi-item selections.
  - Real progress bar driven by bytes actually landed on the receiving side, so it moves on every adb version. Status shows the files in flight, transferred / total size, live speed and time left; the final line gives total size, duration and average speed.
  - **Cancel** button stops all running transfers. Closing the window cancels too.
- Dragging device items to Windows Explorer starts instantly. The drag carries a small marker file; the GUI detects the folder Explorer drops it in and pulls straight there in the background. The window no longer freezes while a temp copy is made, and no temp copy is made at all.
- Browsing both panes stays available during a transfer; the wait cursor is gone.

### Fixed
- Dragging a device selection froze the window for the whole pull ("preparing N item(s) for drag...").
- Dropping a device item back onto the device pane was accepted.

## 1.1.35

### Fixed
- **Files** on a bookmark row assumed WiFi adb would answer. The GUI now connects on a worker thread (a stale bookmark IP previously froze the window up to adb's timeout), checks `adb devices`, and falls back to the USB serial stored in the bookmark when WiFi adb does not respond. The outcome is reported in the console instead of the browser opening to "device not found".

## 1.1.34

### Added
- File explorer shows live transfer progress: the name of the file being pushed or pulled, percentage during large transfers, and the average speed from adb's summary line. The progress bar becomes determinate when a percentage is available; the final status lists per-file speeds.
- **Files** works on a selected bookmark row as well as a device row. The GUI runs `adb connect` on the bookmark's address first so the initial listing succeeds immediately.

### Fixed
- **Files** refused with "Select a device row first." when a bookmark row was selected instead of a device row.

## 1.1.33

### Added
- **File explorer** (new `FileExplorer.cs`, compiled into both builds): two-pane ADB file browser. Local filesystem on the left, device storage on the right; opened with the **Files** button.
  - Transfers run `adb pull` / `adb push` on background threads with per-item status; the interface never freezes.
  - Drag-and-drop between the panes, drag files in from Windows Explorer to push, and drag device items out to Explorer (staged through a temp folder, cleaned up on close).
  - Explorer-style navigation: Back / Forward / Up buttons, editable path bar, Refresh, and per-pane history.
  - Local pane: drive picker listing all ready drives plus Downloads, Documents, Desktop and Pictures.
  - Device pane: storage shortcuts (internal storage, Download, DCIM, Pictures, Movies, Music, Documents, SD cards / USB, root).
  - Real Windows shell folder and per-extension file icons via `SHGetFileInfo`; Explorer type names in the Type column.
  - Right-click context menus on both panes: Open, transfer, New folder, Copy path, Delete (with confirmation), Refresh. Double-clicking a local file opens it with its Windows association.

### Changed
- **Files** button moved from the Devices panel to the Console strip, opposite **Clear**.

### Fixed
- Symlinked device directories (`/sdcard`) listed the link itself instead of its contents.
- Shell escape bytes and symlink arrows in device listings crashed the icon lookup (`ArgumentException`); odd names now fall back to a generic icon and a failed listing degrades to a status line.

## 1.1.29

### Changed
- README states that the code is LLM-generated, in a dedicated section.
- README lists the scrcpy update check under Features and Settings; it was only described in the Build section.

### Fixed
- README troubleshooting referred to "Save window pos" in Sessions; the button has been **Save layout**, in the main window, since 1.1.2.

## 1.1.28

### Changed
- README console description reworded in general terms.

## 1.1.27

### Changed
- **Route audio to PC** is off by default: sound stays on the phone unless enabled. A previously saved preference is kept.

### Added
- `.gitignore`, keeping compiled executables, installers and runtime data out of the repository.

## 1.1.26

### Added
- **Lock aspect ratio** setting. Unticking it lets mirror windows be resized to any shape (`--no-window-aspect-ratio-lock`).
- **Window fit** setting: Letterbox, Stretched or Unscaled (`--render-fit`).
- Both require scrcpy 4.0 or later, and pass nothing to scrcpy while left at their defaults.

### Fixed
- "Save settings" and "Check for scrcpy updates" sat at different heights.

## 1.1.25

### Changed
- Bookmark columns fit their content: IP is always wide enough for any address, Serial is sized to the longest serial and ends flush with the right edge, and Name takes the remaining width. Recalculated whenever the list's width changes.
- Bookmark-row button width is taken from the widest label as Windows measures it. The window's default and minimum width follow from it: 400 or wider, just enough for every label in full.

### Fixed
- Long IP addresses were cut off in the bookmark list.
- "Save layout" displayed as "Save": the label wrapped at the fixed button width set in 1.1.24.

## 1.1.24

### Changed
- The window opens at 400 × 420, its minimum size.
- Bookmark columns default to 166 / 80 / 85 (Name, IP, Serial).
- The five bookmark-row buttons share one fixed width, so all fit on one row at the minimum window width.
- Save layout reports "None open" when there is nothing to save.

### Fixed
- At narrow window widths the Add button wrapped onto a hidden second row.

## 1.1.23

### Changed
- Bookmark right-click menu offers **Mirror** and **DeX**, matching the bookmark buttons. Connecting happens as part of each.

### Removed
- The connection-only **Connect** item and **Connect + mirror** from the bookmark menu.

## 1.1.22

### Added
- `CHANGELOG.md`.

## 1.1.21

### Changed
- Bookmark columns are now **Name | IP | Serial**. Model is still stored, no longer displayed.
- Name and IP belong to the user; model and serial belong to the device, and are refreshed from adb whenever it is connected at the bookmarked IP.

### Added
- Hardware serial read over WiFi (`ro.serialno`), in the same shell call as the model.
- Layouts saved under a bookmark name move to its serial automatically when the serial first appears.

### Removed
- "Edit model" from the bookmark menu. The serial column is not editable.

## 1.1.20

### Fixed
- MSI build error WIX0230: the program component now carries a fixed GUID, as WiX requires for components holding files with a registry key path.

## 1.1.19

### Added
- Per-user MSI installer (WiX v5): installs to `%LOCALAPPDATA%\Programs\scrcpy GUI` without administrator rights, with a Start menu entry and a desktop shortcut. Upgrades in place; data in `%APPDATA%\scrcpyGUI` is kept on uninstall.
- `build-msi.bat`, which reads the version from the source.
- `build-gui.bat` continues into the MSI build when WiX is installed.

## 1.1.18

### Changed
- Profile build data folder moved to `%APPDATA%\scrcpyGUI`.

## 1.1.17

### Added
- Two builds from one source: `scrcpy-gui.exe` keeps its data beside itself; `scrcpy-gui-profile.exe` keeps it in the user profile and runs from anywhere.
- scrcpy update check, monthly and on demand from **Check for scrcpy updates** in Settings. Updates only with consent, are refused while any mirror is open, stop the adb server before replacing files, and install the exact release that was offered.
- Active data folder shown on the second console line.

### Changed
- Release lookups time out after 10 seconds.

## 1.1.16

### Changed
- The bookmark-row DeX button uses the same launch path as the Devices panel: a selected bookmark launches directly, nothing selected opens the target picker.

## 1.1.15

### Added
- DeX button in the bookmark row.

### Removed
- Remove button from the bookmark row. Delete remains in the right-click menu.

## 1.1.14

### Changed
- Bookmark names accept any character except `|`.

### Added
- IPv4 validation when adding or editing a bookmark.
- Add, rename and edit failures shown as dialogs.

### Fixed
- Adding a bookmark with a rejected name appeared to do nothing, since the error only reached the collapsed console.

## 1.1.13

### Fixed
- Bookmarks appeared long after launch: they are now painted as soon as the file is read, ahead of device enumeration and network checks.

### Changed
- Bookmark selection is preserved across refreshes.

## 1.1.12

### Changed
- **Connect all** became **Mirror all**: connects and mirrors every bookmark, staggered, skipping devices already on screen, and finishes with a summary line.

## 1.1.11

### Fixed
- Reconnect button sized to its label instead of filling the toolbar.

### Added
- MIT licence, credits in the README and source header, and a third-party note on scrcpy and adb.

## 1.1.10

### Changed
- Console banner reads `by JS (free & open source)`.

## 1.1.9

### Changed
- Console banner reads `free & open source`.

## 1.1.8

### Changed
- Console banner shortened.

## 1.1.7

### Fixed
- Console button now the same size as the other bookmark buttons, with space reserved so they cannot overlap.

## 1.1.6

### Fixed
- Only one bookmark button was visible; the button row had collapsed to a single button's width.

## 1.1.5

### Changed
- Console toggle placed on the bookmark button row, aligned right.

### Fixed
- Focus outline drawn on the console toggle at launch.

## 1.1.4

### Fixed
- Empty space beneath the button rows.
- Console toggle drawn with a pressed outline.

## 1.1.3

### Added
- Save layout confirms its result on the button and in the status line.

## 1.1.2

### Changed
- "Save window pos" renamed **Save layout**.
- Console toggle moved out of the toolbar, labelled with a chevron showing its state.

## 1.1.1

### Changed
- Save layout moved to the main window, and saves every open mirror at once — no selection needed.

### Fixed
- A long device name on the Reconnect button overlapped the toolbar toggles.

## 1.1.0

### Changed
- Passport layout: the window is the bookmark list, with Settings as a tab. Devices and Active sessions moved to a panel that slides out on demand.
- Console became a collapsible row beneath the main body.

### Removed
- Connect button from the bookmark row; double-click connects and mirrors.

## 1.0.29

### Added
- Bookmarks store the device serial as a fourth field (`name|ip|model|serial`). Two- and three-field lines still load.
- Window layouts keyed to the serial, and found under any of a device's names.
- Bookmarked devices keep their name when their IP changes.
- Serial filled in automatically when a device is seen over USB.

## 1.0.28

### Removed
- Migration from the settings files used before 1.0.16.

## 1.0.27

### Fixed
- Panels shifted by a few pixels whenever the console was toggled. Row heights are now fixed, so only the console row changes.

## 1.0.26

### Fixed
- Toolbar toggles still moved when the side panel opened or the window was resized.

## 1.0.25

### Changed
- Side panel split into Bookmarks and Settings tabs, giving bookmarks the full height. Dragging a device switches to the Bookmarks tab.

## 1.0.24

### Changed
- Console and side panel start collapsed. First run no longer opens the side panel.

## 1.0.23

### Changed
- Shorter reachability verdicts: `wireless ready`, `PC cannot reach this IP`, `no IP - phone WiFi off`.
- "Sessions" renamed **Active sessions**.

## 1.0.22

### Added
- Consent dialog before downloading scrcpy. Declining explains how to supply a copy manually.

### Changed
- Toolbar toggles no longer jump when the side panel opens.
- Hiding the console shrinks the window instead of stretching the panels.

### Removed
- Leftover dashboard autostart setting.

## 1.0.21

### Changed
- DeX resolution and DPI split into two independent editable fields, each with presets.

### Fixed
- Settings group label named the old settings file.

## 1.0.20

### Added
- Attribution in the source header, the executable's properties and the console banner.

## 1.0.19

### Added
- Application icon, embedded in the executable.

### Fixed
- Saved window positions were not applied on USB launches. A bookmarked phone now carries its bookmark name on every launch path.

## 1.0.18

### Added
- Console toggle.

### Changed
- Smaller minimum window size.

## 1.0.17

### Added
- **Route audio to PC** setting; turning it off launches with `--no-audio`.
- Console **Clear** button.

## 1.0.16

### Added
- Double-clicking a reachable USB device switches it to wireless through the cable before mirroring, so the cable can be removed.

### Changed
- Settings, last target and window positions consolidated into `pref.ini`, migrating and removing the three older files.
- The unreachable message names access-point client isolation as a possible cause.

## 1.0.15

### Fixed
- Sessions missing from the list, and kills unreliable, for mirrors launched with a hidden console. Window titles are now read directly from the desktop.
- New mirrors appeared only after a manual refresh.

## 1.0.14

### Added
- **Kill selected**, **Kill device** and **Kill all** (with confirmation).
- **Save window pos** for mirror sessions.
- **Reconnect last**, remembered across restarts.

## 1.0.13

### Fixed
- An edited bookmark model reverted on the next refresh. Refresh now fills the model only when it is empty.

## 1.0.12

### Added
- Route selection for bookmark launches: existing wireless connection, then wireless if reachable, then USB matched by IP, then USB matched by model — updating a stale bookmark IP.

## 1.0.11

### Changed
- Version numbering moved to 1.0.x.

### Added
- Mirror and DeX with nothing selected open a target picker.

### Fixed
- Double-clicking a bookmark or device did not always act on the row under the cursor.

## 0.10.0

### Changed
- Double-click launches: a device mirrors, a bookmark connects then mirrors.
- A device counts as reachable if it answers a ping, not only by subnet. The PC's own addresses are printed at startup.

### Added
- Bookmark right-click menu: Connect, Connect + mirror, Edit name, Edit IP, Edit model, Delete.

### Removed
- **Go wireless** button; connecting now switches to wireless automatically.

## 0.9.0

### Changed
- Bookmarks edited in place, one cell at a time, with validation per field.

### Removed
- Edit button.

## 0.8.1

### Changed
- Bookmark names accept spaces.

## 0.8.0

### Added
- Comment column explaining each device's wireless verdict.
- Model column for bookmarks, captured when bookmarking and filled in from connected devices.

### Changed
- Edit renames only.

### Fixed
- Edit button clipped by a button strip that was too short.

## 0.7.0

### Added
- IP colour verdict: green for the same network, red for a different one, grey for no IP.
- Edit button for bookmarks.

### Changed
- Dragging a device onto the bookmarks, or pressing Bookmark, saves immediately with a generated name. Duplicate IPs are refused.

## 0.6.0

### Added
- IP column for USB devices, read over the cable.
- Bookmark button on device rows.
- Connecting a bookmark switches to wireless through a matching USB cable when needed.

### Fixed
- Drops onto the bookmark list did not register.

## 0.5.2

### Changed
- Panel expander fixed to the toolbar's right edge.
- Dragging a device opens the side panel during the drag.

## 0.5.1

### Changed
- Archive extraction handled by PowerShell, so builds need only the default references.

## 0.5.0

### Changed
- Output panel renamed **Console**, echoing every adb and scrcpy command with its output.
- Bookmarks and Settings share a single `>>` expander.

## 0.4.0

### Added
- First-run progress window with real download percentage.
- Single-instance lock.

## 0.3.1

### Added
- Version number shown in the title bar and console.

## 0.3.0

### Changed
- Standalone application: dependency download, the connect ladder, USB promote, hidden-console launch, virtual display slots, sessions and kills all moved into the program. The batch manager is no longer required.

## 0.2.0

### Changed
- Sessions shown as separate Device and Role columns.

## 0.1.0

### Added
- First release: a WinForms interface with Devices, Bookmarks, Sessions and Settings panels, driving the batch manager, and compiled with the compiler built into Windows.
