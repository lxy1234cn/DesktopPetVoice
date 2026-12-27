@echo off
setlocal
cd /d "%~dp0"
echo Downloading and verifying local speech models...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0setup-models.ps1"
if errorlevel 1 (
  echo.
  echo Model setup failed. Check the network and try again, or see the deployment documentation.
)
echo.
pause
endlocal
