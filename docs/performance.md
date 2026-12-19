# Display performance

How to measure how smoothly a Mirror or DeX window runs, and what was found. The
measurements run scrcpy on its own, outside the app, with the same flags the app
passes, so the app's own code is not part of the result. Words as in `docs/glossary.md`.

## Measuring

Run from the data folder (`%APPDATA%\scrcpyGUI` for the profile build, the app folder for
the portable one). `-e` picks the WiFi connection, as the app does first; `-d` picks USB.
Add `-s <adb serial>` when several phones are connected.

```powershell
# DeX: the same virtual display the app opens (Settings: DeX resolution and DPI)
.\scrcpy.exe -e --new-display=<resolution>/<dpi> --no-audio --print-fps
# Mirror
.\scrcpy.exe -e --no-audio --print-fps
# Software decoding, as the app does with Hardware decoding (GPU) unticked: add
--hwdec=disabled
```

- Keep the screen moving the whole run (play a video, or scroll non-stop) for about 20 s,
  and do not move or resize the scrcpy window. On a still screen the phone sends nothing,
  so `0 fps` there means "nothing changed", not a stall.
- `N fps`: frames shown in that second. `+N frames skipped`: frames that arrived but were
  replaced by a newer one before they could be shown, a sign that frames arrive in bursts.
- The start-up lines name the decoder: `Video decoding: d3d11va` (GPU) or `software`.

## Findings, 2026-12-19

scrcpy 5.1, Windows PC, first-generation Galaxy Fold, DeX at 1920x1080, DPI 90.

**Mirror and DeX compared.** Both over WiFi, GPU decoding, screen moving all the time.
The first second (start-up) is left out.

| | Seconds | Median fps | 10th percentile | Lowest | Seconds under 15 fps | Frames skipped |
|---|---|---|---|---|---|---|
| Mirror | 45 | 64 | 56 | 35 | 0 | 99 |
| DeX | 89 | 54.5 | 29 | 0 | 4 | 197 |

**Earlier runs, no continuous motion.** These are only usable for comparing patterns,
because `0 fps` could be a still screen.

- DeX over WiFi, software decoding and GPU decoding: the same pattern in both. Runs of
  `0 fps` followed by bursts above 100 fps with skipped frames. GPU decoding reached the
  higher rates.
- DeX over USB, GPU decoding: the same pattern as over WiFi, so the network is not the
  cause.

**Conclusions.** The second and third are inferences from these numbers, not
measurements on the phone.

- On the same PC, connection and decoder, DeX is less steady than Mirror while the screen
  moves. The one difference is the phone's work: in DeX it draws and encodes a second,
  1920x1080 display.
- WiFi is not the cause (USB shows the same pattern), and neither is the decoder (both
  decoders show it).
- With scrcpy 5.1, GPU decoding ran well on this PC. Hardware decoding (GPU) was
  unticked there, so the app's windows were using software decoding.

**What to do.**

1. Settings → tick Hardware decoding (GPU), then reopen the window.
2. If DeX still stutters, lower the DeX resolution in Settings: it gives the phone less
   to draw. Measure again with the same commands.
