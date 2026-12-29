# Behaviour list

What the app does today, one check per action: do this, expect that. Read from the code at
`e27fdcc` (v1.1.55); words as in `docs/glossary.md`.

This is the hand-test list for every cleanup and refactor change: a pull request passes when
every check it touches still holds. Checks marked **Decided** or **Pending** were open
questions, settled with the maintainer on 2026-12-17; each links the issue that carries the
change.

## A. Start-up

| # | Do | Expect |
|---|---|---|
| A1 | Start the app while it is already running | Message "scrcpy GUI is already running"; the second copy closes. |
| A2 | First start, no `pref.ini` | Console: "First run: check the Settings tab. Defaults are active until saved." Defaults: lock aspect ratio on, hardware decoding on, window fit Letterbox, DeX 1920x1080 at 160 dpi, session mode default; every other tick off. |
| A3 | Start with scrcpy or adb missing (Windows) | Asks to download from github.com/Genymobile/scrcpy into the data folder. OK: progress window, latest release downloaded and extracted (v3.3.4 if GitHub cannot be asked). Cancel: message with manual steps, then the app closes. |
| A4 | Start with scrcpy or adb missing (Linux) | Message with package-manager steps; the app closes. |
| A5 | Download fails | Error "scrcpy/adb unavailable and download failed"; the window stays open. Actions that reach a phone (Mirror, DeX, Crop, Files, kills) answer "Dependencies not ready."; Refresh does nothing; Add, Edit, Delete, Save layout and Save settings still work. |
| A6 | Any start | Bookmarks appear at once from `bookmarks.txt`; then the device list fills; the console logs the PC's IPv4 addresses. |
| A7 | Start 30 days or more after the last update check | GitHub is asked for the latest scrcpy; a newer one is offered (see S4). Console: "Update check: scrcpy X is current." Offline: "Update check: could not reach GitHub.", not recorded, tried again next start. |
| A8 | Leave the app open | Top bar shows "ADB: running/stopped  scrcpy: N", updated every 5 s from the process list. |
| A9 | Start after a Mirror was opened in an earlier run | "Reconnect <name>" button in the top bar. |
| A10 | Start when the data folder cannot be created (profile build) | Console: "Data folder could not be created: <path>". |
| A11 | Any start, then leave the app idle | Status line "Ready - scrcpy <version>" (the installed scrcpy); after Check for scrcpy updates installs one, the new version; "Ready" alone when the version cannot be read. scrcpy unavailable (A5, or an update that fails and leaves it missing): "scrcpy not found". |

## B. Bookmarks tab

| # | Do | Expect |
|---|---|---|
| B1 | Double-click a bookmark | Reach the phone (R1–R6), then a Mirror window titled `[name] Mirror`. |
| B2 | Right-click a bookmark | Menu: Mirror, Crop..., DeX, Files, Edit name, Edit IP, Delete. |
| B3 | Right-click empty space in the list | Menu: Refresh, Mirror all, Add, Devices (opens or closes the Devices panel). |
| B4 | Add | Asks name, then IP. Name: anything except `|` or `"`; an existing name (any case) is refused. IP: four numbers 0–255. The add itself uses no adb; the list refresh after it does. |
| B5 | Edit name | Editable in place. Enter or clicking away saves, Esc cancels. Same rules as B4. |
| B6 | Edit IP | Editable in place. Any IPv4 accepted; a `:port` typed after it is dropped. **Decided:** same check as Add, #16. |
| B7 | Delete | Removed at once, no confirmation. **Decided:** ask first, #17. |
| B8 | Look at the colours | Blue: connected by USB. Green: by WiFi. Cyan: both. Bold: a scrcpy window is open for it. Matched on serial or IP. |
| B9 | Connect a bookmarked phone | Its Serial column fills in from adb. Model and serial are always overwritten by what adb reports at the bookmarked IP; name and IP are not (except R5). |
| B10 | Mirror all | Mirrors every bookmark in turn (0.4 s apart), skipping any whose name exactly matches an open Mirror window's label. Console: "N opened, N already running, N failed." |
| B11 | DeX button, a bookmark selected | Reach the phone (R1–R6), then a DeX window (D5). |
| B12 | DeX button, nothing selected | A picker lists every device and bookmark; the chosen one opens in DeX. |
| B13 | Console v / Console ^ | Shows or hides the console; the window grows or shrinks by 170 px. Clear empties it. |
| B14 | Rename a bookmark that has no serial yet | **Decided:** phase 4 stores layout and crop under the hardware serial only, which removes this case (#13). |
| B15 | Drop text onto the bookmark list | Text with four `|`-separated fields becomes a bookmark as in D6; anything else: "Drop rejected: …" in the console. Dragging over the tabs switches to Bookmarks. |

## R. Reaching a bookmarked phone

Used by Mirror, DeX, Crop and Files on a bookmark, by Mirror all and by Reconnect.

| # | Do | Expect |
|---|---|---|
| R1 | Phone already connected at `ip:5555` | That connection is used. |
| R2 | PC can ping the IP | `adb connect ip:5555` and a test command. If refused and a USB phone reports that IP, it is promoted through the cable, then connected. |
| R3 | `adb devices` gives no answer during R2 | The adb server is restarted once, then R2 is tried again. A refused connect alone never restarts it. |
| R4 | No WiFi route, a USB phone reports the bookmark's IP | The cable is used. Console: "Using the USB cable instead (serial …)". |
| R5 | No WiFi route, no USB phone with that IP, a USB phone with the bookmark's model | The cable is used and the bookmark's IP is replaced by the phone's current one ("Bookmark IP was stale"). **Decided:** match by hardware serial only, #18. |
| R6 | None of the above | Console: "No wireless route and no matching USB device attached." Nothing opens. |
| R7 | Start a second action while one runs | "Busy: <action> is still running. Try again when it finishes." Kill buttons always work. |

## D. Devices panel

| # | Do | Expect |
|---|---|---|
| D1 | Devices >> | A 700 px panel opens on the right and the window widens; "<< Devices" closes it. |
| D2 | Refresh | One row per adb device in the "device" state (unauthorised and offline phones are not listed): Type (USB/WIFI), Serial, Model, IP, Comment. A USB phone's IP comes from wlan0 (global address first), else tun0. Comment: grey "no IP - phone WiFi off", green "wireless ready" (same subnet or ping answers), red "PC cannot reach this IP". Failures, in the console and status line: "[adb serial] could not be read: <reason>" for one device, "Device list failed: <reason>" for the whole list, "Ping <ip> failed: <reason>". |
| D3 | Mirror, or double-click a row | WiFi row: mirrored. USB row whose IP is reachable: promoted to wireless, then mirrored over WiFi; if that fails, over the cable. Intended: wireless is preferred, the cable is the fallback. |
| D4 | Mirror or DeX display, nothing selected | The picker from B12. |
| D5 | DeX display | As D3, but a DeX window in the lowest free VD slot (`[label] VD1` to `VD3`). A fourth: "already runs 3 virtual displays. Close one first." |
| D6 | Bookmark, or drag a row onto the bookmark list | Saved with an automatic name: the serial for USB, the IP for WiFi; characters other than letters and digits become `-`; `-2`, `-3`… if taken. Refused if the row has no IP or the IP is already bookmarked. A USB row also stores the hardware serial. Bookmark button with no row selected: "Select a device first." |
| D7 | Look at Active sessions | Every visible window owned by `scrcpy.exe` whose title starts with `[`, as label and role. |
| D8 | Kill selected | That one window's scrcpy process ends. Kill selected or Kill device with no session row selected: "Select a session row." |
| D9 | Kill device | Every window whose title starts with `[label]` ends. |
| D10 | Kill all | Every `scrcpy.exe` ends. Confirmation asked only when more than one runs. Intended: Kill all is global. Whether it also restarts adb: #20. |
| D11 | Kill selected, Kill device, Kill all, or Crop closing a Mirror window, and a scrcpy cannot be ended | Console and status line: "Could not end scrcpy (process N): <reason>". A scrcpy that had already ended: no message. One ending at that very moment can still show "Access is denied". |

## M. Mirror and DeX windows

| # | Do | Expect |
|---|---|---|
| M1 | Open any window | Title `[label] role`. Label: the bookmark name when the serial or IP matches a bookmark, else the serial or IP. |
| M2 | Change a setting tick, then open a window | Used at once, saved or not: no audio unless "Route audio to PC"; `--no-window-aspect-ratio-lock` when unlocked; `--render-fit` unless Letterbox; `--mouse-bind=++++:bhsn` when forwarding clicks; `--hwdec=disabled` when hardware decoding is off; session mode no-timeout adds `--screen-off-timeout=2147483`, screen-off also `--turn-screen-off`. |
| M3 | Open a DeX window | `--new-display=<resolution>/<dpi>` from the Settings fields as currently typed, plus `--flex-display` when Flex is ticked and `--display-ime-policy=hide` when Hide on-screen keyboard in DeX is ticked; `--vd-desktop-mode` when the installed scrcpy is 5.2 or later (apps in floating windows on Android 17). **Pending:** #21. |
| M4 | scrcpy refuses to start | Within 2.5 s, console and status line: "scrcpy closed at once (exit code N). Tick "Show scrcpy console" in Settings and launch again to see the reason." |
| M5 | "Show scrcpy console" ticked | scrcpy starts with its own console window. |
| M6 | Open a Mirror after Save layout or Crop | Opens at the saved layout and with the saved crop (L4, C3). |
| M7 | Hide on-screen keyboard in DeX ticked, click a text box in a DeX window | No on-screen keyboard on the phone; the PC keyboard types into the box. A Mirror window and the phone's own screen still show the keyboard. |

## L. Save layout

| # | Do | Expect |
|---|---|---|
| L1 | Save layout with windows open | Position and size of every open Mirror window, and of one DeX window per phone (lowest slot), saved in `pref.ini` `[geometry]`: under the bookmark's hardware serial when known, else the bookmark name, else the window's label (a phone with no bookmark); DeX with `|DeX` added. |
| L2 | Look at the button | Shows "Saved N", "None open" or "Not saved" for about 1.8 s; the status line keeps the message. `pref.ini` cannot be written: "Not saved" and the S5 message. |
| L3 | Save layout with a window minimised | That window skipped: "looks minimized - restore it before saving." |
| L4 | Open a window after saving | Mirror opens at its layout; every DeX slot opens at the phone's DeX layout. |
| L5 | A bookmark gains its serial | Its saved layout and crop move from the name to the serial. |
| L6 | Save layout on Linux | Windows are not listed on Linux, so the button shows "None open" and the console "No mirror or DeX windows open - nothing to save." |
| L7 | Flex on, saved DeX layout, open DeX | **Known bug** #11: scrcpy refuses the window size with Flex and closes (exit code 1). |
| L8 | Save, close, reopen, several times | **Known bug** #8, not confirmed: the outer window size is saved and applied as the inside size, so the window may grow each time. |

## C. Crop

| # | Do | Expect |
|---|---|---|
| C1 | Crop... on a bookmark | Reach the phone (R1–R6), screenshot of the screen behind display 0, dialog. Refused when the phone is rotated: "Turn it to its normal orientation, then Crop again." |
| C2 | Drag in the dialog | Orange rectangle, outside dimmed. Shift keeps the screen's shape. An existing crop is shown on opening. |
| C3 | OK after drawing | Crop saved in `pref.ini` `[crop]`; the Mirror window, if open, closes; a Mirror opens with `--crop` (also when none was open). A rectangle under 8 px: "region too small, nothing changed." |
| C4 | OK without drawing, or Cancel | Nothing changes. |
| C5 | Reset | Crop removed; the Mirror window, if open, closes; a Mirror opens full screen (also when none was open). |
| C6 | Screenshot fails | Console: "Could not take a screenshot of [name]:" and the start of adb's output. |
| C7 | Open DeX on a cropped phone | No crop: crop is Mirror only. |

## F. Files window

| # | Do | Expect |
|---|---|---|
| F1 | Files on a bookmark | Window "Files - name" opens at once; status "Connecting to name..."; the device side is disabled until the phone is reached (R1–R6). Not reached: the last reason is shown, the device side stays disabled. |
| F2 | Look for Files on a device row | Not offered. Intended; the unused code for it was removed in #22. |
| F3 | Window opens | Local side at the user folder; device side at `/sdcard`. |
| F4 | Navigate | Back, Forward, Up, place list, path box + Enter, Refresh, double-click a folder. Local places: drives, Downloads, Documents, Desktop, Pictures. Device places: Internal storage, Download, DCIM, Pictures, Movies, Music, Documents, SD cards / USB (`/storage`), Root. |
| F5 | Double-click a file | Local: opens with its Windows program. Device: nothing. |
| F6 | Download (pull) / Upload (push) | Selected items copied into the other side's current folder. Pull keeps the phone's file dates. Pull into a local folder that no longer exists: "Local folder does not exist: …". Upload before the phone is reached: nothing happens. |
| F7 | Drag | Between the two sides; from Windows Explorer onto the device side (push); from the device side onto Explorer (pull into the folder dropped on, detected within 15 s). |
| F8 | Watch a transfer | Up to 3 at once. Bar, items done and queued, names running, bytes, speed, time left. Cancel stops the running ones. |
| F9 | Copy onto an existing name | Dialog with both sizes and dates, newer marked: Overwrite, Rename (`name (1).ext`), Skip; "Apply to all conflicts in this transfer". |
| F10 | New folder... | Created in the current folder; names with `/` or `\` ignored. |
| F11 | Delete... | Confirmation. Local: deleted permanently, not to the Recycle Bin. Device: `rm -rf`. |
| F12 | Copy path | Selected paths to the clipboard. Clipboard held by another program: status "Could not copy to the clipboard: <reason>", while no transfer runs (a transfer's progress replaces it). |
| F13 | Device listing | Symbolic links shown as folders. |
| F14 | The phone stops answering during a listing, New folder or Delete | **Decided:** the single process runner of phase 4 brings a time limit. |
| F15 | Navigate the device side while it is listing, creating or deleting | Ignored, no message. |
| F16 | Close the Files window during a transfer | Running transfers are cancelled. |

## S. Settings tab

| # | Do | Expect |
|---|---|---|
| S1 | Open the tab | Show scrcpy console; Route audio to PC; DeX resolution and dpi (list or typed); Session mode (default, no-timeout, screen-off); Lock aspect ratio; Forward all mouse clicks; Window fit (Letterbox, Stretched, Unscaled); Flex DeX display; Hide on-screen keyboard in DeX; Hardware decoding (GPU). |
| S2 | Change something, do not save | Used by the next launch (M2, M3); lost at the next start. The Save button is intended. Whether unsaved changes apply: **pending**, #21. |
| S3 | Save settings | Resolution must be WxH and dpi a whole number, else a message and nothing saved. Written to `pref.ini`. |
| S4 | Check for scrcpy updates | Always reports: up to date, cannot reach GitHub, or offers the newer version. Update refused while any scrcpy window or Files window is open ("Nothing was changed"). Otherwise stops the adb server, downloads, replaces the files, reports. Linux: "On Linux, update scrcpy and adb with your package manager." scrcpy missing: "scrcpy is not installed yet." |
| S5 | Save settings when `pref.ini` cannot be written | Console and status line: "Could not save pref.ini: <reason>", and no "Settings saved" line. The settings stay in use until the app closes and are lost at the next start (S2). |

## T. Reconnect

| # | Do | Expect |
|---|---|---|
| T1 | Open a Mirror | "Reconnect <label>" appears; label and IP saved in `pref.ini` `[last]`. A DeX window does not change it. A Mirror from a USB device row saves no IP, even after promotion. |
| T2 | Click Reconnect | The last phone is found among connected devices by serial or IP, else reached (R1–R6); a Mirror opens. With no saved IP and the label not a connected serial: "Last device [label] not found and no saved IP." **Decided:** save the IP, #19. |
