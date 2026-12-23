@echo off
rem Build the Prima Windows installers (the Inno Setup .exe and the .zip, for x64 and ARM64) into
rem installers\<version>\. Needs the .NET 10 SDK and Inno Setup 6 (iscc on PATH): choco install innosetup
rem
rem Usage: build-installers.bat [VERSION] [--dry-run]
rem VERSION defaults to <Version> in src\Directory.Build.props. See BUILDING_INSTALLERS.md.
setlocal EnableDelayedExpansion
set "REPO_ROOT=%~dp0..\.."
for %%I in ("%REPO_ROOT%") do set "REPO_ROOT=%%~fI"
set "VERSION="
set "DRYRUN="
set "TFM=net10.0"

:args
if "%~1"=="" goto args_done
if /i "%~1"=="--dry-run" (set "DRYRUN=--dry-run" & shift & goto args)
if /i "%~1"=="--help" goto usage
if /i "%~1"=="-h" goto usage
set "VERSION=%~1"
shift
goto args

:usage
echo Usage: build-installers.bat [VERSION] [--dry-run]
exit /b 0

:args_done
where dotnet >nul 2>nul || (echo Error: dotnet was not found on PATH. Install the .NET 10 SDK. & exit /b 1)
if "%VERSION%"=="" (
    for /f "tokens=3 delims=<>" %%v in ('findstr /c:"<Version>" "%REPO_ROOT%\src\Directory.Build.props"') do if "!VERSION!"=="" set "VERSION=%%v"
)
if "%VERSION%"=="" (echo Error: could not read the version. Pass it: build-installers.bat 0.1.0 & exit /b 1)
if "%DRYRUN%"=="" (
    where iscc >nul 2>nul || (echo Error: iscc was not found. Install Inno Setup 6: choco install innosetup & exit /b 1)
)

echo Prima installers %VERSION%
echo.
echo Building Prima.Publisher...
dotnet build "%REPO_ROOT%\src\Prima.Publisher\Prima.Publisher.csproj" -c Release -f %TFM% -p:TargetFrameworks=%TFM% -v quiet -nologo || (echo Error: Prima.Publisher did not build. & exit /b 1)
set "PUBLISHER=%REPO_ROOT%\src\Prima.Publisher\bin\Release\%TFM%\Prima.Publisher.dll"
set "OUT=%REPO_ROOT%\installers\%VERSION%"
set "STAGING=%REPO_ROOT%\dist\staging\windows"
if exist "%STAGING%" rmdir /s /q "%STAGING%"
if not exist "%OUT%" mkdir "%OUT%"

set "CHANNELS="
for /f "delims=" %%c in ('dotnet "%PUBLISHER%" --channels-for windows --repo "%REPO_ROOT%"') do set "CHANNELS=%%c"
if "%CHANNELS%"=="" (echo No enabled channels for windows in publisher.json. & exit /b 0)
echo Channels for windows: %CHANNELS%
echo.

set "FAILED="
for %%c in (%CHANNELS%) do (
    echo ==^> %%c
    dotnet "%PUBLISHER%" --framework %TFM% --channel %%c --version %VERSION% --repo "%REPO_ROOT%" --out "%OUT%" --staging "%STAGING%" %DRYRUN%
    if errorlevel 1 (
        echo     ^(channel '%%c' failed; is its packaging tool installed?^)
        set "FAILED=!FAILED! %%c"
    )
    echo.
)

if not "%FAILED%"=="" (
    echo Channels that failed:%FAILED%
    exit /b 1
)
if not "%DRYRUN%"=="" (echo Dry run done; nothing was built. & exit /b 0)
echo Done. The Windows installers are in %OUT%\windows
exit /b 0
