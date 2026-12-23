@echo off
rem Build the Prima Windows installers into installers\<version>\. See scripts\windows\build-installers.bat
rem and BUILDING_INSTALLERS.md. On macOS or Linux run ./build-installers.sh instead.
call "%~dp0scripts\windows\build-installers.bat" %*
exit /b %ERRORLEVEL%
