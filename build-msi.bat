@echo off
rem ============================================================
rem  build-msi.bat - packages the profile build as a per-user MSI
rem    installs to %LOCALAPPDATA%\Programs\scrcpy GUI, no admin rights
rem  One-time setup on the build machine:
rem    winget install Microsoft.DotNet.SDK.8
rem    dotnet tool install --global wix --version 5.0.2
rem  WiX is pinned to v5: v6 and later carry an Open Source
rem  Maintenance Fee for users who generate revenue.
rem ============================================================
where wix >nul 2>&1
if errorlevel 1 (
    echo WiX not found. Run the one-time setup in the header of this file.
    pause
    exit /b 1
)
if not exist scrcpy-gui-profile.exe (
    echo scrcpy-gui-profile.exe not found - run build-gui.bat first.
    pause
    exit /b 1
)

rem Version comes from scrcpy-gui.cs, so the MSI can never disagree with the app.
set VER=
for /f tokens^=2^ delims^=^" %%v in ('findstr /c:"const string GuiVersion" scrcpy-gui.cs') do set VER=%%v
if "%VER%"=="" (
    echo Could not read GuiVersion from scrcpy-gui.cs.
    pause
    exit /b 1
)
echo Packaging scrcpy GUI %VER% ...

wix build scrcpy-gui.wxs -arch x64 -d Version=%VER% -o scrcpy-gui-%VER%.msi
if errorlevel 1 (
    echo.
    echo MSI BUILD FAILED - paste the errors above back to the assistant.
    pause
    exit /b 1
)
echo Built scrcpy-gui-%VER%.msi
pause
