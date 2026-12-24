# Cookie-Einstellungen und externe Inhalte

## Was der Browser speichert

| Name | Zweck | Dauer |
|---|---|---|
| TT_Website.Admin | Gemeinsames Authentifizierungsschema für den Admin- oder Mitgliederzugang, je nach Anmeldung | Sitzungscookie, Ticket 2 Stunden mit möglicher Verlängerung |
| TT_Website.Preview | Zugang bei aktiviertem Vorschaupasswort | Sitzungscookie, Ticket 8 Stunden mit möglicher Verlängerung |
| .AspNetCore.Antiforgery.* | Schutz vor fremden Formularabsendungen, Name mit Anwendungssuffix | Browsersitzung |
| __Host-IG-Connect | Bindet die Instagram-Freigabe an den gestarteten Browser | HTTPS, höchstens 15 Minuten, beim Callback gelöscht |
| tt-consent | Local Storage dieser Website mit media (ja/nein), time (Zeitpunkt in Millisekunden) und version | Standard 180 Tage ab Auswahl |

Die ersten vier sind technisch notwendige Cookies und werden abhängig von der genutzten Funktion gesetzt. Die lokale Auswahl wird auch bei Ablehnung gespeichert. Die Website fügt keine eigene Statistik, Marketing-Pixel oder Werbeprofile hinzu. Blazor verwendet für interaktive Komponenten eine Serververbindung. Temporäre Framework-Daten, Browsererweiterungen und Anbietercookies nach einem externen Aufruf sind von der vereinseigenen Auswahl zu unterscheiden.

## Auswahl und Widerruf

Beim Erstbesuch sind nur technische Funktionen aktiv. „Alle akzeptieren“ schaltet die einzige optionale Kategorie **Externe Medien** ein. „Nur notwendige Cookies“ blockiert sie. Über „Einstellungen“ kann man sie einzeln an- und abwählen. Unter „Cookie-Einstellungen“ im Footer oder in der Datenschutzerklärung lässt sich die Entscheidung jederzeit ändern. Bei gesperrtem Browserspeicher gilt die Auswahl nur für das aktuelle Dokument. Andere Geräte oder Browser entscheiden separat.

Karten (Google Maps oder die im CMS eingetragene Karte) und externe myTischtennis-Newsbilder erhalten ihre externe Quelle erst nach Zustimmung. Solange diese fehlt, erscheinen ein Kartenhinweis oder das Vereinslogo. YouTube, Twitch und Hallenkamera benötigen zusätzlich einen bewussten Start. Ein Widerruf entfernt Quellen und beendet einen aktiven TV-Player durch Neuladen. Bereits übertragene Daten können nicht zurückgerufen werden. Anbieter-Cookies lassen sich in den Browsereinstellungen löschen.

Instagram-Medien werden auf dem Server verarbeitet. Die Website lädt die gespeicherten Newsbilder lokal. Die Links zu Instagram, Regionalinfo und Bewegungslandkarte sind normale externe Links. Serverseitige Abrufe von Vereinsinformationen und die Übermittlung von Formularen sind eigenständige Datenverarbeitungen.

## Betrieb und Datenschutz

- Über `Consent:Days` eine Gültigkeit von 1 bis 365 Tagen einstellen. Standard ist 180. Bei Änderungen am Zweck oder den Diensten `Consent:Version` von „1“ auf einen neuen Wert erhöhen und die Texte aktualisieren. Nach dem Neustart und dem nächsten Aufruf wird erneut gefragt.
- Beim Einbau neuer Widgets alle externen Quellen einschließlich Vorschaubilder prüfen. Vor Freigabe im privaten Fenster mit dem Netzwerkprotokoll kontrollieren, welche Anbieter tatsächlich kontaktiert werden. Der automatisierte Test `Tests/Browser/portal.py` nutzt Playwright, standardmäßig Edge und ein isoliertes Testportal auf 127.0.0.1 Port 5368. Keine Produktivdaten einsetzen.
- Die öffentliche Seite `/datenschutz` wurde technisch ergänzt. Vor Onlinegang Verantwortliche, Kontakt, Empfänger und Betreiber, eingesetzte Karten- und Streamingdienste, tatsächliche Drittanbieter-Cookies, Zwecke, Rechtsgrundlagen, Drittlandtransfers, Löschfristen, Auftragsverarbeitung, Rechte und Widerruf mit den realen Einstellungen abgleichen. Anbieter- und Cookie-Listen anhand eines genehmigten Tests nach Zustimmung vervollständigen. Es gibt kein zentrales Einwilligungsregister. Erforderlichen Nachweis und Einteilung rechtlich prüfen lassen, insbesondere nach [§ 25 TDDDG](https://www.gesetze-im-internet.de/ttdsg/__25.html).
