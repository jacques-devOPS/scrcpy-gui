#!/bin/bash
# ============================================================
#  build-gui.sh - Linux equivalent of build-gui.bat
#    scrcpy-gui.exe          portable: data and scrcpy beside the exe
#    scrcpy-gui-profile.exe  profile:  data and scrcpy in %APPDATA%\scrcpyGUI
#  Uses the Mono compiler (mcs) - no .NET Framework needed.
#  The MSI step is Windows-only; skip it here.
# ============================================================
set -e

if ! command -v mcs &>/dev/null; then
    echo "Mono compiler (mcs) not found. Install mono-devel or mono-complete."
    exit 1
fi

ICON=""
if [ -f scrcpy-gui.ico ]; then
    ICON="-win32icon:scrcpy-gui.ico"
fi
REFS="-r:System.Windows.Forms.dll -r:System.Drawing.dll"

mcs -nologo -target:winexe -out:scrcpy-gui.exe $ICON $REFS scrcpy-gui.cs FileExplorer.cs
echo "Built scrcpy-gui.exe          (portable)"

mcs -nologo -target:winexe -out:scrcpy-gui-profile.exe -define:PROFILE_BUILD $ICON $REFS scrcpy-gui.cs FileExplorer.cs
echo "Built scrcpy-gui-profile.exe  (data in %APPDATA%\scrcpyGUI)"
echo ""
echo "To run on Linux: mono scrcpy-gui.exe"
echo "No MSI build on Linux; the Windows batch handles that."
