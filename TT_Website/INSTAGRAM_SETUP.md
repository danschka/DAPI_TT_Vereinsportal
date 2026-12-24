# Instagram für die Vereinswebsite einrichten

Die Integration liest eigene Beiträge eines professionellen Vereinskontos. Sie verwendet **Instagram API with Instagram Login**. Für den Import braucht der Verein weder ein kostenpflichtiges Zusatzprodukt noch eine Verknüpfung über Facebook Login. Die Website schreibt nichts auf Instagram. Die Veröffentlichung auf der Website erfolgt ausschließlich nach Freigabe.

## 1. Voraussetzungen und Zuständigkeit

- Mit dem Kontoverantwortlichen den Benutzernamen und den Kontotyp Business oder Creator abstimmen. Ein persönliches Konto reicht für diesen Ablauf nicht aus. Eine Umstellung entscheidet der Verein.
- Die Meta-App unter Vereinskontrolle anlegen. Den Zugang zur App und zu den Server-Secrets auf Verantwortliche begrenzen. Wiederherstellung und Stellvertretung organisieren.
- Vor der Verbindung Rechte zur Übernahme von Bildern und Texten prüfen, besonders bei Jugendlichen. Speicherfristen, Widerrufe, Löschanfragen, erlaubte Medienkopien und etwaige Verpflichtungen zur Datenaktualisierung mit den [Meta-Plattformbedingungen](https://developers.facebook.com/terms/) und dem Datenschutzkonzept abgleichen. Diese Version synchronisiert spätere Änderungen oder Löschungen auf Instagram nicht. Website-News, Entwurfshistorie und Backups bei Löschanfragen gesondert prüfen.

## 2. Meta-App

1. Im [App-Dashboard](https://developers.facebook.com/apps/) mit einem berechtigten Entwicklerkonto anmelden, eine App für den Verein erstellen und Kontaktadresse sowie gegebenenfalls das Business-Portfolio hinterlegen. Den Anwendungsfall für Instagram hinzufügen und **API setup with Instagram login** wählen. Die Bezeichnungen hängen von der Dashboard-Sprache ab.
2. In der Instagram-Einrichtung die **Instagram App ID** und das dazugehörige **Instagram App Secret** übernehmen. Keine Zugangsdaten in Quelltext, Screenshots, Chats, Tickets oder die öffentliche Konfiguration kopieren.
3. Unter der Einrichtung von Instagram Business Login genau `https://tischtennis-bogen.de/instagram/callback` als zulässige OAuth-Weiterleitung speichern. Host, Schema, Port und Pfad müssen mit der Website übereinstimmen. Kein zusätzlicher Schrägstrich, keine Parameter. Die Website-Adresse ist `https://tischtennis-bogen.de/`. Der Einmallink ist keine Callback-Adresse.
4. Nur **instagram_business_basic** für Profil und eigene Medien anfordern. Keine Rechte für Veröffentlichung, Nachrichten, Kommentarverwaltung oder Insights. Es werden keine Webhooks gebraucht.
5. Für die Entwicklung berechtigte App-Rollen bzw. Testkonten hinterlegen und die Einladung vom Kontoinhaber annehmen lassen. Vor Nutzung außerhalb der Rollen prüfen, welche Zugriffsstufe Meta für den konkreten Kontobesitz gewährt. Für fremd verwaltete Konten kann Advanced Access mit App Review und Unternehmensverifizierung nötig sein. Die im Dashboard verlangten Angaben zu Datenschutz, Deautorisierung, Datenlöschung, Kontakt und App-Domain vervollständigen. Für die Prüfung den Ablauf mit Bildschirmaufnahme, Berechtigungszweck und Testanleitung belegen. Falls Meta gesonderte Lösch- oder Widerrufs-Endpunkte verlangt, diese vor Freischaltung separat bereitstellen. Der Login-Callback erfüllt diese Aufgabe nicht. Erst nach Freigabe und Prüfung der Anforderungen in den produktiven Modus wechseln.

Siehe [Meta-Einstieg](https://developers.facebook.com/docs/instagram-platform/instagram-api-with-instagram-login/get-started/), [Business Login und Token](https://developers.facebook.com/docs/instagram-platform/instagram-api-with-instagram-login/business-login/) und [Versionsänderungen](https://developers.facebook.com/docs/graph-api/changelog/).

## 3. Konfiguration

Diesen Abschnitt in die **bestehende** geheime JSON-Datei aufnehmen, nach Einsetzen der Werte auf gültiges JSON und Dateirechte prüfen. Andere Einstellungen und Schlüssel erhalten. Leere Werte lassen die Verbindung unkonfiguriert.

```json
{
  "Instagram": {
    "AppId": "",
    "AppSecret": "",
    "Username": "tischtennis1883bogen",
    "RedirectUri": "https://tischtennis-bogen.de/instagram/callback",
    "Version": "v27.0"
  }
}
```

- **Lokal** eignen sich die ignorierte `appsettings.Authentication.json` oder geschützte Umgebungsvariablen wie `Instagram__AppId`. Für die automatisierten Tests sind keine Zugangsdaten erforderlich. Sie simulieren Meta. Für einen späteren echten Entwicklungstest eine eigene HTTPS-Testdomain mit passendem vertrauenswürdigem Zertifikat, eigener registrierter Callback-Adresse und isolierter Datenbank verwenden. Den produktiven Callback nicht für einen lokalen Test eintragen. Ohne HTTPS ist die Autorisierung gesperrt.
- **Hetzner** liest über `Hosting__SecretsFile` die Datei `/etc/tt-bogen/secrets.json` (root:tt-bogen, 0640). Umgebungsvariablen haben Vorrang. Änderungen erst bei einem genehmigten Neustart bzw. Release wirksam machen. Den SQLCipher-Schlüssel in `/etc/tt-bogen/database.key` separat sichern. Er ist absichtlich vom Archiv ausgenommen. Die Datenbank unter `/var/lib/tt-bogen/` und den Schlüsselring `/var/lib/tt-bogen/data-protection` erhalten und mit dem vorhandenen Verfahren sichern. Der Verlust des Schlüsselrings betrifft auch ausstehende E-Mails.
- **Vor dem ersten Login** HTTPS, vertrauenswürdige Proxy-Header, korrekte Uhrzeit und ausgehenden HTTPS-Zugriff prüfen. Bei Meta erfolgen Tokenanfragen teils per GET. Keine vollständigen URLs, Querystrings, Referrer, HTTP-Bodies oder Header in Traces, Fehler- oder Proxy-Logs aufzeichnen. Die Nginx-Vorlage `hosting/nginx/tt-bogen-https.conf` nimmt beide Instagram-Pfade vom HTTPS-Zugriffsprotokoll aus. Das ist eine lokale Vorlage. Aktive Konfiguration und weitere Logziele vorab separat durch den Betreiber prüfen lassen. Die Anwendung schaltet die HTTP-Client-Logger der Integration aus.
- **Release** gemäß [Deployment-Anleitung](DEPLOYMENT.md) vorbereiten. Zuerst Sicherung, Wiederherstellbarkeit und Speicherplatz prüfen. Die Migration `20261224141549_PortalWorkflows` braucht die bestehende ausdrückliche Migrationsfreigabe. Die Dateien `libSkiaSharp.so` und `libe_sqlcipher.so` müssen im linux-x64-Paket liegen. Den normalen Dienst `tt-bogen.service` und HTTPS nach einer späteren Aktivierung kontrollieren. Kein zusätzlicher Cronjob.

## 4. Verbinden und prüfen

Unter **Administration → Instagram** (`/admin/instagram`) entweder selbst „Mit Instagram verbinden“ wählen oder „Autorisierungslink erstellen“ nutzen. Den vollständigen Link einmalig vertraulich zusammen mit [dieser Kurzanleitung](INSTAGRAM_ADMIN.md) weitergeben. Der Link ist 15 Minuten ab Erstellung gültig. Ein neuer Link ersetzt den vorherigen. Das Öffnen zeigt zunächst eine Bestätigungsseite. Erst der bestätigte Formularversand verbraucht die Einladung. Der zufällige OAuth-Zustand ist an denselben Browser gebunden. Auch bei aktivem Vorschauzugang sind nur diese beiden Instagram-Routen für die Autorisierung freigegeben.

Nach Rückkehr auf die Website **Verbindung prüfen**. Benutzername und Konto-ID abgleichen. Beim ersten Verbinden speichert die Website die Konto-ID und die Aktivierungszeit. Abweichende Konten werden gesperrt. Bei einer Umbenennung zuerst die Konfiguration des Benutzernamens berichtigen. Ein Kontowechsel erfordert eine geplante Umstellung der Zuordnung. „Verbindung trennen“ entfernt lokal Token und offene Links. Bei Bedarf zusätzlich in Instagram die App-Berechtigung widerrufen. Importhistorie und Erstaktivierung bleiben erhalten.

## 5. Regelbetrieb

Der im Dienst laufende Hintergrundprozess prüft etwa jede Minute die Fälligkeit. Automatik, Intervall (Standard 120 Minuten, 15 bis 10080), Einzelbilder, Karussells, Videos, Hashtags, Quellenlink und Aufbewahrung lassen sich speichern. Die manuelle Prüfung verschiebt den automatischen Termin nicht. Nach einem Neustart wird der gespeicherte Termin weiterverwendet. Eine unterbrochene Prüfung kann noch bis zu zwölf Minuten gesperrt sein.

Die Website liest [Kontomedien](https://developers.facebook.com/documentation/instagram-platform/instagram-graph-api/reference/ig-user/media) und die Kinder von [Karussells](https://developers.facebook.com/documentation/instagram-platform/reference/instagram-media) seitenweise. Sie berücksichtigt nur Beiträge nach der Erstaktivierung. Zur Absicherung verspäteter Ergebnisse überschneiden sich erfolgreiche Prüfungen um 24 Stunden. Sehr spät verfügbare oder bei Meta nicht mehr abrufbare Beiträge können fehlen. Die Kombination aus Konto und Medien-ID verhindert erneute Entwürfe. Stories werden übersprungen. Für Videos gibt es ein Vorschaubild, soweit verfügbar, und einen Link zum Original. Die Quellenoption betrifft den zusätzlichen Textlink.

Der Server tauscht den Autorisierungscode gegen ein kurzlebiges und dann ein langlebiges Token. Er schützt es mit ASP.NET Core Data Protection. Die tatsächliche Laufzeit kommt von Meta. Bei regulär 60 Tagen plant die Anwendung die Erneuerung nach etwa 50 Tagen, frühestens nach gut 24 Stunden. Diese Wartung läuft auch bei pausiertem Import. Nach Widerruf, Ablauf oder dauerhaftem Fehler über „Verbindung erneuern“ neu anmelden.

## 6. Fehler eingrenzen

| Meldung oder Beobachtung | Vorgehen |
|---|---|
| Konfiguration ungültig | Instagram-App-ID und passendes Secret, Versionsformat, exakten HTTPS-Callback und Neustart kontrollieren. |
| Link ungültig | Neuen Link erstellen, denselben Browser verwenden, Cookies zulassen und Uhrzeit prüfen. |
| Kein Zugriff | App-Rollen, angenommenen Testzugang, Kontotyp, erwarteten Namen und Berechtigung prüfen. |
| Keine neuen Entwürfe | Erstaktivierung, Medienfilter, letzte erfolgreiche Prüfung und bereits verarbeitete IDs beachten. |
| Anfragelimit | Automatische Pause abwarten. Bei Fehlern steigt der Abstand in der Regel von 5 bis 120 Minuten. |
| Einzelner Import fehlgeschlagen | Nach Wiederverfügbarkeit „Fehlgeschlagene Importe erneut versuchen“. Automatisch erfolgen bis zu vier Versuche insgesamt pro fehlerhaftem Datensatz. |
| Bild fehlt | HTTPS, IPv4, CDN-Erreichbarkeit, Typ und Größe prüfen. Maximal 10 MiB, 32 Megapixel und 10 000 Pixel je Kante. Umleitungen werden abgelehnt. |
| Erneuerung nötig | Schlüsselring und Berechtigungen prüfen, mit demselben Konto erneut verbinden. |
| Dienst ausgefallen | Bereitschaft, freie Kapazität, Migration und Dienststatus prüfen. Keine Original-Tokens in Supportanfragen einfügen. |

Für die Abnahme nach echter Einrichtung den nächsten normalen Vereinsbeitrag abwarten. Den erstellten Entwurf prüfen, ohne ihn zu veröffentlichen. Die gesamte Redaktion ist in [Admin-Benachrichtigungen](ADMIN_BENACHRICHTIGUNGEN.md) beschrieben.
