@echo off
setlocal
powershell.exe -NoProfile -Sta -ExecutionPolicy RemoteSigned -File "%~dp0scripts\Build.ps1" %*
exit /b %errorlevel%
