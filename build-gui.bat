@echo off
rem ============================================================
rem  build-gui.bat - compiles scrcpy-gui.cs into two executables
rem    scrcpy-gui.exe          portable: data and scrcpy beside the exe
rem    scrcpy-gui-profile.exe  profile:  data and scrcpy in %APPDATA%\scrcpyGUI
rem  Uses the in-box .NET Framework compiler - no SDK install.
rem  If WiX is installed, continues into build-msi.bat.
rem ============================================================
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo .NET Framework 4.x compiler not found.
    pause
    exit /b 1
)
set VER=
for /f tokens^=2^ delims^=^" %%v in ('findstr /c:"const string GuiVersion" scrcpy-gui.cs') do set VER=%%v
if "%VER%"=="" (
    echo Could not read GuiVersion from scrcpy-gui.cs.
    pause
    exit /b 1
)
echo Building scrcpy GUI %VER% from %CD%

set ICON=
if exist scrcpy-gui.ico set ICON=/win32icon:scrcpy-gui.ico
set REFS=/r:System.Windows.Forms.dll /r:System.Drawing.dll

"%CSC%" /nologo /target:winexe /out:scrcpy-gui.exe %ICON% %REFS% scrcpy-gui.cs FileExplorer.cs
if errorlevel 1 goto failed
echo Built scrcpy-gui.exe          (portable)

"%CSC%" /nologo /target:winexe /out:scrcpy-gui-profile.exe /define:PROFILE_BUILD %ICON% %REFS% scrcpy-gui.cs FileExplorer.cs
if errorlevel 1 goto failed
echo Built scrcpy-gui-profile.exe  (data in %%APPDATA%%\scrcpyGUI)
echo.

rem The installer step needs WiX; the executables need nothing but Windows.
rem Chain only where WiX exists, so the exe build never appears to fail.
where wix >nul 2>&1
if errorlevel 1 (
    echo WiX not installed - skipping the MSI. See build-msi.bat to set it up.
    pause
    exit /b 0
)
rem "call" returns here afterwards; without it control never comes back.
call build-msi.bat
exit /b %errorlevel%

:failed
echo.
echo BUILD FAILED - paste the errors above back to the assistant.
pause
exit /b 1
