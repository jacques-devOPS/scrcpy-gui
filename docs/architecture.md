# How it works: module map

What each part of the code does, where it lives and who calls it. Facts read from the code,
not designs. Everything here was read at `e27fdcc` (v1.1.55); line numbers refer to that
commit. When a pull request changes a module, it corrects that module's section here.
Words as in `docs/glossary.md`; user-visible behaviour in `docs/behaviour.md`.

## Files

| Path | Lines | Role |
|---|---|---|
| `scrcpy-gui.cs` | 3,136 | `AppVersion`, `ProgressForm`, `MainForm`: everything except Files |
| `FileExplorer.cs` | 1,652 | `ShellIcon`, `ShellIconCache`, `FileExplorerForm`: the Files window |
| `build-gui.bat` / `build-gui.sh` | | Build both executables (Windows `csc` / Mono `mcs`) |
| `build-msi.bat`, `scrcpy-gui.wxs` | | MSI installer, WiX v5; reads the version from `AppVersion` |
| `.github/workflows/build.yml` | | Builds every pull request on Windows |

## Builds and data folder

- One source, two executables: portable `scrcpy-gui.exe` (data beside the exe) and
  `scrcpy-gui-profile.exe`, compiled with `PROFILE_BUILD` (data in `%APPDATA%\scrcpyGUI`).
  The MSI installs the profile build. `baseDir` is set in the `MainForm` constructor (219–244).
- `ResolveTool` (670–685) looks for scrcpy and adb in `baseDir`, then on `PATH`.
- Version: `AppVersion.GuiVersion` (line 59) is the only place.

## Files on disk (in the data folder)

| File | Format | Read / written by |
|---|---|---|
| `bookmarks.txt` | One line per bookmark: `name|ip[|model[|serial]]` | `BmLoadLocked` (1639–1656); `BmSave` (1658–1695) writes a temp file and swaps it in, 3 tries |
| `pref.ini` | `[settings]`, `[last]`, `[geometry]`, `[crop]` | `LoadPref` (2822–2903); `WritePref` (2906–2932) rewrites the whole file, errors ignored |
| `scrcpy-auto.zip`, `temp_extract_*` | Download and extraction scratch | `DownloadDeps` (846–927), deleted after |

`[settings]` keys: `use_console`, `dex_resolution`, `dex_dpi`, `session_mode`, `audio`,
`aspect_lock`, `render_fit`, `forward_clicks`, `dex_flex`, `hwdec`, `update_check`.
`[geometry]`: `<key>=--window-x=… --window-y=… --window-width=… --window-height=…`, key from
`GeomKey`, DeX keys end in `|DeX`. `[crop]`: `<key>=W:H:X:Y`.

## `scrcpy-gui.cs` by area

| Area | Methods (lines) |
|---|---|
| Entry and window | `Main` (201–217) single-instance mutex; constructor (219–244); `BuildUi` (247–548, 302 lines: every control and every button handler); `UpdateSidePanel`, `PositionToolbarToggles`, `UpdateConsoleVisibility` (550–643); small builders `MakeGroup`, `MakeList`, `MakeBtn` |
| Platform and tool paths | `IsWindows`, `FindOnPath`, `ResolveTool`, `ResolveToolPaths`, `ToolNamesText`, `CanAutoDownloadDeps`, `ManualInstallText` (647–722) |
| Start-up | `OnFormLoad` (725–825, 101 lines): first-run note, bookmarks, dependency check and download consent on a thread, then refresh and monthly update check |
| Dependencies and updates | `DepsNeeded`, `CheckOnly`, `DownloadDeps` ×2 (828–927); `UpdateCheckDue`, `ParseVer`, `LocalScrcpyVersion`, `CheckForUpdate`, `OfferUpdate`, `RunUpdate` (932–1080); `ExtractZip` (via PowerShell), `FetchLatestTag` (GitHub API, 10 s) |
| Running tools | `RunTool` (1123–1150), `LogTool`, `Adb` (1168); `AdbBytes` (3090–3109) |
| Devices and network | `ListDevices` (1173–1195, one thread per device), `ConnectedSerials`, `ProbeDevice`, `ReachableAll` (one thread per IP), `Reachable` (ping 1.5 s), `SameSubnet`, `DetectIp` (wlan0, then tun0), `LogPcSubnets` (1880–1904) |
| Connecting | `TcpConnect`, `Acquire` (codes 0 / 3 unreachable / 4 refused), `ExplainAcquire`, `AcquireSmart`, `Promote` (1300–1400); `ResolveLaunchSerial` (2520–2571): the reach steps R1–R6 |
| Launching | `LaunchScrcpy` (1404–1447): builds every scrcpy command line and watches the first 2.5 s; `ModeArgs`, `DexArgs` (2162–2174); `LaunchSelected` (2235–2308); `PickTarget` (2312–2363); `MirrorBookmark` (2581–2594); `OnConnectAll` (2393–2429); `RecordLast`, `ReconnectLast` (2597–2641) |
| Sessions and kill | `Sessions` (1550–1570), `WinText`, `VdFreeSlot`, `KillByTitle`, `KillSession`, `KillLabel`, `KillAll`, `ScrcpyProcs` (1544–1627); `OnKillSelectedSession`, `OnKillDevice` |
| Layout | `SaveAllGeometry`, `FlashSave`, `SaveGeometryFor` (1467–1542); `GeomKey` (1794–1806) |
| Bookmarks | `BmLoad`, `BmLoadLocked`, `BmSave`, `BmUpdate`, `BmNameValid`, `IpValid`, `BmAdd` ×3, `BmLabelForIp`, `LabelForDevice`, `BmLabelForSerial` (1634–1788); list painting `PaintBookmarks` ×2 … `FitBookmarkColumns` (2050–2159); `OnBmAdd`, `BuildBmContextMenu`, `OnBmMouseDoubleClick`, `OnBmConnectMirror`, edit in place `BmBeginEdit` / `OnBmEditKey` / `BmEditCommit`, `OnBmRemove` (2434–2734); drag and drop `OnDeviceItemDrag`, `OnBmDragEnter`, `OnBmDragDrop`, `OnBookmarkDevice`, `BookmarkDevice`, `AutoName` (2737–2818) |
| Background work and status | `RunBg` (1810–1853), `ShowIdleOrBusy`, `SetBusy`, `AppendOutput`, `LogLine` (1450–1463), `UpdateAdbStatus` |
| Refresh | `RefreshAll` (1914–2037, 124 lines): devices, bookmark model/serial update, layout key moves, sessions, reachability, then repaint; `EndRefresh` |
| Settings | `LoadPref`, `WritePref`, `OnSaveSettings` (2822–2962) |
| Crop | `OnBmCrop` (2968–2998), `CropDialogAndApply`, `CropDialog` (3015–3079), `ParseCrop` |
| Files entry | `OpenFiles` (2179–2218) |
| Dialogs | `Prompt` ×2 (3112–3134) |

## `FileExplorer.cs` by area

| Area | Methods (lines) |
|---|---|
| Shell icons | `ShellIcon.Get` (57–73, Win32 `SHGetFileInfo`); `ShellIconCache` (77–126) |
| Window | constructor (178–208), `Connected` (211–218), `BuildUi` (221–399, 179 lines, includes all drag and drop wiring), `NavBtn`, `MakePane`, `FitColumns`, `DragAccept` |
| Navigation | `FillLocalPlaces`, `FillDevPlaces`, history `PushHist` … `DevFwd`, `NavigateLocal` (504–541), `NavigateDevice` (583–635, `ls -la` on a thread), `ParseLs` (671–717), `ParentDir`, `CurDevDir` |
| Menus and file actions | `SelectOnRightClick`, `BuildLocalMenu`, `BuildDevMenu`, `CopyPaths`, `Prompt`, `ValidName`, `NewFolderLocal`, `NewFolderDevice`, `DeleteLocal`, `DeleteDevice` (721–877) |
| Drag out to Explorer | `MakeDropMarker`, `WatchForDrop` (899–933, watches every fixed and removable drive), `StopDropWatch`, `DeleteSoon` |
| Transfer queue | `XferItem`; `StartPull` ×3, `StartPush` ×2, `CancelXfer`, `Enqueue` (1037–1078), `ResolveConflicts` (1085–1166), `MakeUnique`, `RemoteDir`, `RemoteEntry`, `LocalDate`, `Describe`, `AskConflict` (1223–1274), `XferWorker`, `RunQueue` (1302–1378), `FinishSession` (1382–1433), `RemoteSize`, `LocalSize` |
| Running adb | `RunAdbStream` (1505–1535), `Drain`, `RunAdb` (1597–1622); quoting `ShQ`, `Sh`, `Arg` |
| Status | `SetBusy`, `SetXfer`, `SetStatus`, `FmtSize`, `FmtTime`, `LastLine`, `UI`, `NameOf` |

## Ways a process is started

Five separate pieces of code, each with its own timeout and error handling.

| Method | File | Timeout | Output | Errors | Used for |
|---|---|---|---|---|---|
| `RunTool` / `Adb` | scrcpy-gui.cs 1123 | 15 s (`Adb`), caller-set otherwise | stdout + stderr as one string, echoed to the console | `null` on any failure or timeout | every adb call in the main window; `scrcpy --version`; PowerShell unzip |
| `AdbBytes` | scrcpy-gui.cs 3090 | 15 s | raw bytes | `null` | crop screenshot |
| `LaunchScrcpy` | scrcpy-gui.cs 1404 | none (window stays open) | none | exit code logged if non-zero within 2.5 s | every scrcpy window |
| `RunAdb` | FileExplorer.cs 1597 | **none** | stdout and stderr separately | exit code; exceptions not caught | Files: `ls`, `mkdir`, `rm`, `stat`, `du` |
| `RunAdbStream` | FileExplorer.cs 1505 | none; killed by Cancel | text; its live-chunk callback is always `null` | exit code; exceptions not caught | Files: `pull`, `push` |

## Windows-only code

| Where | What | On Linux today |
|---|---|---|
| scrcpy-gui.cs 177–193 | `user32.dll`: `FindWindow`, `GetWindowRect`, `EnumWindows`, `GetWindowText`, `GetWindowTextLength`, `IsWindowVisible`, `GetWindowThreadProcessId` | `Sessions` and `KillByTitle` return early; `SaveGeometryFor` is never reached (no sessions listed) |
| scrcpy-gui.cs `ExtractZip` | PowerShell `ZipFile` | not reached: no auto-download on Linux |
| FileExplorer.cs 36–41 | `shell32.dll` `SHGetFileInfo`, `user32.dll` `DestroyIcon` | no icons |
| FileExplorer.cs `BuildUi`, `WatchForDrop` | drag to Explorer through drive watchers | drags stay inside the window |
| FileExplorer.cs `OnLocalActivate` | `Process.Start(file)` opens with the Windows program | untested |

`IsWindows()` is written twice, `MainForm` (647) and `ShellIcon` (49), and a third check is inline in `FileExplorerForm.BuildUi` (341).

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

| What | Where |
|---|---|
| Never called | `DeviceListed` (2221–2228); `BmAdd(name, ip, model)` overload (1742) |
| Never reached | `OpenFiles` device-row branch (2182–2187, 2216–2217): only `OpenFiles(true)` is called |
| Does nothing | `CheckOnly` (836) returns true; `Prompt(label, initial)` is only called with `""` |
| Duplicated | platform check (three copies); `Prompt` (one per file); IP checks `IpValid` (Add) and `IPAddress.TryParse` (Edit IP); "`[label] role`" title built in four places |
| Empty `catch { }` | 24 in `scrcpy-gui.cs`, 14 in `FileExplorer.cs` |
| Methods over 60 lines | `BuildUi` 302, `RefreshAll` 124, `OnFormLoad` 101, `LoadPref` 82, `DownloadDeps` 82, `LaunchSelected` 74, `CropDialog` 65; Files: `BuildUi` 179, `ResolveConflicts` 82, `RunQueue` 77 |
| Stale header | `scrcpy-gui.cs` lines 15–30 describe the batch-file "engine" and "VBS retired" |
