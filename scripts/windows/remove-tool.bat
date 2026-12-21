@echo off
rem Removes the global command "prima". Models, data and settings stay.
rem Usage: scripts\windows\remove-tool.bat [--help]
call "%~dp0_tool.bat" remove %*
exit /b %errorlevel%
