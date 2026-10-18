@echo off
rem Runs scripts\check.ps1 with the execution policy bypass, because a default Windows
rem installation blocks local scripts. Extra arguments are forwarded.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0check.ps1" %*
exit /b %ERRORLEVEL%
