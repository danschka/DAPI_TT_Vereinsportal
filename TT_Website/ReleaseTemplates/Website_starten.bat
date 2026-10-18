@echo off
setlocal
title TT-Vereinsportal
cd /d "%~dp0"
rem Nur lokale Entwicklung. Der Hetzner-Dienst verwendet immer Production.
set "ASPNETCORE_ENVIRONMENT=Development"
set "Hosting__HttpsRedirectionEnabled=false"
if not defined DatabaseSecurity__KeyFile set "DatabaseSecurity__KeyFile=%~dp0..\..\.secrets\database.key"
if not defined Hosting__SecretsFile set "Hosting__SecretsFile=%~dp0..\..\appsettings.Authentication.json"
if not defined DataProtection__KeysPath set "DataProtection__KeysPath=%~dp0..\..\.secrets\data-protection"
if not defined Storage__UploadsPath set "Storage__UploadsPath=%~dp0..\..\wwwroot\uploads"
if not exist "%DatabaseSecurity__KeyFile%" (
    echo Datenbankschluessel fehlt. Siehe MITARBEITER_RELEASE.md.
    pause
    exit /b 1
)
if not exist "%Hosting__SecretsFile%" (
    echo Geschuetzte Authentifizierungskonfiguration fehlt. Siehe MITARBEITER_RELEASE.md.
    pause
    exit /b 1
)

echo TT-Vereinsportal wird gestartet ...
start "TT-Vereinsportal Server" /min "%~dp0TT_Website.exe" --urls http://localhost:5000

echo Browser wird geoeffnet ...
timeout /t 3 /nobreak >nul
start "" "http://localhost:5000"

echo.
echo Die Website laeuft unter http://localhost:5000
echo Die lokale Datenbank ist: %~dp0tt_website.encrypted.db
echo Zum Beenden bitte das Fenster "TT-Vereinsportal Server" schliessen.
pause
