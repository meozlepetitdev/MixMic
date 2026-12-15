@echo off
setlocal
if /I "%~1"=="release" (
  powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\build.ps1" -Release
) else (
  powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\build.ps1" %*
)
exit /b %errorlevel%
