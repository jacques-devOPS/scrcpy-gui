# Glossary

The words used in this repository, its issues and its pull requests. One meaning each.

| Word | Meaning |
|---|---|
| **adb serial** | How adb names a device: the hardware serial over USB, `ip:5555` over WiFi. Shown in the Devices panel's Serial column. |
| **Bookmark** | One saved phone in `bookmarks.txt`: name, IP, and the model and serial filled in by adb. |
| **Crop** | A rectangle of the phone screen, in phone pixels. The Mirror window shows only that rectangle (`--crop`). Mirror only. |
| **Data folder** | Where scrcpy, adb, `pref.ini` and `bookmarks.txt` live: beside `scrcpy-gui.exe` (portable build) or `%APPDATA%\scrcpyGUI` (profile build and MSI). |
| **Desk** | Android's own word for one desktop workspace. "Desktop N" on screen is one desk. Used only when quoting Android code. |
| **Desktop N** | The label DeX shows briefly when a new DeX desktop starts. Set by the phone; the app cannot change or reset it. |
| **Device** | A phone as adb sees it, named by its adb serial. |
| **DeX** | Samsung's desktop mode. In this app: a window showing a DeX desktop on a new virtual display (`--new-display`). |
| **Flex** | The "Flex DeX display" setting (`--flex-display`): the DeX resolution follows the window size. |
| **Hardware serial** | The phone's own serial (`ro.serialno`). Never changes, so layouts and crops are stored under it once known. The bookmark list's Serial column. Plain "serial" in these docs means this. |
| **Label** | The name in a window title `[label] role`: the bookmark name when the phone is bookmarked, otherwise its adb serial or IP. |
| **Layout** | Saved position and size of a window, written by "Save layout". One per phone for Mirror, one per phone for DeX. |
| **Mirror** | A window showing the phone's own screen. |
| **Promote** | Switching a USB phone to wireless adb through the cable (`adb tcpip 5555`), then connecting to its IP. |
| **Reach** | The steps that find a route to a bookmarked phone: WiFi first, then the USB cable. See `docs/behaviour.md` R1–R6. |
| **Role** | The part of a window title after the label: `Mirror`, `VD1`, `VD2` or `VD3`. |
| **Session** | One open scrcpy window, found by its title. |
| **Session mode** | The setting for the phone's screen timeout while mirrored (default, no-timeout, screen-off). Not related to sessions. |
| **VD slot** | `VD1` to `VD3`: the numbered DeX windows one phone may have open at once. The app's own number, reused once free. Not the same as Desktop N. |
| **Virtual display** | A screen created on the phone for one DeX window, removed when that window closes. |
