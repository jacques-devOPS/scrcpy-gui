@echo off
rem ============================================================
rem  build-gui.bat - compiles scrcpy-gui.cs (WinForms)
rem  Uses the in-box .NET Framework compiler - no SDK install.
rem ============================================================
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo .NET Framework 4.x compiler not found.
    pause
    exit /b 1
)
set ICON=
if exist scrcpy-gui.ico set ICON=/win32icon:scrcpy-gui.ico
"%CSC%" /nologo /target:winexe /out:scrcpy-gui.exe %ICON% ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
  scrcpy-gui.cs
if errorlevel 1 (
    echo.
    echo BUILD FAILED - paste the errors above back to the assistant.
    pause
    exit /b 1
)
echo Built scrcpy-gui.exe
pause
