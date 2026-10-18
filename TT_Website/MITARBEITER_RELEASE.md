# Lokaler Mitarbeiter-Release

Der Ordner `artifacts` wird absichtlich nicht über Git verteilt. Jeder Mitarbeiter erzeugt dort seine eigene ausführbare Version mit:

```text
Mitarbeiter-Release-erstellen.bat
```

## Erstes Einrichten

1. `Mitarbeiter-Release-erstellen.bat` doppelt anklicken.
2. Die verschlüsselte `tt_website.encrypted.db` nach `artifacts\TT_Website_Mitarbeiter_win-x64` kopieren und den Schlüssel separat gemäß [SERVERBEREITSTELLUNG.md](SERVERBEREITSTELLUNG.md) konfigurieren. Eine vorhandene Klartextdatenbank zuerst mit dem dort beschriebenen Export übernehmen.
3. Die vorhandene `appsettings.Authentication.json` bleibt im Repository-Arbeitsordner und wird nicht ins Publish kopiert. Der lokale Launcher findet Schlüssel, Authentifizierungskonfiguration, Uploads und Data-Protection-Keys dort automatisch. Bei einem abweichenden Speicherort die im Launcher verwendeten Umgebungsvariablen vorher selbst setzen.
4. Im erzeugten Ordner `Website_starten.bat` ausführen. Er bindet ausschließlich `localhost` und verwendet die lokale Development-Umgebung.

## Nach einem Pull

1. Die laufende Website beenden.
2. `Mitarbeiter-Release-erstellen.bat` erneut ausführen.
3. `Website_starten.bat` starten.

Der Publish aktualisiert die Programmdateien, löscht aber keine vorhandene `tt_website.encrypted.db`. Ausschließlich in Development werden Migrationen und lokale Seeds beim Start ausgeführt. Production verlangt einen vorhandenen passenden Datenbankstand und führt keine Seeds aus. Lokale Datenbanken, Uploads, Authentifizierungskonfiguration und der gesamte `artifacts`-Ordner bleiben unveröffentlicht.

Uploads liegen für den lokalen Launcher dauerhaft unter `wwwroot\uploads` im Repository-Arbeitsordner. Hetzner verwendet dagegen die getrennten Verzeichnisse und Abläufe aus [DEPLOYMENT.md](DEPLOYMENT.md).
