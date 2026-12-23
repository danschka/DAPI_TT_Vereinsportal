@echo off
setlocal EnableExtensions DisableDelayedExpansion
title TT_Website - Deployment auf Hetzner
set "PS_EXE=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"
if not exist "%PS_EXE%" for %%P in (pwsh.exe) do set "PS_EXE=%%~$PATH:P"
set "SSH_KEY=%USERPROFILE%\.ssh\tt_bogen_ed25519"

echo TT_Website - Update auf ttadmin@116.203.86.126
if not defined PS_EXE (
    echo FEHLER: Windows PowerShell oder PowerShell 7 wurde nicht gefunden.
    goto :failed
)
if not exist "%~dp0deploy.ps1" (
    echo FEHLER: deploy.ps1 fehlt neben deploy.bat.
    goto :failed
)
if not exist "%SSH_KEY%" (
    echo FEHLER: Privater SSH-Key fehlt: "%SSH_KEY%"
    goto :failed
)
pushd "%~dp0" || (
    echo FEHLER: Projektordner konnte nicht geoeffnet werden.
    goto :failed
)
echo SSH kann mehrfach nach der Passphrase fragen, sudo nach dem Linux-Passwort.
"%PS_EXE%" -NoLogo -NoProfile -File ".\deploy.ps1" -Server "116.203.86.126" -RemoteUser "ttadmin" -SshKey "%SSH_KEY%" -InteractiveSsh -Activate -VerifyDeployment
set "DEPLOY_RESULT=%ERRORLEVEL%"
popd
if not "%DEPLOY_RESULT%"=="0" goto :failed

echo.
echo ERFOLG: Release aktiviert, Dienst aktiv und Website per HTTPS erreichbar.
pause
exit /b 0

:failed
echo.
echo Deployment nicht erfolgreich abgeschlossen. Bitte die Meldungen oben pruefen.
pause
exit /b 1
