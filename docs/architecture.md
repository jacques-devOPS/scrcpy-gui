# How it works: module map

What each part of the code does, where it lives and who calls it. Facts read from the code,
not designs. Everything here was read at `e27fdcc` (v1.1.55); line numbers refer to `81caea1`
(after #22). When a pull request changes a module, it corrects that module's section here.
Words as in `docs/glossary.md`; user-visible behaviour in `docs/behaviour.md`.

## Files

| Path | Lines | Role |
|---|---|---|
| `scrcpy-gui.cs` | 3,088 | `AppVersion`, `ProgressForm`, `MainForm`: everything except Files |
| `FileExplorer.cs` | 1,650 | `ShellIcon`, `ShellIconCache`, `FileExplorerForm`: the Files window |
| `build-gui.bat` / `build-gui.sh` | | Build both executables (Windows `csc` / Mono `mcs`) |
| `build-msi.bat`, `scrcpy-gui.wxs` | | MSI installer, WiX v5; reads the version from `AppVersion` |
| `.github/workflows/build.yml` | | Builds every pull request on Windows |

## Builds and data folder

- One source, two executables: portable `scrcpy-gui.exe` (data beside the exe) and
  `scrcpy-gui-profile.exe`, compiled with `PROFILE_BUILD` (data in `%APPDATA%\scrcpyGUI`).
  The MSI installs the profile build. `baseDir` is set in the `MainForm` constructor (204–229).
- `ResolveTool` (655–670) looks for scrcpy and adb in `baseDir`, then on `PATH`.
- Version: `AppVersion.GuiVersion` (line 44) is the only place.

## Files on disk (in the data folder)

| File | Format | Read / written by |
|---|---|---|
| `bookmarks.txt` | One line per bookmark: `name|ip[|model[|serial]]` | `BmLoadLocked` (1620–1637); `BmSave` (1639–1676) writes a temp file and swaps it in, 3 tries |
| `pref.ini` | `[settings]`, `[last]`, `[geometry]`, `[crop]` | `LoadPref` (2776–2857); `WritePref` (2860–2886) rewrites the whole file, errors ignored |
| `scrcpy-auto.zip`, `temp_extract_*` | Download and extraction scratch | `DownloadDeps` (827–908), deleted after |

`[settings]` keys: `use_console`, `dex_resolution`, `dex_dpi`, `session_mode`, `audio`,
`aspect_lock`, `render_fit`, `forward_clicks`, `dex_flex`, `hwdec`, `update_check`.
`[geometry]`: `<key>=--window-x=… --window-y=… --window-width=… --window-height=…`, key from
`GeomKey`, DeX keys end in `|DeX`. `[crop]`: `<key>=W:H:X:Y`.

## `scrcpy-gui.cs` by area

| Area | Methods (lines) |
|---|---|
| Entry and window | `Main` (186–202) single-instance mutex; constructor (204–229); `BuildUi` (232–533, 302 lines: every control and every button handler); `UpdateSidePanel`, `PositionToolbarToggles`, `UpdateConsoleVisibility` (535–628); small builders `MakeGroup`, `MakeList`, `MakeBtn` |
| Platform and tool paths | `IsWindows`, `FindOnPath`, `ResolveTool`, `ResolveToolPaths`, `ToolNamesText`, `CanAutoDownloadDeps`, `ManualInstallText` (632–707) |
| Start-up | `OnFormLoad` (710–808, 99 lines): first-run note, bookmarks, dependency check and download consent on a thread, then refresh and monthly update check |
| Dependencies and updates | `DepsNeeded`, `DownloadDeps` ×2 (811–908); `UpdateCheckDue`, `ParseVer`, `LocalScrcpyVersion`, `CheckForUpdate`, `OfferUpdate`, `RunUpdate` (913–1061); `ExtractZip` (via PowerShell), `FetchLatestTag` (GitHub API, 10 s) |
| Running tools | `RunTool` (1104–1131), `LogTool`, `Adb` (1149); `AdbBytes` (3044–3063) |
| Devices and network | `ListDevices` (1154–1176, one thread per device), `ConnectedSerials`, `ProbeDevice`, `ReachableAll` (one thread per IP), `Reachable` (ping 1.5 s), `SameSubnet`, `DetectIp` (wlan0, then tun0), `LogPcSubnets` (1859–1883) |
| Connecting | `TcpConnect`, `Acquire` (codes 0 / 3 unreachable / 4 refused), `ExplainAcquire`, `AcquireSmart`, `Promote` (1281–1381); `ResolveLaunchSerial` (2474–2525): the reach steps R1–R6 |
| Launching | `LaunchScrcpy` (1385–1428): builds every scrcpy command line and watches the first 2.5 s; `ModeArgs`, `DexArgs` (2141–2153); `LaunchSelected` (2189–2262); `PickTarget` (2266–2317); `MirrorBookmark` (2535–2548); `OnConnectAll` (2347–2383); `RecordLast`, `ReconnectLast` (2551–2595) |
| Sessions and kill | `Sessions` (1531–1551), `WinText`, `VdFreeSlot`, `KillByTitle`, `KillSession`, `KillLabel`, `KillAll`, `ScrcpyProcs` (1525–1608); `OnKillSelectedSession`, `OnKillDevice` |
| Layout | `SaveAllGeometry`, `FlashSave`, `SaveGeometryFor` (1448–1523); `GeomKey` (1773–1785) |
| Bookmarks | `BmLoad`, `BmLoadLocked`, `BmSave`, `BmUpdate`, `BmNameValid`, `IpValid`, `BmAdd` ×2, `BmLabelForIp`, `LabelForDevice`, `BmLabelForSerial` (1615–1767); list painting `PaintBookmarks` ×2 … `FitBookmarkColumns` (2029–2138); `OnBmAdd`, `BuildBmContextMenu`, `OnBmMouseDoubleClick`, `OnBmConnectMirror`, edit in place `BmBeginEdit` / `OnBmEditKey` / `BmEditCommit`, `OnBmRemove` (2388–2688); drag and drop `OnDeviceItemDrag`, `OnBmDragEnter`, `OnBmDragDrop`, `OnBookmarkDevice`, `BookmarkDevice`, `AutoName` (2691–2772) |
| Background work and status | `RunBg` (1789–1832), `ShowIdleOrBusy`, `SetBusy`, `AppendOutput`, `LogLine` (1431–1444), `UpdateAdbStatus` |
| Refresh | `RefreshAll` (1893–2016, 124 lines): devices, bookmark model/serial update, layout key moves, sessions, reachability, then repaint; `EndRefresh` |
| Settings | `LoadPref`, `WritePref`, `OnSaveSettings` (2776–2916) |
| Crop | `OnBmCrop` (2922–2952), `CropDialogAndApply`, `CropDialog` (2969–3033), `ParseCrop` |
| Files entry | `OpenFiles` (2157–2182) |
| Dialogs | `Prompt` (3066–3086) |

## `FileExplorer.cs` by area

| Area | Methods (lines) |
|---|---|
| Shell icons | `ShellIcon.Get` (57–73, Win32 `SHGetFileInfo`); `ShellIconCache` (77–126) |
| Window | constructor (178–206), `Connected` (209–216), `BuildUi` (219–397, 179 lines, includes all drag and drop wiring), `NavBtn`, `MakePane`, `FitColumns`, `DragAccept` |
| Navigation | `FillLocalPlaces`, `FillDevPlaces`, history `PushHist` … `DevFwd`, `NavigateLocal` (502–539), `NavigateDevice` (581–633, `ls -la` on a thread), `ParseLs` (669–715), `ParentDir`, `CurDevDir` |
| Menus and file actions | `SelectOnRightClick`, `BuildLocalMenu`, `BuildDevMenu`, `CopyPaths`, `Prompt`, `ValidName`, `NewFolderLocal`, `NewFolderDevice`, `DeleteLocal`, `DeleteDevice` (719–875) |
| Drag out to Explorer | `MakeDropMarker`, `WatchForDrop` (897–931, watches every fixed and removable drive), `StopDropWatch`, `DeleteSoon` |
| Transfer queue | `XferItem`; `StartPull` ×3, `StartPush` ×2, `CancelXfer`, `Enqueue` (1035–1076), `ResolveConflicts` (1083–1164), `MakeUnique`, `RemoteDir`, `RemoteEntry`, `LocalDate`, `Describe`, `AskConflict` (1221–1272), `XferWorker`, `RunQueue` (1300–1376), `FinishSession` (1380–1431), `RemoteSize`, `LocalSize` |
| Running adb | `RunAdbStream` (1503–1533), `Drain`, `RunAdb` (1595–1620); quoting `ShQ`, `Sh`, `Arg` |
| Status | `SetBusy`, `SetXfer`, `SetStatus`, `FmtSize`, `FmtTime`, `LastLine`, `UI`, `NameOf` |

## Ways a process is started

Five separate pieces of code, each with its own timeout and error handling.

| Method | File | Timeout | Output | Errors | Used for |
|---|---|---|---|---|---|
| `RunTool` / `Adb` | scrcpy-gui.cs 1104 | 15 s (`Adb`), caller-set otherwise | stdout + stderr as one string, echoed to the console | `null` on any failure or timeout | every adb call in the main window; `scrcpy --version`; PowerShell unzip |
| `AdbBytes` | scrcpy-gui.cs 3044 | 15 s | raw bytes | `null` | crop screenshot |
| `LaunchScrcpy` | scrcpy-gui.cs 1385 | none (window stays open) | none | exit code logged if non-zero within 2.5 s | every scrcpy window |
| `RunAdb` | FileExplorer.cs 1595 | **none** | stdout and stderr separately | exit code; exceptions not caught | Files: `ls`, `mkdir`, `rm`, `stat`, `du` |
| `RunAdbStream` | FileExplorer.cs 1503 | none; killed by Cancel | text; its live-chunk callback is always `null` | exit code; exceptions not caught | Files: `pull`, `push` |

## Windows-only code

| Where | What | On Linux today |
|---|---|---|
| scrcpy-gui.cs 162–178 | `user32.dll`: `FindWindow`, `GetWindowRect`, `EnumWindows`, `GetWindowText`, `GetWindowTextLength`, `IsWindowVisible`, `GetWindowThreadProcessId` | `Sessions` and `KillByTitle` return early; `SaveGeometryFor` is never reached (no sessions listed) |
| scrcpy-gui.cs `ExtractZip` | PowerShell `ZipFile` | not reached: no auto-download on Linux |
| FileExplorer.cs 36–41 | `shell32.dll` `SHGetFileInfo`, `user32.dll` `DestroyIcon` | no icons |
| FileExplorer.cs `BuildUi`, `WatchForDrop` | drag to Explorer through drive watchers | drags stay inside the window |
| FileExplorer.cs `OnLocalActivate` | `Process.Start(file)` opens with the Windows program | untested |

`IsWindows()` is written twice, `MainForm` (632) and `ShellIcon` (49), and a third check is inline in `FileExplorerForm.BuildUi` (339).

## Threads and shared state

- UI thread owns every control. Work runs on plain `Thread`s; results come back with
  `BeginInvoke` (main window; Files in places) or `UI()` (Files); the Files conflict
  prompt uses a blocking `Invoke`.
- `RunBg` allows one launch-type action at a time (`opBusy`, `opWhat`); kills skip the check.
  `RefreshAll` never overlaps: a second request sets `refreshAgain`.
- Locks: `bmLock` (bookmarks file), `prefLock` (settings, layouts, crops), `xferLock` and
  `activeProcs` (Files queue).
- Settings read by worker threads are copied into `volatile` fields when a tick changes
  (`audioOnCached`, `aspectLockCached`, `forwardClicksCached`, `hwDecCached`,
  `renderFitCached`, `useConsoleCached`). Flex, resolution and dpi are read from the controls
  directly (`DexArgs`, on the UI thread).
- Fixed waits: 0.7 s before the refresh after a launch (`RunBg`), 0.4 s between Mirror all
  launches, 1 s between IP polls in `Promote` (8 tries), 2.5 s launch watch, 150 ms `BmSave`
  retry, 0.4 s Files progress poll, 250 ms `DeleteSoon` retry, 15 s drag-out watch.

## Found while reading (input for phase 3)

Unused and unreachable code and the stale header were removed in #22.

| What | Where |
|---|---|
| Duplicated | platform check (three copies); `Prompt` (one per file); IP checks `IpValid` (Add) and `IPAddress.TryParse` (Edit IP); "`[label] role`" title built in four places |
| Empty `catch { }` | 24 in `scrcpy-gui.cs`, 14 in `FileExplorer.cs` |
| Methods over 60 lines | `BuildUi` 302, `RefreshAll` 124, `OnFormLoad` 99, `LoadPref` 82, `DownloadDeps` 82, `LaunchSelected` 74, `CropDialog` 65; Files: `BuildUi` 179, `ResolveConflicts` 82, `RunQueue` 77 |
