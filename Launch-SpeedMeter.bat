@echo off
setlocal
set "ROOT_DIR=%~dp0"
wscript.exe "%ROOT_DIR%Launch-SpeedMeter.vbs"
exit /b %errorlevel%
