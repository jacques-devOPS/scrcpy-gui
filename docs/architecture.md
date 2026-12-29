# How it works: module map

What each part of the code does, where it lives and who calls it. Facts read from the code,
not designs. Read at `e27fdcc` (v1.1.55), corrected for #22 and #26. Methods are named, not
numbered, so the map holds as lines move. When a pull request changes a module, it corrects
that module's section here.
Words as in `docs/glossary.md`; user-visible behaviour in `docs/behaviour.md`.

## Files

| Path | Lines | Role |
|---|---|---|
| `scrcpy-gui.cs` | 3,112 | `AppVersion`, `ProgressForm`, `MainForm`: everything except Files |
| `FileExplorer.cs` | 1,649 | `ShellIcon`, `ShellIconCache`, `FileExplorerForm`: the Files window |
| `build-gui.bat` / `build-gui.sh` | | Build both executables (Windows `csc` / Mono `mcs`) |
| `build-msi.bat`, `scrcpy-gui.wxs` | | MSI installer, WiX v5; reads the version from `AppVersion` |
| `.github/workflows/build.yml` | | Builds every pull request on Windows |

## Builds and data folder

- One source, two executables: portable `scrcpy-gui.exe` (data beside the exe) and
  `scrcpy-gui-profile.exe`, compiled with `PROFILE_BUILD` (data in `%APPDATA%\scrcpyGUI`).
  The MSI installs the profile build. `baseDir` is set in the `MainForm` constructor.
- `ResolveTool` looks for scrcpy and adb in `baseDir`, then on `PATH`.
- Version: `AppVersion.GuiVersion` is the only place.

## Files on disk (in the data folder)

| File | Format | Read / written by |
|---|---|---|
| `bookmarks.txt` | One line per bookmark: `name|ip[|model[|serial]]` | `BmLoadLocked`; `BmSave` writes a temp file and swaps it in, 3 tries |
| `pref.ini` | `[settings]`, `[last]`, `[geometry]`, `[crop]` | `LoadPref`; `WritePref` rewrites the whole file; a failure is logged and returned, so Save settings and Save layout do not report success |
| `scrcpy-auto.zip`, `temp_extract_*` | Download and extraction scratch | `DownloadDeps`, deleted after |

`[settings]` keys: `use_console`, `dex_resolution`, `dex_dpi`, `session_mode`, `audio`,
`aspect_lock`, `render_fit`, `forward_clicks`, `dex_flex`, `dex_hide_ime`, `hwdec`, `update_check`.
`[geometry]`: `<key>=--window-x=… --window-y=… --window-width=… --window-height=…`, key from
`GeomKey`, DeX keys end in `|DeX`. `[crop]`: `<key>=W:H:X:Y`.

## `scrcpy-gui.cs` by area

| Area | Methods (lines) |
|---|---|
| Entry and window | `Main` single-instance mutex; constructor; `BuildUi` (307 lines: every control and every button handler); `UpdateSidePanel`, `PositionToolbarToggles`, `UpdateConsoleVisibility`; small builders `MakeGroup`, `MakeList`, `MakeBtn` |
| Platform and tool paths | `IsWindows`, `FindOnPath`, `ResolveTool`, `ResolveToolPaths`, `ToolNamesText`, `CanAutoDownloadDeps`, `ManualInstallText` |
| Start-up | `OnFormLoad` (100 lines): data folder check, first-run note, bookmarks, dependency check and download consent on a thread, then refresh and monthly update check |
| Dependencies and updates | `DepsNeeded`, `DownloadDeps` ×2; `UpdateCheckDue`, `ParseVer`, `LocalScrcpyVersion`, `ScrcpyVersionFrom` (`DepsNeeded` stores the version it reads in `scrcpyVersion`; `DexArgs` and `IdleStatus` read it), `CheckForUpdate`, `OfferUpdate`, `RunUpdate`; `ExtractZip` (via PowerShell), `FetchLatestTag` (GitHub API, 10 s) |
| Running tools | `RunTool`, `LogTool`, `Adb`; `AdbBytes` |
| Devices and network | `ListDevices` (one thread per device), `ConnectedSerials`, `ProbeDevice`, `ReachableAll` (one thread per IP), `Reachable` (ping 1.5 s), `SameSubnet`, `DetectIp` (wlan0, then tun0), `LogPcSubnets` |
| Connecting | `TcpConnect`, `Acquire` (codes 0 / 3 unreachable / 4 refused), `ExplainAcquire`, `AcquireSmart`, `Promote`; `ResolveLaunchSerial`: the reach steps R1–R6 |
| Launching | `LaunchScrcpy`: builds every scrcpy command line and watches the first 2.5 s; `ModeArgs`, `DexArgs`; `LaunchSelected`; `PickTarget`; `MirrorBookmark`; `OnConnectAll`; `RecordLast`, `ReconnectLast` |
| Sessions and kill | `Sessions`, `WinText`, `VdFreeSlot`, `KillByTitle`, `KillSession`, `KillLabel`, `KillAll`, `EndScrcpy` (logs a kill that fails), `ScrcpyProcs`; `OnKillSelectedSession`, `OnKillDevice` |
| Layout | `SaveAllGeometry`, `FlashSave`, `SaveGeometryFor`; `GeomKey` |
| Bookmarks | `BmLoad`, `BmLoadLocked`, `BmSave`, `BmUpdate`, `BmNameValid`, `IpValid`, `BmAdd` ×2, `BmLabelForIp`, `LabelForDevice`, `BmLabelForSerial`; list painting `PaintBookmarks` ×2 … `FitBookmarkColumns`; `OnBmAdd`, `BuildBmContextMenu`, `OnBmMouseDoubleClick`, `OnBmConnectMirror`, edit in place `BmBeginEdit` / `OnBmEditKey` / `BmEditCommit`, `OnBmRemove`; drag and drop `OnDeviceItemDrag`, `OnBmDragEnter`, `OnBmDragDrop`, `OnBookmarkDevice`, `BookmarkDevice`, `AutoName` |
| Background work and status | `RunBg`, `ShowIdleOrBusy`, `SetBusy`, `IdleStatus` (idle text with `scrcpyVersion`), `AppendOutput`, `LogLine`, `UpdateAdbStatus` |
| Refresh | `RefreshAll` (125 lines): devices, bookmark model/serial update, layout key moves, sessions, reachability, then repaint; `EndRefresh` |
| Settings | `LoadPref`, `WritePref`, `OnSaveSettings` |
| Crop | `OnBmCrop`, `CropDialogAndApply`, `CropDialog`, `ParseCrop` |
| Files entry | `OpenFiles` |
| Dialogs | `Prompt` |

## `FileExplorer.cs` by area

| Area | Methods (lines) |
|---|---|
| Shell icons | `ShellIcon.Get` (Win32 `SHGetFileInfo`); `ShellIconCache` |
| Window | constructor, `Connected`, `BuildUi` (179 lines, includes all drag and drop wiring), `NavBtn`, `MakePane`, `FitColumns`, `DragAccept` |
| Navigation | `FillLocalPlaces`, `FillDevPlaces`, history `PushHist` … `DevFwd`, `NavigateLocal`, `NavigateDevice` (`ls -la` on a thread), `ParseLs`, `ParentDir`, `CurDevDir` |
| Menus and file actions | `SelectOnRightClick`, `BuildLocalMenu`, `BuildDevMenu`, `CopyPaths`, `Prompt`, `ValidName`, `NewFolderLocal`, `NewFolderDevice`, `DeleteLocal`, `DeleteDevice` |
| Drag out to Explorer | `MakeDropMarker`, `WatchForDrop` (watches every fixed and removable drive), `StopDropWatch`, `DeleteSoon` |
| Transfer queue | `XferItem`; `StartPull` ×3, `StartPush` ×2, `CancelXfer`, `Enqueue`, `ResolveConflicts`, `MakeUnique`, `RemoteDir`, `RemoteEntry`, `LocalDate`, `Describe`, `AskConflict`, `XferWorker`, `RunQueue`, `FinishSession`, `RemoteSize`, `LocalSize` |
| Running adb | `RunAdbStream`, `Drain`, `RunAdb`; quoting `ShQ`, `Sh`, `Arg` |
| Status | `SetBusy`, `SetXfer`, `SetStatus`, `FmtSize`, `FmtTime`, `LastLine`, `UI`, `NameOf` |

## Ways a process is started

Five separate pieces of code, each with its own timeout and error handling.

| Method | File | Timeout | Output | Errors | Used for |
|---|---|---|---|---|---|
| `RunTool` / `Adb` | scrcpy-gui.cs | 15 s (`Adb`), caller-set otherwise | stdout + stderr as one string, echoed to the console | `null` on any failure or timeout | every adb call in the main window; `scrcpy --version`; PowerShell unzip |
| `AdbBytes` | scrcpy-gui.cs | 15 s | raw bytes | `null` | crop screenshot |
| `LaunchScrcpy` | scrcpy-gui.cs | none (window stays open) | none | exit code logged if non-zero within 2.5 s | every scrcpy window |
| `RunAdb` | FileExplorer.cs | **none** | stdout and stderr separately | exit code; exceptions not caught | Files: `ls`, `mkdir`, `rm`, `stat`, `du` |
| `RunAdbStream` | FileExplorer.cs | none; killed by Cancel | text | exit code; exceptions not caught | Files: `pull`, `push` |

## Windows-only code

| Where | What | On Linux today |
|---|---|---|
| scrcpy-gui.cs | `user32.dll`: `FindWindow`, `GetWindowRect`, `EnumWindows`, `GetWindowText`, `GetWindowTextLength`, `IsWindowVisible`, `GetWindowThreadProcessId` | `Sessions` and `KillByTitle` return early; `SaveGeometryFor` is never reached (no sessions listed) |
| scrcpy-gui.cs `ExtractZip` | PowerShell `ZipFile` | not reached: no auto-download on Linux |
| FileExplorer.cs | `shell32.dll` `SHGetFileInfo`, `user32.dll` `DestroyIcon` | no icons |
| FileExplorer.cs `BuildUi`, `WatchForDrop` | drag to Explorer through drive watchers | drags stay inside the window |
| FileExplorer.cs `OnLocalActivate` | `Process.Start(file)` opens with the Windows program | untested |

`IsWindows()` is written twice, `MainForm` and `ShellIcon`, and a third check is inline in `FileExplorerForm.BuildUi`.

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
  `renderFitCached`, `useConsoleCached`). Flex, Hide on-screen keyboard in DeX, resolution and dpi are read from the controls
  directly (`DexArgs`, on the UI thread). `scrcpyVersion` is written by the start-up and
  update threads (`DepsNeeded`) before `depsReady`, and read by `DexArgs`.
- Fixed waits: 0.7 s before the refresh after a launch (`RunBg`), 0.4 s between Mirror all
  launches, 1 s between IP polls in `Promote` (8 tries), 2.5 s launch watch, 150 ms `BmSave`
  retry, 0.4 s Files progress poll, 250 ms `DeleteSoon` retry, 15 s drag-out watch.

## Found while reading (input for phase 3)

Unused and unreachable code and the stale header were removed in #22. Since #26, every empty
`catch { }` says on its line, or the line above, why ignoring the failure is safe; the rest log it.

| What | Where |
|---|---|
| Duplicated | platform check (three copies); `Prompt` (one per file); IP checks `IpValid` (Add) and `IPAddress.TryParse` (Edit IP); "`[label] role`" title built in four places |
| Methods over 60 lines | `BuildUi` 307, `RefreshAll` 125, `OnFormLoad` 100, `LoadPref` 84, `DownloadDeps` 83, `LaunchSelected` 74, `CropDialog` 65; Files: `BuildUi` 179, `ResolveConflicts` 82, `RunQueue` 77 |
