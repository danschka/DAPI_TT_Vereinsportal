# Temporärer Zugangsschutz

Der globale Schutz ist standardmäßig über `PreviewAccess:Enabled` in `appsettings.json` eingeschaltet. Unter `/preview-login` wird ein eigenes Zugangspasswort gegen `PreviewAccess:PasswordHash` geprüft. Der Hash liegt lokal in der ignorierten `appsettings.Authentication.json`. Vor dem ersten Deployment dieser Version den Abschnitt `PreviewAccess` aus dieser Datei in die bestehende `/etc/tt-bogen/secrets.json` übernehmen. Die übrigen Einträge beibehalten. Ohne den Hash ist die Anmeldung zur Vorschau gesperrt.

Der Schutz umfasst Seiten, Admin- und Mitgliederanmeldung, statische Dateien, Uploads und Blazor-Verbindungen. Nur die Zugangsanmeldung und die bereits auf Loopback beschränkte Bereitschaftsprüfung sind ohne Zugangssitzung erreichbar. Die Zugangssitzung gilt maximal acht Stunden ohne Aktivität und erteilt keine Admin-Rechte. Für die Bearbeitung ist weiterhin die normale Admin-Anmeldung erforderlich. Fehlversuche werden begrenzt; das Formular ist gegen CSRF geschützt.

Zur öffentlichen Freigabe `PreviewAccess:Enabled` auf `false` setzen oder im Hosting `PreviewAccess__Enabled=false` konfigurieren und die Anwendung neu starten. Während der Befüllung muss der Wert `true` bleiben. Die Änderung wird mit dem nächsten Deployment wirksam.
