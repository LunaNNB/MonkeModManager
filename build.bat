@echo off
setlocal
cd /d "%~dp0"
title Building Monke Mod Manager

set "INSTALLER=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer"
if not exist "%INSTALLER%\vswhere.exe" goto notools

rem Run vswhere from its own folder: a quoted path inside for /f gets split at the space.
set "MSBUILD="
pushd "%INSTALLER%"
for /f "usebackq delims=" %%i in (`.\vswhere.exe -latest -products * -version "[17.8,)" -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) do set "MSBUILD=%%i"
popd
if not defined MSBUILD goto notools

if not exist "%ProgramFiles(x86)%\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8\mscorlib.dll" goto nopack

rem Windows blocks .resx files that came from a downloaded zip, which fails the build.
powershell -NoProfile -Command "Get-ChildItem -Filter *.resx -Recurse | Unblock-File"

echo Building...
"%MSBUILD%" MonkeModManager.csproj /nologo /v:minimal /t:Rebuild /p:Configuration=Release /p:Platform=AnyCPU
if errorlevel 1 goto failed

echo.
echo Done: %~dp0bin\Release\MonkeModManager.exe
explorer "%~dp0bin\Release"
pause
exit /b 0

:notools
echo Visual Studio 2022 (version 17.8 or newer) or its Build Tools were not found.
goto help

:nopack
echo The .NET Framework 4.8 targeting pack is not installed.
goto help

:help
echo.
echo Get "Build Tools for Visual Studio" from https://visualstudio.microsoft.com/downloads/
echo In the installer, tick ".NET desktop build tools" and ".NET Framework 4.8 targeting pack".
echo Then run this file again.
pause
exit /b 1

:failed
echo.
echo The build failed. The errors are listed above.
echo If it says the .exe is in use, close Monke Mod Manager (check the tray) and try again.
pause
exit /b 1
