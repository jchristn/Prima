@echo off
rem Builds and installs the global command "prima". Fails if it is installed already.
rem Usage: scripts\windows\install-tool.bat [--help]
call "%~dp0_tool.bat" install %*
exit /b %errorlevel%
