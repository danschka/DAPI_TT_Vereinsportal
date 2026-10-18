# Projektprüfung vom 15.10.2026

Dies dokumentiert den früheren lokalen Zwischenstand. Die aktuelle Prüfung der Hetzner-Vorbereitung steht in [hosting/PRUEFUNG.md](hosting/PRUEFUNG.md).

Die Anwendung wurde geprüft, bereinigt und lokal mit einer isolierten verschlüsselten Testdatenbank ausgeführt. Die vorhandene Vereinsdatenbank wurde für diese Prüfung nicht verändert.

## Änderungen

- Alle Adminseiten verlangen jetzt auch beim Routing innerhalb von Blazor die Adminrolle. Mitglieder werden bei fehlender Anmeldung zum Mitgliederlogin geführt.
- Direkte Galerie-Dateianfragen prüfen die Gruppenfreigabe. Interne und nicht zugeordnete Galeriebilder sind für anonyme Besucher gesperrt. Galerieantworten verwenden `private, no-store`. Öffentliche CMS-Seiten geben keine internen Gruppen aus.
- Uploadordner akzeptieren ausschließlich einfache Ordnernamen. Pfadprüfungen berücksichtigen Verzeichnisgrenzen und das jeweilige Betriebssystem; Dateien außerhalb von `uploads` können nicht über ähnlich benannte Nachbarordner gelöscht werden.
- Beide Uploadwege verwenden denselben begrenzten Schreibvorgang. Tatsächliche Streamgrößen werden während des Lesens geprüft, fehlerhafte Teiluploads entfernt und Bildsignaturen mit der Dateiendung abgeglichen.
- Unveröffentlichte News sind nicht mehr über erratene Beitragsnummern abrufbar. Die Adminbearbeitung bleibt möglich.
- Ausgehende myTischtennis-Anfragen erlauben ausschließlich die vorgesehenen HTTPS-Hosts, prüfen jede Weiterleitung und begrenzen Weiterleitungen, Antwortgröße und Laufzeit. Importierte Newslinks und Bild-URLs werden ebenfalls geprüft.
- Externe Navigations-, Karten- und Sponsorlinks akzeptieren ausschließlich HTTP(S), keine ausführbaren URI-Schemata. Öffentliche Formular- und Ranglistenfehler enthalten keine technischen Ausnahmedetails mehr.
- Gemeinsamer CSRF-Filter ersetzt wiederholte Prüfungen und liefert bei ungültigem Token HTTP 400. Produktionscookies benötigen HTTPS. Sicherheitsheader gegen MIME-Verwechslung und fremde Einbettung sind gesetzt.
- Datenbank und Schlüssel dürfen nicht unter `wwwroot` liegen. Exporte werden erst nach erfolgreicher Integritätsprüfung an die Zielstelle verschoben. Neu erzeugte Schlüsseldateien erhalten auf Unix ausschließlich Besitzer-Lese- und Schreibrechte. Die Datenbankverbindung wird einmal beim Start konfiguriert.
- Ungenutzte Download-Abfragemethode, doppelte Uploadlogik, doppelte Dateipfadprüfung und redundante Fehlerbehandlungen entfernt.

## Prüfergebnis

| Prüfung | Ergebnis |
| --- | --- |
| Release-Build und Publish | Erfolgreich, keine Compilerwarnungen oder Fehler |
| Automatisierte Tests | 71 bestanden, 0 fehlgeschlagen, 0 übersprungen |
| HTTP-Prüfungen der veröffentlichten Anwendung | 99 bestanden |
| NuGet-Prüfung einschließlich transitiver Pakete | Keine bekannten verwundbaren Pakete laut abgefragten Quellen |
| Veröffentlichungspaket | Keine Datenbanken, Schlüsseldateien oder Entwicklungskonfiguration enthalten |
| Statisches Endpoint-Manifest | Keine Upload-Endpunkte, die die Galerieprüfung über Fingerprint-Aliasse umgehen könnten |
| `git diff --check` | Keine Fehler |

Die HTTP-Prüfung umfasste alle öffentlichen Routen ohne Parameter, die 41 aktiven CMS-Testseiten, eine Mannschaftsdetailseite, sämtliche Adminseiten einschließlich Newsbearbeitung, beide gewünschten Passwörter, die Ablehnung alter Passwörter, Rollentrennung, Dateizugriff, CSRF-Ablehnung und das Login-Limit. Die Testdatenbank wurde danach entfernt.

Die zusätzlichen Regressionstests stehen in `Tests/TT_Website.Tests`. Der letzte Testbericht liegt lokal unter `Tests/TT_Website.Tests/TestResults/security-regression.trx`. Das geprüfte Publish liegt lokal unter `artifacts/security-publish`; Datenbank und Schlüssel müssen gemäß `SERVERBEREITSTELLUNG.md` separat eingerichtet werden.

## Grenzen der Prüfung

Es erfolgte keine visuelle Browserprüfung auf Desktop/Mobilgeräten und kein echter SMTP-Versand. Die Konfiguration des tatsächlichen Zielservers, dessen HTTPS-/Proxy-Einstellungen, Betriebssystemrechte und Runtime-Updates wurden nicht geprüft. Die HTTP-Prüfung bestätigt die lokalen Seitenantworten und Sicherheitsregeln, nicht die dauerhafte Erreichbarkeit oder fachliche Richtigkeit externer myTischtennis-Inhalte.

Für den Server insbesondere beachten: Galerie-Dateien über die ASP.NET-Anwendung ausliefern; eine separate statische Freigabe durch Webserver oder CDN würde die Anwendungsprüfung umgehen. Details stehen in `SERVERBEREITSTELLUNG.md`.
