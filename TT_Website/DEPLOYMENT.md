# TT-Bogen auf Hetzner betreiben

Stand: 15.10.2026. Diese Anleitung richtet sich an beide Vereinsadministratoren. Alle Befehle mit `sudo` verändern den Server und werden erst nach ausdrücklicher Freigabe ausgeführt. DNS, Domaintransfer und Zertifikatsausstellung werden nicht automatisch vorgenommen.

## 1. Stand und Aufbau

Vorbereitet ist Ubuntu 24.04 x86-64 mit ASP.NET Core Runtime 10, Nginx und einem eigenen Dienstkonto. Der Server soll `tt-bogen-web` heißen. Die aus den lokalen SSH-Hosteinträgen ermittelte IP ist `116.203.86.126`; vor dem ersten Transfer mit der Hetzner-Konsole abgleichen.

Der Benutzer hat den erfolgreichen interaktiven SSH-Zugang bestätigt. Der konfigurierte `tt_bogen_ed25519` ist passphrasegeschützt. In der Agent-Ausführungsumgebung ist kein SSH-Agent verfügbar; der dortige Batch-Test schlägt weiterhin fehl. Dies widerlegt den erfolgreichen interaktiven Zugang nicht. Auf dem Server wurde nichts installiert oder verändert. Linux-Ausführung von Nginx, systemd und SQLCipher müssen dort noch geprüft werden.

| Pfad | Inhalt / Rechte |
| --- | --- |
| `/var/www/tt-bogen/releases/RELEASE_ID` | Programmdateien, Eigentümer root, Dienst nur lesend |
| `/var/www/tt-bogen/current` | Link auf das aktive Release |
| `/var/lib/tt-bogen/tt_website.encrypted.db` | SQLCipher-Datenbank, `tt-bogen:tt-bogen`, 0600 |
| `/var/lib/tt-bogen/uploads` | Persistente Bilder und Downloads, Dienstkonto, Verzeichnisse 0700 |
| `/var/lib/tt-bogen/data-protection` | Persistente Cookie-/CSRF-Schlüssel, Dienstkonto, 0700 |
| `/etc/tt-bogen/database.key` | Vorhandener Datenbankschlüssel, `root:tt-bogen`, 0640 |
| `/etc/tt-bogen/secrets.json` | Bestehende Passwort-Hashes und spätere SMTP-Zugangsdaten, 0640 |
| `/etc/tt-bogen/environment` | Pfade, Hosts und Betriebsoptionen, 0640 |
| `/etc/systemd/system/tt-bogen.service` | Dienstdefinition |
| `/etc/nginx/sites-available/tt-bogen` | Aktive Reverse-Proxy-Konfiguration |
| `/usr/local/lib/tt-bogen` | Root-eigene Betriebsskripte |
| `/var/backups/tt-bogen` | Geschützte Sicherungen ohne Datenbankschlüssel |

Nginx leitet sämtliche Dateianfragen und Blazor-/SignalR-Verbindungen an `127.0.0.1:5000` weiter. Es gibt keine direkte statische Freigabe der Uploads. Die Anwendung prüft selbst, welche Galeriebilder öffentlich sind. Port 5000 bleibt geschlossen.

Benötigt werden der eigene SSH-Key, ein separat geprüfter SSH-Hostschlüssel, sudo-Berechtigung, die vorhandenen Daten und der vorhandene Datenbankschlüssel. Später kommen DNS-Verwaltungszugriff und die SMTP-Zugangsdaten hinzu. Diese Dokumentation enthält keine aktiven Passwörter oder Schlüssel.

## 2. SSH und zwei Administratoren

Auf Windows:

```powershell
ssh -i "$env:USERPROFILE/.ssh/tt_bogen_ed25519" ttadmin@116.203.86.126
```

Den Host-Fingerprint mit der Hetzner-Konsole vergleichen. Nicht blind übernehmen und Hostprüfung nicht deaktivieren. Bei `Permission denied (publickey)` über den bereits funktionierenden Administrationszugang prüfen, ob die **öffentliche** `.pub`-Datei im richtigen `authorized_keys` steht. Ein passwortgeschützter privater Schlüssel wird für die Skripte mit dem eigenen SSH-Agent entsperrt. Private Schlüssel nicht auf den Server oder an den Kollegen kopieren.

Beide Skripte unterstützen `-Server`, `-RemoteUser`, `-SshKey` und `-InteractiveSsh`. Ohne die letzte Option gilt `BatchMode=yes`: Es erscheint keine Passphrase-Abfrage. Ein lesender SSH-Vorabtest erfolgt vor Build/privater Kopie. Bei `-PublishOnly` beziehungsweise `-PrepareOnly` wird kein SSH benötigt.

Mit SSH-Agent: einmalig in einer **als Administrator geöffneten lokalen PowerShell** `Set-Service ssh-agent -StartupType Manual` und `Start-Service ssh-agent` ausführen. Anschließend in der normalen PowerShell `ssh-add "$env:USERPROFILE\.ssh\tt_bogen_ed25519"` und `ssh-add -l`. Die Passphrase ausschließlich in die Eingabeaufforderung eingeben, nicht als Skriptargument speichern.

Ohne Agent: bei beiden Skripten `-InteractiveSsh` verwenden. SSH/SCP kann dann bei jeder Verbindung erneut nach der Passphrase fragen. Die Hostschlüsselprüfung bleibt in beiden Modi strikt. Ein späteres `sudo` kann unabhängig davon das Linux-Passwort von `ttadmin` verlangen.

### Konkrete PowerShell-Reihenfolge ohne SSH-Agent

Die folgenden Befehle sind zur späteren eigenen Ausführung vorgesehen. Schritt 2 überträgt ausschließlich Programmdateien; Schritt 3 verändert die Serverinstallation; Schritt 4 überträgt und installiert erstmals Datenbank und Originalschlüssel. Keiner dieser Schritte aktiviert die Website. `-Activate` und `activate.sh` hier **nicht** ausführen.

```powershell
# 1. Im Projektordner: Server-IP mit der Hetzner-Konsole abgleichen.
Set-Location 'C:\Users\Daniel Fregin\source\repos\DAPI_TT_Vereinsportal\TT_Website'
$Server = '116.203.86.126'
$Key = "$env:USERPROFILE\.ssh\tt_bogen_ed25519"
ssh -o StrictHostKeyChecking=yes -o IdentitiesOnly=yes -i $Key "ttadmin@$Server" 'id -un; hostname; uname -m; dotnet --list-runtimes; systemctl is-active nginx'
if ($LASTEXITCODE -ne 0) { throw 'Verbindungstest fehlgeschlagen.' }

# 2. Programm und Betriebsskripte bereitstellen, ohne Aktivierung.
./deploy.ps1 -Server $Server -RemoteUser ttadmin -SshKey $Key -InteractiveSsh
if ($LASTEXITCODE -ne 0) { throw 'Staging fehlgeschlagen.' }
# Die vom Skript ausgegebene Release-ID exakt hier einsetzen:
$ReleaseId = 'RELEASE_ID_AUS_DER_AUSGABE'
if ($ReleaseId -notmatch '^\d{8}T\d{6}Z-[a-f0-9]{8}$') { throw 'Echte Release-ID einsetzen.' }

# 3. Nach Freigabe: Dienstbenutzer und Verzeichnisse installieren; kein Start.
ssh -t -o StrictHostKeyChecking=yes -o IdentitiesOnly=yes -i $Key "ttadmin@$Server" "sudo bash ~/.local/share/tt-bogen-deploy/$ReleaseId/hosting/linux/install.sh --apply"
if ($LASTEXITCODE -ne 0) { throw 'Serverinstallation fehlgeschlagen.' }

# 4. Lokale Website JETZT beenden. Erst dann Daten und Originalschluessel importieren.
./initialize-data.ps1 -Server $Server -RemoteUser ttadmin -SshKey $Key -InteractiveSsh -LocalWebsiteStopped -Apply
if ($LASTEXITCODE -ne 0) { throw 'Erstimport fehlgeschlagen; nicht blind wiederholen.' }

# 5. Nur Dateivorhandensein und Rechte kontrollieren, keine Inhalte ausgeben.
ssh -t -o StrictHostKeyChecking=yes -o IdentitiesOnly=yes -i $Key "ttadmin@$Server" 'sudo stat -c "%a %U:%G %n" /etc/tt-bogen/database.key /etc/tt-bogen/secrets.json /var/lib/tt-bogen/tt_website.encrypted.db; systemctl is-active tt-bogen.service'
```

Beim abschließenden Diensttest ist `inactive` vor der Aktivierung erwartet; `systemctl is-active` liefert dafür einen Rückgabewert ungleich null. Die vollständige SQLCipher-Prüfung auf Linux folgt bei der gesondert freizugebenden Release-Aktivierung; ein erfolgreicher Transfer allein beweist noch keine erfolgreiche Entschlüsselung unter Linux. Die Originaldateien bleiben lokal erhalten. Mit geladenem SSH-Agent können die beiden `-InteractiveSsh`-Optionen entfallen.

Ein vorhandener Administrator kann einen zweiten benannten Administrator anlegen:

```bash
sudo adduser kollege
sudo usermod -aG sudo kollege
sudo install -d -o kollege -g kollege -m 0700 /home/kollege/.ssh
sudoedit /home/kollege/.ssh/authorized_keys
sudo chown kollege:kollege /home/kollege/.ssh/authorized_keys
sudo chmod 0600 /home/kollege/.ssh/authorized_keys
```

Dort ausschließlich den öffentlichen Key des Kollegen eintragen. In einer zweiten Sitzung den neuen Zugriff prüfen, bevor eine bestehende Sitzung geschlossen wird. Die vorhandenen Regeln „kein root-Login, keine SSH-Passwortanmeldung“ bleiben bestehen. Das Konto `tt-bogen` ist ausschließlich das nicht interaktive Anwendungskonto.

## 3. Erstbereitstellung Schritt für Schritt

### 3.1 Lokal prüfen und Linux-Paket erstellen

Im Repository in PowerShell:

```powershell
./deploy.ps1 -PublishOnly
```

Das führt die Tests aus und veröffentlicht `TT_Website.csproj` mit `-c Release -r linux-x64 --self-contained false`. Das Ergebnis liegt unter `artifacts/hetzner/RELEASE_ID/`. Das Paket enthält weder Vereinsdaten noch Uploads, Passwort-Hashes, Schlüssel oder Development-Konfiguration. Fehlende Pflichtdateien und unerlaubte Paketdateien brechen das Skript ab.

Nach funktionierendem SSH-Zugang:

```powershell
./deploy.ps1 -Server 116.203.86.126
```

Ohne `-Activate` wird nur in `~/.local/share/tt-bogen-deploy/RELEASE_ID` übertragen. Die Prüfsumme wird kontrolliert. Der Server wird noch nicht umgeschaltet. Ein anderer Administrator verwendet zusätzlich `-RemoteUser kollege -SshKey PFAD_ZUM_EIGENEN_KEY`.

### 3.2 Server einrichten – erst nach Freigabe

Auf dem Server die vom Skript ausgegebene Release-ID verwenden:

```bash
sudo bash ~/.local/share/tt-bogen-deploy/RELEASE_ID/hosting/linux/install.sh --apply
```

Das legt Verzeichnisse, den Dienstbenutzer, systemd-Dateien und Betriebsskripte an. Vorhandene Datenbank, Schlüssel und geheime Konfiguration werden nicht ersetzt. Der Webdienst und die Nginx-Konfiguration werden noch nicht aktiviert.

Voraussetzungen prüfen:

```bash
hostnamectl
uname -m
dotnet --list-runtimes
nginx -v
```

Erwartet: x86_64, `Microsoft.AspNetCore.App 10.0.x`, `Microsoft.NETCore.App 10.0.x`. Den neuesten verfügbaren Sicherheitspatch verwenden. SQLCipher wird als `libe_sqlcipher.so` mitgeliefert, nicht durch ein unverschlüsseltes `sqlite3` ersetzt. Native Abhängigkeiten nach dem ersten Entpacken mit `ldd /var/www/tt-bogen/current/libe_sqlcipher.so` prüfen. Ubuntu benötigt seine normalen CA-Zertifikate und Systembibliotheken; fehlende Pakete anhand von `ldd` gezielt ergänzen.

Falls der Hostname noch abweicht, kann ein Administrator nach Freigabe `sudo hostnamectl set-hostname tt-bogen-web` ausführen.

### 3.3 Vorhandene Daten und Schlüssel einmalig übertragen

Die lokale Website während der Erstkopie beenden. Dadurch gehören Datenbank und Uploads zum selben Zeitpunkt. Dann auf Windows:

```powershell
./initialize-data.ps1 -LocalWebsiteStopped -PrepareOnly
```

Das erzeugt mit SQLCiphers Backup-API eine **verschlüsselte**, WAL-konsistente Kopie. Die vorhandene Datei `.secrets/database.key` wird unverändert übernommen. Die aktiven Passwort-Hashes liegen lokal jetzt in der ignorierten `appsettings.Authentication.json`; das Skript übernimmt sie in die private `secrets.json`. Es werden keine SMTP-Testdaten aus `appsettings.Development.json` übertragen und kein neuer Datenbankschlüssel erzeugt.

Der private Transferordner liegt unter `.secrets/initial-transfer-ID`. Auf Windows wird seine ACL auf das ausführende Konto beschränkt. Dieser Ordner enthält vertrauliche Dateien und gehört weder in Git noch in das normale Release-Paket.

Für Transfer und Installation nach Freigabe:

```powershell
./initialize-data.ps1 -LocalWebsiteStopped -Server 116.203.86.126 -Apply
```

Die Übertragung erfolgt mit SSH/SCP in einen privaten Serverordner (0700); Datei-Prüfsummen werden ohne Ausgabe des Schlüsselmaterials verglichen. `import-data.sh` verweigert das Überschreiben einer vorhandenen Datenbank, eines vorhandenen Schlüssels, einer vorhandenen `secrets.json` oder nicht leerer Uploads. Die Rechte werden wie in der Tabelle gesetzt. Bei einem unvollständigen Erstimport nicht blind wiederholen: Status prüfen; die vorhandenen Dateien werden absichtlich nicht automatisch entfernt.

### 3.4 Anwendung starten – erst nach Freigabe

Die beim Staging angezeigten Werte verwenden:

```bash
sudo /usr/local/lib/tt-bogen/activate.sh \
  ~/.local/share/tt-bogen-deploy/RELEASE_ID/app.tar.gz RELEASE_ID
```

Das prüft Paket, vorhandene Daten und SQLCipher, stoppt gegebenenfalls das alte Release, sichert Daten/Uploads/Konfiguration, prüft das Schema und wechselt `current`. Erst nach erfolgreichem Readiness-Test wird der Dienst für den automatischen Bootstart aktiviert.

Falls eine neue Migration erforderlich ist, bricht das Skript ohne ausdrückliche Option ab. Nach Prüfung der Änderungen und Freigabe den Befehl mit `--allow-migrations` ausführen. Unmittelbar vor der Migration wird zusätzlich eine verschlüsselte Datenbanksicherung angelegt. Der normale Produktionsstart migriert und seedet nicht.

```bash
sudo systemctl status tt-bogen --no-pager
curl --fail http://127.0.0.1:5000/health/ready
sudo ss -lntp
```

Kestrel darf nur auf `127.0.0.1:5000` lauschen. `/health/ready` gibt keine Daten aus und wird vom öffentlichen Nginx gesperrt.

### 3.5 Öffentliche IP-Vorschau aktivieren – gesonderte Freigabe

Vorhandene Nginx-Konfiguration außerhalb von `sites-enabled` sichern:

```bash
sudo cp -a /etc/nginx /root/nginx-before-tt-bogen
sudo ln -s /etc/nginx/sites-available/tt-bogen /etc/nginx/sites-enabled/tt-bogen
```

Falls `/etc/nginx/sites-enabled/default` die bisherige Testseite als `default_server` aktiviert, nach Kontrolle nur diesen Link deaktivieren. Die Zieldatei unter `sites-available` bleibt erhalten. Keine fremden Sites entfernen. Dann:

```bash
sudo nginx -t
sudo systemctl reload nginx
curl -I http://116.203.86.126/
```

Die Vorschau zeigt öffentliche Seiten über die IP. Sie sperrt Logins, Mitgliedsanträge, Stammdatenänderungen und schreibende HTTP-Methoden. Das ist eine vorübergehende Einschränkung der HTTP-Vorschau, keine entfernte Anwendungsfunktion. Vollständige Anmeldung und interaktive Verwaltungsabläufe werden nach HTTPS-Aktivierung getestet. `Hosting__HttpsRedirectionEnabled=false` gilt nur für diese Phase; Produktionscookies bleiben immer `Secure`.

## 4. Updates und Rollback

### Windows-Start per Doppelklick

Auf einem bereits eingerichteten Server mit HTTPS startet ein Doppelklick auf **`deploy.bat`** sofort das produktive Update mit den gespeicherten lokalen Projektdateien. Ein Git-Push ist dafür nicht nötig. Lokale Datenbankinhalte und Benutzeruploads bleiben vom Transfer ausgeschlossen. Für eine rein lokale Prüfung weiterhin `./deploy.ps1 -PublishOnly` verwenden.

Der Starter nutzt Windows PowerShell oder PowerShell 7, das .NET-SDK, OpenSSH, `tar` und `curl.exe`. Er benötigt keine Windows-Administratorrechte. Der geprüfte Hostschlüssel muss bereits bekannt sein. SSH kann mehrmals nach der Passphrase für `%USERPROFILE%\.ssh\tt_bogen_ed25519` fragen. Für die Aktivierung kann zusätzlich das Linux-Passwort von `ttadmin` erforderlich sein.

`deploy.ps1` baut und testet das Projekt mit `dotnet test`, veröffentlicht das Linux-Paket und prüft nach dem Upload die Prüfsumme. `-Activate` aktiviert genau diese Release-ID über das installierte `activate.sh` mit Sicherung und Schemaprüfung. Die Batchdatei gibt keine Migrationen frei.

Mit `-VerifyDeployment` prüft der Starter anschließend den Dienst, das Ziel von `current` und die öffentliche Adresse `https://tischtennis-bogen.de/` einschließlich einer möglichen HTTPS-Weiterleitung zur Vorschauanmeldung. Schlägt erst die Nachkontrolle fehl, kann das neue Release bereits laufen. Vor einem erneuten Versuch die Ausgabe und den Dienststatus prüfen. Das Fenster wartet auf einen Tastendruck.

### Manueller Start

Auf Windows nach Freigabe des Updates:

```powershell
./deploy.ps1 -Server 116.203.86.126 -Activate
```

Nur falls eine geprüfte Migration erforderlich ist:

```powershell
./deploy.ps1 -Server 116.203.86.126 -Activate -AllowMigrations
```

Eine Operationensperre verhindert gleichzeitige Backups, Imports und Aktivierungen. Daten, Uploads, Konfiguration und Data-Protection-Keys liegen außerhalb der Releases und werden von neuen Paketen nicht ersetzt.

Bei einem Startfehler **ohne** Migrationsversuch wird das vorherige Release automatisch wieder ausgewählt und gestartet. Nach einem Migrationsversuch bleibt der Dienst bei Fehlern gestoppt: Ein altes Programm wird nicht unkontrolliert auf einem neuen Schema betrieben. Es wird keine Datenbank automatisch zurückgesetzt. Backup und Migration müssen dann gezielt geprüft werden.

Ein bewusster Code-Rollback auf eine bereits installierte Version:

```bash
ls /var/www/tt-bogen/releases
sudo /usr/local/lib/tt-bogen/rollback-code.sh --apply ALTE_RELEASE_ID
```

Das funktioniert nur bei einem passenden Datenbankschema. Bei neueren oder fehlenden Migrationen verweigert das alte Programm den Start. Für eine Rückkehr vor eine Schemaänderung die vollständige Wiederherstellung aus Abschnitt 5 verwenden. Alte Releases und Backups werden nicht automatisch gelöscht.

## 5. Backups und Wiederherstellung

### Automatische Sicherung

Nach erfolgreicher Erstbereitstellung einmal manuell testen:

```bash
sudo /usr/local/lib/tt-bogen/backup.sh
sudo ls -lh /var/backups/tt-bogen
sudo systemctl enable --now tt-bogen-backup.timer
systemctl list-timers tt-bogen-backup.timer
```

Täglich gegen 03:15 **Serverzeit** (plus bis zu fünf Minuten Zufallsverzögerung) stoppt das Skript die Anwendung kurz. So passen Datenbank, Uploads und Data-Protection-Keys zusammen. Es erstellt über dieselbe getestete SQLCipher-Bibliothek eine verschlüsselte Datenbankkopie, kopiert Uploads sowie geschützte Konfiguration und Data-Protection-Keys und packt alles in ein rootgeschütztes Archiv. Ein zuvor laufender Dienst wird danach neu gestartet. Das Archiv enthält **niemals `database.key`**.

Nicht das normale unverschlüsselte `sqlite3` für Backups benutzen. Eine rohe Kopie der laufenden `.db` ohne WAL ist keine geeignete Sicherung. Die Backup-API berücksichtigt bestätigte WAL-Daten; ihr Ziel bleibt mit dem bestehenden Schlüssel verschlüsselt.

Die Archive enthalten unter anderem SMTP-Konfiguration und Data-Protection-Keys. Deshalb nicht öffentlich ablegen; externe Kopien zusätzlich verschlüsselt speichern. Auf dem 40-GB-Server freien Speicher überwachen:

```bash
df -h /var/lib/tt-bogen /var/backups/tt-bogen
sudo du -sh /var/backups/tt-bogen
sudo journalctl -u tt-bogen-backup --since yesterday --no-pager
```

Zielaufbewahrung: etwa 30 tägliche Sicherungen, sofern das Datenvolumen passt, sowie monatliche Stände extern. Das Skript löscht aus Sicherheitsgründen keine vorhandenen Backups. Verantwortliche müssen Aufbewahrung und Speicherbudget regelmäßig kontrollieren und eine Löschung ausdrücklich selbst freigeben. Ein externes verschlüsseltes Backup-Ziel ist noch einzurichten; lokale und Hetzner-Serverbackups allein genügen bei einem Verlust des Servers nicht.

### Schlüssel separat sichern

Den unveränderten Originalschlüssel aus `.secrets/database.key` in einem getrennten verschlüsselten Offline-/Passworttresor beider berechtigter Administratoren hinterlegen. Keine Kopie in das normale Datenbankarchiv legen. Auch die persistenten Data-Protection-Keys benötigen Schutz; sie sind bereits im geschützten Gesamtsicherungsarchiv enthalten.

Bei Verlust von `database.key` keinen neuen Schlüssel erzeugen. Ohne passende Schlüsselsicherung ist die bestehende Datenbank nicht wiederherstellbar. Die Anwendung bricht bei fehlendem Schlüssel, falschem Schlüssel oder fehlender Datenbank ab; sie erzeugt keinen leeren Ersatz.

### Wiederherstellen – ausdrücklich destruktive Betriebsänderung

Zuerst auf einer isolierten Testinstallation üben. Beide Administratoren müssen wissen, welche Sicherung und welches Release zusammenpassen. Falls sich die Schlüsseldatei auf dem neuen Server noch nicht befindet, zuerst die passende **separat gesicherte Originaldatei** mit den Rechten aus Abschnitt 1 installieren.

Prüfsumme kontrollieren:

```bash
cd /var/backups/tt-bogen
sudo sha256sum -c backup-ZEIT.tar.gz.sha256
```

Nach ausdrücklicher Freigabe:

```bash
sudo /usr/local/lib/tt-bogen/restore.sh --apply /var/backups/tt-bogen/backup-ZEIT.tar.gz
```

Falls das im Archiv vermerkte Release nicht mehr vorhanden ist, zuerst ein kompatibles Release installieren und `--release RELEASE_ID` ergänzen. Das Skript prüft vor dem Austausch die Entschlüsselung und das Schema, stoppt den Dienst, sichert gegebenenfalls den bisherigen Zustand und verschiebt verdrängte Daten nach `/var/lib/tt-bogen/restore-history/ZEIT`. Es entfernt weder alte Uploads noch Backups und überschreibt den Datenbankschlüssel nicht. Nach dem Austausch werden Konfiguration, Datenbank, Uploads und Data-Protection-Keys gemeinsam verwendet. Bei Fehlern den Dienst gestoppt lassen und Logs sowie die aufbewahrten Stände prüfen.

## 6. Domain und HTTPS später aktivieren

Ein Domaintransfer ist für das Hosting nicht zwingend nötig. DNS kann beim bisherigen Anbieter verwaltet werden. Den vorhandenen Authcode nicht in Skripte oder das Repository schreiben.

Erst nach eigener Freigabe beim DNS-Anbieter:

1. Bestehende DNS-Zone inklusive Mail-Einträgen sichern.
2. A-Record für `tischtennis-bogen.de` auf die bestätigte Server-IP setzen.
3. `www` per CNAME auf `tischtennis-bogen.de` oder per A-Record auf dieselbe IP setzen.
4. Vorhandene AAAA-Records prüfen. Kein AAAA auf eine alte oder nicht konfigurierte IPv6-Adresse stehen lassen.
5. MX-, SPF-, DKIM- und DMARC-Einträge für E-Mail erhalten. Ein Webserverwechsel ändert nicht automatisch den Mailanbieter.
6. DNS-Ausbreitung und beide Namen prüfen; lokale Caches und TTL können verzögern.

Erst wenn **beide** Namen tatsächlich diesen Server erreichen, Zertifikat ausstellen:

```bash
sudo apt update
sudo apt install certbot
sudo certbot certonly --webroot -w /var/lib/letsencrypt \
  -d tischtennis-bogen.de -d www.tischtennis-bogen.de
```

Die IP-Vorschau lässt die ACME-Challenge durch. Danach die bisherige Site-Konfiguration sichern, die vorbereitete `/etc/tt-bogen/nginx-https.template` nach `/etc/nginx/sites-available/tt-bogen` übernehmen und in `/etc/tt-bogen/environment` `Hosting__HttpsRedirectionEnabled=true` setzen. Die Domainvorlage enthält die erwarteten Let’s-Encrypt-Pfade. Dann:

```bash
sudo nginx -t
sudo systemctl restart tt-bogen
sudo systemctl reload nginx
sudo certbot renew --dry-run
systemctl list-timers | grep certbot
curl -I https://tischtennis-bogen.de/
curl -I https://www.tischtennis-bogen.de/
```

Zusätzlich nach erfolgreicher Erneuerung einen rootgeschützten Certbot-Deploy-Hook mit `nginx -t && systemctl reload nginx` unter `/etc/letsencrypt/renewal-hooks/deploy/` einrichten, damit Nginx das erneuerte Zertifikat lädt. Kein Zertifikat vor korrektem DNS anfordern.

Die HTTPS-Vorlage hebt die Vorschau-Beschränkungen auf und reicht WebSocket-Upgrades unverändert durch. Alle Uploads bleiben hinter der Anwendung. Die Anwendung akzeptiert Forwarded Headers nur vom lokalen Nginx und genau einen Proxy-Hop. Keine Einstellung verwenden, die allen Proxys vertraut.

## 7. Dienste und Server pflegen

```bash
sudo systemctl status tt-bogen nginx --no-pager
sudo systemctl start tt-bogen
sudo systemctl stop tt-bogen
sudo systemctl restart tt-bogen
sudo journalctl -u tt-bogen -n 100 --no-pager
sudo journalctl -u nginx -n 100 --no-pager
sudo nginx -t
sudo apt update
apt list --upgradable
sudo apt upgrade
sudo ufw status verbose
sudo ss -lntp
```

Updates und Neustarts in einem abgestimmten Wartungsfenster mit aktueller Sicherung ausführen. Bei `sudo reboot` startet der aktivierte Webdienst automatisch. SSH-Port 22 und die Hetzner-Firewall vor Änderungen kontrollieren; keine zusätzlichen Ports freigeben. Auch den installierten .NET-10-Sicherheitspatch regelmäßig prüfen.

Keine Schlüssel oder kompletten `secrets.json`-Inhalte in Chat, Screenshots oder Supportlogs kopieren. `systemctl` und `journalctl` zeigen bewusst nur Betriebsinformationen; EF Sensitive Data Logging wird nicht aktiviert. Data-Protection-Dateien sind unter Linux durch Dateirechte geschützt und nicht zusätzlich mit einem Zertifikat verschlüsselt; nur das Dienstkonto und root dürfen sie lesen.

## 8. E-Mail-Versand und myTischtennis

Unter **Admin → Einstellungen → E-Mail-Versand** zwischen SMTP und Microsoft 365 wählen. Der [Leitfaden für Microsoft Graph](MICROSOFT-365.md) erklärt App-Registrierung, Senderecht für das Vereinspostfach und Testversand. Diese Variante braucht ausgehendes HTTPS zu `login.microsoftonline.com` und `graph.microsoft.com`. Es ist keine Datenbankmigration nötig. Die Website speichert beide Zugänge geschützt in den bestehenden Einstellungen. Die bisherigen Data-Protection-Schlüssel müssen erhalten bleiben.

Die Auswahl im Adminbereich gilt sofort. Bestehende Installationen behalten zunächst SMTP. Für den Versand gilt immer nur die gewählte Versandart. Die gespeicherten Angaben im Portal haben Vorrang vor den folgenden SMTP-Startwerten.

SMTP wird über MailKit ohne Windows-Abhängigkeit angesprochen. In `/etc/tt-bogen/secrets.json` die vorhandenen Abschnitte **beibehalten** und um `EmailSettings` aus `hosting/linux/secrets.example.json` ergänzen. Erforderlich sind SMTP-Server, Port, Absender, Empfänger, Benutzername und Passwort/App-Passwort. Port 587 verwendet verpflichtendes STARTTLS, Port 465 direktes TLS. Das SMTP-Passwort wird nicht verändert. Der bisherige Benutzername-/Absender-Abgleich bleibt erhalten. Bei bestehenden SMTP-Absendern die Vorgaben des Mailanbieters sowie SPF/DKIM beachten.

Nur nach Änderungen an der Konfigurationsdatei den Webdienst neu starten. Den Konfigurationsstatus im Adminbereich prüfen und eine Testmail ausschließlich an einen freigegebenen Empfänger senden. Die Website zeigt Besuchern keine technischen Fehlerdetails. Ein gespeicherter Mitgliedsantrag bleibt bei einem Versandfehler gespeichert. Eine Stammdatenänderung gilt erst als versendet, wenn der Anbieter die Nachricht angenommen hat.

myTischtennis verwendet `HttpClient` und HtmlAgilityPack, keinen Headless-Browser und keine Windows-Browserbibliotheken. Ausgehendes HTTPS, DNS und CA-Zertifikate genügen grundsätzlich. Erlaubt sind ausschließlich `mytischtennis.de` und `www.mytischtennis.de` über HTTPS. Jede Weiterleitung wird geprüft; maximale Antwortgröße ist 5 MiB, die HTTP-Laufzeit 12 beziehungsweise 15 Sekunden. Ein gemeinsamer begrenzter Fünf-Minuten-Cache und eine Abrufsperre vermeiden parallele identische Abrufe und hohe Last. 403/429 werden nicht durch weitere URL-Kandidaten umgangen. Es gibt keinen zeitgesteuerten Scraping-Hintergrunddienst. Nutzungsbedingungen und Zugriffsbeschränkungen des Anbieters beachten.

## 9. Fehlerbehebung

| Problem | Prüfung / nächster Schritt |
| --- | --- |
| IP zeigt alte Nginx-Seite | `sites-enabled`, `default_server`, `nginx -t` und tatsächliche Server-IP prüfen |
| 502 Bad Gateway | `systemctl status tt-bogen`, Readiness auf Loopback, `journalctl -u tt-bogen` |
| Endlose HTTPS-Umleitung | TLS-/Vorschauphase und `Hosting__HttpsRedirectionEnabled` abgleichen; Proxy muss `X-Forwarded-Proto` selbst setzen |
| Login funktioniert über IP nicht | Beabsichtigte HTTP-Vorschau; erst nach HTTPS vollständig testen |
| Dienst startet nicht | Runtime 10, Release-Link, Secrets-Pfade, Leserechte und natives `libe_sqlcipher.so` prüfen |
| Datenbank fehlt / falscher Schlüssel | Exakte Datei und Originalschlüssel prüfen; keine neue Datenbank/keinen neuen Schlüssel erzeugen |
| Schemafehler | Passendes Release oder kontrollierte Migration mit Backup; bei unbekannten neueren Migrationen Wiederherstellungsplan prüfen |
| Upload scheitert | Freier Speicher, Eigentümer `tt-bogen`, persistenter Pfad; Einzelbild max. 10 MiB, Galerie-ZIP max. 250 MiB / 500 Bilder |
| Interne Bilder liefern 404 | Ohne Mitglieder-/Adminrolle beabsichtigt; Gruppenzuordnung und Anmeldung prüfen |
| Dateien nach Update fehlen | `Storage__UploadsPath` und Erstimport prüfen; nicht im Releaseordner hochladen |
| Scraper ohne Daten | Netzwerk/DNS/CA, Anbieterstatus, geänderte HTML-Struktur; keine Schutzsperren umgehen |
| SMTP nicht verfügbar | Konfiguration im Adminbereich, TLS-Port, Anbieterfreigabe und ausgehende SMTP-Erreichbarkeit prüfen |
| Backup fehlgeschlagen | Timerjournal, freier Speicher und `/var/backups/tt-bogen/.work-*` untersuchen; Dienststatus danach kontrollieren |
| Sitzungen nach Update weg | Derselbe persistente Data-Protection-Pfad und `SetApplicationName` müssen erhalten bleiben |

## 10. Prüfbefehle und offene Freigaben

Lokal:

```powershell
dotnet test Tests/TT_Website.Tests/TT_Website.Tests.csproj -c Release
dotnet publish -c Release -o artifacts/security-publish
dotnet run --project tools/HostingSmoke/HostingSmoke.csproj -c Release
./deploy.ps1 -PublishOnly
```

Der Smoke-Test verwendet ausschließlich eigene temporäre verschlüsselte Testdaten, ein kurzfristiges lokales Testzertifikat und temporäre Testpasswörter. Er testet Production über HTTPS, externe Uploads, Seiten, Rollen, Cookies und Sitzungen nach einem Neustart. Er verändert keine Vereinsdaten und versendet keine E-Mails.

Vor Livebetrieb noch offen: funktionierender SSH-Zugang; tatsächliche Linux-Ausführung der nativen Bibliothek; Installation/Import/Aktivierung nach Freigabe; `nginx -t`, WebSocket-Verbindung und Wiederherstellungsübung auf dem Server; verschlüsseltes externes Backup-Ziel; SMTP-Zugang und freigegebene Testmail; visuelle Browserprüfung; spätere DNS-/HTTPS-Freigabe. Impressum und Datenschutz sind technisch erreichbar, ihre inhaltliche Freigabe bleibt bei den Vereinsverantwortlichen.

Technische Referenzen: [ASP.NET Core hinter Nginx](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/linux-nginx?view=aspnetcore-10.0), [vertrauenswürdige Proxys](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0), [SQLCipher-API](https://www.zetetic.net/sqlcipher/sqlcipher-api/).
