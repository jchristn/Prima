@echo off
rem Builds, installs and removes the global .NET tool "prima". Used by the other scripts in this folder.
rem Usage: _tool.bat install^|reinstall^|remove [options]
setlocal EnableExtensions DisableDelayedExpansion

set "ACTION=%~1"
set "PACKAGE_ID=Prima.Tui"
set "TFM="
set "TORCH="
set "BACKEND="
set "VERSION="
for %%I in ("%~dp0..\..") do set "REPO_ROOT=%%~fI"
set "WORK=%REPO_ROOT%\artifacts\tool"
set "TOOL_HOME=%USERPROFILE%"
if defined DOTNET_CLI_HOME set "TOOL_HOME=%DOTNET_CLI_HOME%"
set "TOOL=%TOOL_HOME%\.dotnet\tools\prima.exe"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "DOTNET_NOLOGO=1"

if /i "%ACTION%"=="install" goto options
if /i "%ACTION%"=="reinstall" goto options
if /i "%ACTION%"=="remove" goto options
echo Use install-tool.bat, reinstall-tool.bat or remove-tool.bat.
exit /b 2

:options
shift /1
if "%~1"=="" goto checks
if /i "%~1"=="--help" goto usage
if /i "%~1"=="-h" goto usage
if /i "%~1"=="/?" goto usage
if /i "%ACTION%"=="remove" goto unknown
if /i "%~1"=="--cpu" set "TORCH=cpu" & goto options
if /i "%~1"=="--cuda" set "TORCH=cuda" & goto options
if /i "%~1"=="--framework" goto framework
if /i "%~1"=="-f" goto framework
goto unknown

:framework
set "TFM=%~2"
shift /1
if "%TFM%"=="net8.0" goto options
if "%TFM%"=="net10.0" goto options
echo Error: --framework needs net8.0 or net10.0. 1>&2
exit /b 1

:unknown
echo Error: Unknown option %1. Try --help. 1>&2
exit /b 1

:usage
echo Usage: %ACTION%-tool.bat [options]
echo.
if /i "%ACTION%"=="install" echo Builds Prima from this repository and installs it as the global command "prima". Fails if it is installed already.
if /i "%ACTION%"=="reinstall" echo Builds Prima from this repository and replaces the installed "prima", or installs it. Your models, data and settings stay.
if /i "%ACTION%"=="remove" echo Removes the global command "prima". Your models, data and settings stay.
if /i "%ACTION%"=="remove" exit /b 0
echo.
echo Options:
echo   --framework TFM   net8.0 or net10.0 (default: the newest one the installed SDK can build)
echo   --cuda            Windows x64: include NVIDIA support, about 10 GB on disk (default when an NVIDIA GPU is found)
echo   --cpu             Windows x64: leave NVIDIA support out
echo   --help            Show this help
exit /b 0

:checks
where dotnet >nul 2>nul
if errorlevel 1 (
    echo Error: The .NET SDK was not found. Install .NET 10 from https://dotnet.microsoft.com/download 1>&2
    exit /b 1
)
set "INSTALLED="
dotnet tool list --global 2>nul | findstr /i /b /l /c:"%PACKAGE_ID% " >nul
if not errorlevel 1 set "INSTALLED=1"

if /i "%ACTION%"=="remove" goto remove
if /i "%ACTION%"=="install" if defined INSTALLED (
    echo Error: Prima is installed already. Use reinstall-tool.bat to replace it. 1>&2
    exit /b 1
)
call :notrunning || exit /b 1

set "HAS10="
dotnet --list-sdks 2>nul | findstr /r /b "1[0-9]\." >nul
if not errorlevel 1 set "HAS10=1"
if not defined TFM if defined HAS10 set "TFM=net10.0"
if not defined TFM set "TFM=net8.0"
if "%TFM%"=="net10.0" if not defined HAS10 (
    echo Error: net10.0 needs the .NET 10 SDK or later. 1>&2
    exit /b 1
)

set "ARCH=%PROCESSOR_ARCHITECTURE%"
if defined PROCESSOR_ARCHITEW6432 set "ARCH=%PROCESSOR_ARCHITEW6432%"
if /i "%ARCH%"=="ARM64" if defined TORCH (
    echo Error: --cpu and --cuda are only for Windows x64. 1>&2
    exit /b 1
)
if /i "%ARCH%"=="ARM64" goto build
if /i not "%ARCH%"=="AMD64" (
    echo Error: Prima needs 64-bit Windows. See COMPATIBILITY.md. 1>&2
    exit /b 1
)
if defined TORCH goto torch
set "TORCH=cpu"
where nvidia-smi >nul 2>nul
if not errorlevel 1 set "TORCH=cuda"
:torch
set "BACKEND=%TORCH%-win-x64"

:build
echo.
echo [1/3] Building
echo Framework: %TFM%
if defined BACKEND echo libtorch:  %TORCH% (change it with --cpu or --cuda)
if exist "%WORK%" rmdir /s /q "%WORK%"
mkdir "%WORK%" || exit /b 1
set "BACKEND_ARG="
if defined BACKEND set "BACKEND_ARG=-p:PrimaTorchBackend=%BACKEND%"
dotnet pack "%REPO_ROOT%\src\Prima.Tui\Prima.Tui.csproj" --configuration Release --output "%WORK%\package" "-p:TargetFrameworks=%TFM%" %BACKEND_ARG% --verbosity quiet
if errorlevel 1 (
    echo Error: The build failed. Nothing was changed. 1>&2
    exit /b 1
)
for %%F in ("%WORK%\package\%PACKAGE_ID%.*.nupkg") do set "VERSION=%%~nF"
if not defined VERSION (
    echo Error: The build made no package. 1>&2
    exit /b 1
)
call set "VERSION=%%VERSION:%PACKAGE_ID%.=%%"
echo Built %PACKAGE_ID% %VERSION%

rem The repository's nuget.config maps packages to sources, which "dotnet tool install" cannot combine with a local folder.
rem The separate package folder makes sure that a rebuilt package with the same version is not taken from a cache.
>  "%WORK%\nuget.config" echo ^<?xml version="1.0" encoding="utf-8"?^>
>> "%WORK%\nuget.config" echo ^<configuration^>
>> "%WORK%\nuget.config" echo   ^<config^>^<add key="globalPackagesFolder" value="cache" /^>^</config^>
>> "%WORK%\nuget.config" echo   ^<packageSources^>^<clear /^>^<add key="local" value="package" /^>^</packageSources^>
>> "%WORK%\nuget.config" echo   ^<packageSourceMapping^>^<clear /^>^</packageSourceMapping^>
>> "%WORK%\nuget.config" echo ^</configuration^>

echo.
echo [2/3] Installing
if defined INSTALLED (
    dotnet tool uninstall --global %PACKAGE_ID%
    if errorlevel 1 (
        echo Error: The old version could not be removed. 1>&2
        exit /b 1
    )
)
pushd "%WORK%"
dotnet tool install --global %PACKAGE_ID% --version %VERSION% --framework %TFM% --configfile "%WORK%\nuget.config"
if errorlevel 1 (
    popd
    echo Error: The installation failed. 1>&2
    exit /b 1
)
popd

echo.
echo [3/3] Verifying
"%TOOL%" --version
if errorlevel 1 (
    echo Error: "%TOOL%" does not start. 1>&2
    exit /b 1
)
rmdir /s /q "%WORK%"
echo.
where prima >nul 2>nul
if errorlevel 1 (
    echo Done. Open a new terminal, so that "%TOOL_HOME%\.dotnet\tools" is on its PATH, and start it with: prima
) else (
    echo Done. Start it with: prima
)
exit /b 0

:remove
if not defined INSTALLED (
    echo Prima is not installed as a tool. Nothing to do.
    exit /b 0
)
call :notrunning || exit /b 1
dotnet tool uninstall --global %PACKAGE_ID%
if errorlevel 1 (
    echo Error: Prima could not be removed. 1>&2
    exit /b 1
)
echo Your models, data and settings were not touched.
exit /b 0

:notrunning
tasklist /fi "imagename eq prima.exe" 2>nul | find /i "prima.exe" >nul
if errorlevel 1 exit /b 0
echo Error: Prima is running. Quit it first (Ctrl+Q), so that a training can save its progress. 1>&2
exit /b 1
