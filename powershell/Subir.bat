@echo off
setlocal
powershell.exe -NoLogo -NoProfile -STA -WindowStyle Hidden -ExecutionPolicy RemoteSigned -File "%~dp0Subir.ps1"
set "resultado=%ERRORLEVEL%"
if not "%resultado%"=="0" if not "%resultado%"=="2" start "Error" cmd /k echo No se pudo iniciar Subir.ps1. Codigo %resultado%.
exit /b %resultado%
