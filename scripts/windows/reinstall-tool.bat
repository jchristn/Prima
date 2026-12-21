@echo off
rem Rebuilds and replaces the global command "prima".
rem Usage: scripts\windows\reinstall-tool.bat [--help]
call "%~dp0_tool.bat" reinstall %*
exit /b %errorlevel%
