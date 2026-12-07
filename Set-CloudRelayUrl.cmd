@echo off
setlocal EnableExtensions DisableDelayedExpansion
title Elemental Legion Cloud Relay Setup
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0client\Tools\Set-CloudRelayUrl.ps1"
set "setupExitCode=%errorlevel%"
echo.
pause
exit /b %setupExitCode%
