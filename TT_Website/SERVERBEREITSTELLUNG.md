# Verschlüsselte Datenbank und Anmeldung

**Für Hetzner gilt die vollständige aktuelle Anleitung in [DEPLOYMENT.md](DEPLOYMENT.md).** Dort sind persistente Linux-Pfade, kontrollierte Migrationen, Transfer, Backups und die Freigaben für Aktivierung/DNS beschrieben. Die nachfolgenden allgemeinen Hinweise ersetzen diese Anleitung nicht.

Die beiden Zugänge verwenden gesalzene ASP.NET-Identity-Passwort-Hashes (PBKDF2-SHA512, 210.000 Iterationen). Die vorhandenen Hashes liegen lokal in der ignorierten `appsettings.Authentication.json`, auf Hetzner in `/etc/tt-bogen/secrets.json`. Sie sind nicht im Publish-Paket enthalten. Alte Klartext-Einstellungen `AdminSettings:Password` werden nicht mehr verwendet.

Die aktive Datenbank heißt `tt_website.encrypted.db` und ist mit SQLCipher verschlüsselt. Der zufällige Schlüssel liegt lokal in `.secrets/database.key`. Ohne Schlüssel startet die Anwendung nicht. Schlüssel und Datenbank sind von Git und automatischem Publish ausgeschlossen.

## Übernahme auf den Server

1. Laufende Website vor der abschließenden Datenübernahme beenden, damit danach keine Änderungen in der alten Datenbank fehlen.
2. Anwendung neu veröffentlichen (`dotnet publish -c Release` bzw. vorhandenes Release-Skript); alte Release-Ordner enthalten weiterhin die alte Anwendung und müssen aktualisiert werden.
3. `tt_website.encrypted.db` separat übertragen; auf Hetzner nach `/var/lib/tt-bogen/tt_website.encrypted.db`, konfiguriert über `ConnectionStrings__DefaultConnection`. Die alten unverschlüsselten Dateien `tt_website.db`, `tt_website.db-wal`, `tt_website.db-shm` und weitere lokale Datenbankkopien **nicht** hochladen.
4. Den Schlüssel separat in einer nur für root und das Dienstkonto lesbaren Datei außerhalb des Webverzeichnisses speichern. `DatabaseSecurity__KeyFile=/etc/tt-bogen/database.key` setzen. Production akzeptiert keinen Inline-Schlüssel über `DatabaseSecurity__Key`. Den Schlüssel nicht in Git, öffentliche Dateien oder das Release-ZIP aufnehmen.
5. `wwwroot/uploads` bei Bedarf separat übernehmen. HTTPS am Server einrichten und Anmeldungen auf dem Zielserver prüfen.
6. Schlüssel und verschlüsselte Datenbank separat gesichert aufbewahren. Schlüsselverlust bedeutet Datenverlust. Lokale unverschlüsselte Sicherungen weiterhin gegen fremden Zugriff schützen; nach überprüfter Übernahme nach dem eigenen Sicherungskonzept entfernen.

Bei erneuter Übernahme einer Klartextdatenbank: Anwendung beenden, das bisherige verschlüsselte Ziel separat sichern und aus dem Arbeitsverzeichnis verschieben, dann `dotnet run -c Release -- --encrypt-database` ausführen. Der Befehl exportiert `tt_website.db` einschließlich bestätigter WAL-Daten, bewahrt das Original und prüft die verschlüsselte Kopie. Ein vorhandenes Ziel wird absichtlich nicht überschrieben. Einen vorhandenen Schlüssel beibehalten.

Verschlüsselung schützt eine entwendete Datenbankdatei ohne Schlüssel. Das laufende Programm benötigt den Schlüssel; Personen mit vollständigem Serverzugriff können daher auch auf Daten zugreifen. Passwort-Hashes machen die Passwörter nicht direkt lesbar, verhindern aber keine Rateversuche gegen schwache Passwörter. Loginversuche sind serverseitig begrenzt.

Die Datenbankverschlüsselung verschlüsselt keine Bilder oder Dokumente unter `wwwroot/uploads`. Die Anwendung prüft Galerie-Dateien vor der Auslieferung: Ohne Anmeldung sind nur Bilder mit mindestens einer öffentlichen Gruppenzuordnung erreichbar. Interne und nicht zugeordnete Galeriebilder benötigen die Rolle `Member` oder `Admin`. Galerieantworten werden mit `private, no-store` ausgeliefert. CMS-Seiten zeigen ausschließlich öffentliche Gruppen.

Galeriebilder müssen immer über die ASP.NET-Anwendung ausgeliefert werden. Keine separate statische Freigabe für `uploads/gallery` in Nginx, IIS oder einem CDN einrichten. Eventuelle ältere öffentliche CDN-Kopien müssen nach einer Änderung der Sichtbarkeit entfernt werden. Bei einem HTTPS-Reverse-Proxy die vertrauenswürdige Weitergabe des ursprünglichen Schemas entsprechend dem Hoster einrichten; Produktionscookies werden ausschließlich über HTTPS gesendet.

myTischtennis-Importe akzeptieren ausschließlich HTTPS auf `mytischtennis.de` oder `www.mytischtennis.de` am Standardport, einschließlich geprüfter Weiterleitungen. Andere Importziele werden abgelehnt. Zeit und Antwortgröße sind begrenzt.

Technische Grundlage: [Microsoft: SQLite-Verschlüsselung](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/encryption).
