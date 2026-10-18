# Abschluss der Hetzner-Vorbereitung – 15.10.2026

## A. Durchgeführte Änderungen

Die bestehende Architektur und das Design wurden beibehalten. Es erfolgte kein Austausch der Datenbank oder des Schlüssels.

| Dateien | Änderung |
| --- | --- |
| `Program.cs` | Geschützte externe Konfiguration, persistente Data Protection, vertrauenswürdiger Loopback-Proxy, HTTPS, lokaler Readiness-Endpunkt, kontrollierter Produktionsstart |
| `Services/DatabaseSecurity.cs` | Vorhandene Datenbank verlangen, kein neuer Datenbankschlüssel, private Speicherorte einschließlich externer Uploads prüfen |
| `Services/DatabaseMaintenance.cs` | Integritäts-/Schema-Prüfung, SQLCipher-Backup, kontrollierte Migration mit vorheriger Sicherung; neuere unbekannte Schemata ablehnen |
| `Services/UploadStorage.cs` | Externe persistente Uploads bei unveränderten `/uploads/`-URLs; kein Rückfall auf alte Release-Dateien |
| `Services/FileUploadService.cs`, `Services/WebFilePathValidator.cs` | Uploadzugriff auf den konfigurierten Speicher und sichere Existenz-/Pfadprüfungen |
| `Services/RemoteDocumentCache.cs`, `Services/MyTischtennis*Service.cs` | Begrenzter gemeinsamer Cache, serialisierte Abrufe, keine Kandidaten-Wiederholungen bei 403/429 |
| `Services/EmailService.cs` | Direktes TLS auf Port 465, verpflichtendes STARTTLS auf anderen Ports, Timeout; Passwort unverändert verwenden |
| `TT_Website.csproj`, `.gitignore`, `.gitattributes`, `appsettings.json` | Linux-Paket ohne Uploads/Secrets/Daten; lokale Passwort-Hashes aus allgemeiner Konfiguration entfernt; LF für Linuxdateien |
| `deploy.ps1`, `initialize-data.ps1` | Geprüfter Linux-Publish, SSH-Staging, getrennte private Erstkopie, optionale ausdrückliche Aktivierung |
| `hosting/linux/*` | Installation, systemd-Dienst/Timer, Aktivierung, Backup, Erstimport, Wiederherstellung und Code-Rollback |
| `hosting/nginx/*` | HTTP-IP-Vorschau und spätere Domain-/HTTPS-Konfiguration mit WebSocket-Unterstützung |
| `Tests/TT_Website.Tests/HostingTests.cs`, `EmailConfigurationTests.cs`, `SecurityTests.cs` | Regressionen für persistente Dateien, Verschlüsselung, Schema, Backup, Cache und Mailkonfiguration |
| `tools/HostingSmoke/*` | Reproduzierbarer HTTPS-Production-Test mit ausschließlich temporären Daten und schreibgeschützte lokale Datenprüfung |
| `DEPLOYMENT.md`, `MITARBEITER_RELEASE.md`, `SERVERBEREITSTELLUNG.md`, `ReleaseTemplates/Website_starten.bat` | Betriebsanleitung für beide Administratoren und weiter funktionierender lokaler Windows-Start |

Die unveränderten aktuellen Passwort-Hashes liegen lokal in `appsettings.Authentication.json`. Diese Datei ist ignoriert und nicht Bestandteil eines Publish-Pakets. Auf dem Server werden sie separat nach `/etc/tt-bogen/secrets.json` übernommen.

## B. Ausgeführte Prüfungen

| Prüfung | Tatsächliches Ergebnis |
| --- | --- |
| Ausgangstests vor Änderungen | 71 bestanden |
| Abschließende automatisierte Tests | 81 bestanden, 0 fehlgeschlagen |
| Production über lokales HTTPS | 104 Prüfungen bestanden, einschließlich Cookie-Sicherheit, Rollen, Seiten, externer Uploads, unveränderter Inhalte und Sitzungserhalt nach Neustart |
| HTTP-Readiness und HTTPS-Umleitung | Getestet; Readiness bleibt für den lokalen Dienstcheck ohne TLS erreichbar |
| Kontrollierte Migration | Auf temporärer verschlüsselter Testdatenbank durchgeführt; vorheriger Stand wurde verschlüsselt gesichert, Daten erhalten |
| Neuere unbekannte Migration | Älteres Release lehnt Schema ab |
| SQLCipher-Backup | Bestätigte WAL-Daten enthalten; mit richtigem Schlüssel lesbar, falscher Schlüssel abgelehnt |
| Bestehende Vereinsdatenbank | Schreibgeschützt geöffnet; Integrität und Migrationsstand geprüft |
| Bestehende Passwörter | Beide aktuellen Passwörter gegen die unveränderten Hashes geprüft |
| Originaldateien | SHA-256-Vergleich vor/nach Arbeiten: Datenbank und Datenbankschlüssel bytegenau unverändert |
| Linux-Dateiverweise | 7 vorhandene Dateiverweise, 0 Groß-/Kleinschreibungsabweichungen, 0 fehlende Dateien |
| Linux-Publish | `linux-x64`, frameworkabhängig, erfolgreich; native `libe_sqlcipher.so` enthalten |
| Paketprüfung | Keine Datenbanken, Schlüssel, Authentifizierungs-/Development-Konfiguration oder Benutzeruploads im Linux-Paket |
| PowerShell-/Bash-Syntax | Erfolgreich geprüft; Installationsskript ohne `--apply` führt nur Vorschautext aus |
| NuGet einschließlich transitiver Pakete | Laut abgefragten Quellen keine bekannten verwundbaren Pakete |
| SSH | Adresse erreichbar, beide vorhandenen Keys von `ttadmin` im Batchmodus abgelehnt |

Letztes vollständig gebautes Linux-Paket: `artifacts/hetzner/20261015T214209Z-555c14cd/app.tar.gz`, einschließlich `SHA256.txt`. Die Betriebsskripte werden beim Staging separat aus dem aktuellen `hosting`-Verzeichnis übertragen. Lokaler Testbericht: `Tests/TT_Website.Tests/TestResults/hetzner-regression.trx`.

Nicht als erfolgreich behauptet: Ausführung der nativen Bibliothek auf Ubuntu, echte Nginx-Konfigurationsprüfung, aktive systemd-Dienste, SSH-Transfer, öffentliches Deployment, Wiederherstellungsübung auf Linux, Browser-/WebSocket-Test durch den echten Proxy und echter SMTP-Versand. Lokal gibt es weder eine Linux-/WSL-Installation noch Docker; der SSH-Zugang war nicht nutzbar. Die vorbereiteten Betriebsskripte sind syntaktisch geprüft und manuell durchgesehen, aber nicht auf dem tatsächlichen Server ausgeführt.

## C. Daten und Verschlüsselung

Serverdatenbank: `/var/lib/tt-bogen/tt_website.encrypted.db`; Schlüssel: `/etc/tt-bogen/database.key`; Übergabe ausschließlich über `DatabaseSecurity__KeyFile`. Der Dienstbenutzer darf den Schlüssel lesen, normale Websitebesucher nicht. Ein fehlender oder falscher Schlüssel und eine fehlende Datenbank führen zum Abbruch. Eine Ersatzdatenbank wird nicht erstellt. Produktionsstart führt weder Migrationen noch Seeds aus.

## D. Serverkonfiguration

Der eingeschränkte Dienst `tt-bogen` bindet nur `127.0.0.1:5000`, hat ausschließlich unter `/var/lib/tt-bogen` Schreibrechte und wird nach erfolgreicher Aktivierung für den Bootstart eingerichtet. Nginx vermittelt auch Uploads und WebSockets. Die HTTP-Vorschau ist öffentlich lesbar, sperrt aber Logins und personenbezogene Formulare. Das Backup läuft nach ausdrücklicher Aktivierung des Timers täglich mit kurzem Wartungsfenster. Schlüssel werden getrennt gesichert; bestehende Backups werden nicht automatisch gelöscht.

## E. Bereitstellung

1. `./deploy.ps1 -PublishOnly` lokal ausführen oder das geprüfte Paket ansehen.
2. Funktionierenden eigenen SSH-Zugang und geprüften Hostschlüssel herstellen.
3. `./deploy.ps1` überträgt nur nach SSH-Staging, ohne Aktivierung.
4. Nach Freigabe den Server mit `install.sh --apply` einrichten.
5. Lokale Website beenden; Daten/Schlüssel mit `initialize-data.ps1 -LocalWebsiteStopped -Apply` separat importieren.
6. Nach Freigabe `activate.sh` ausführen, Readiness prüfen und danach die Nginx-Vorschau aktivieren.

Alle vollständigen Befehle, Rechte und Fehlerfälle stehen in `DEPLOYMENT.md`. Kein Schritt dieser Liste wurde auf dem Server ausgeführt.

## F. Offene Schritte

SSH-Berechtigung/Agent klären; Serverinstallation und Aktivierung freigeben; echte Linux-, Nginx-, WebSocket- und Restore-Tests ausführen; verschlüsseltes externes Backup-Ziel und Aufbewahrungsprozess festlegen; SMTP-Zugang konfigurieren und Testempfänger freigeben; Browserdarstellung und Inhalte durch die Vereinsverantwortlichen prüfen. Bestehende Nginx-Testseite erst nach erfolgreichem Dienststart umschalten.

## G. Domain

DNS und Domaintransfer wurden nicht verändert. Später A/gegebenenfalls AAAA und `www` kontrolliert umstellen, Mail-DNS erhalten, beide Namen prüfen und erst danach Let's Encrypt ausstellen. Anschließend die HTTPS-Vorlage aktivieren, Umleitung einschalten und die Zertifikatserneuerung einschließlich Nginx-Reload prüfen. Ein Transfer zum Hoster ist für den Betrieb der Website nicht erforderlich.
