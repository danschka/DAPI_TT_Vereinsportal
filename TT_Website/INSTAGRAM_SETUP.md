# Instagram mit Meta Unified Login einrichten

Die Vereinswebsite übernimmt eigene Instagram-Beiträge als News-Entwürfe. Die Redaktion gibt jeden Beitrag einzeln frei. Für das Vereinskonto gibt es eine [Kurzanleitung](INSTAGRAM_ADMIN.md).

## 1. Voraussetzungen

- Für den Betrieb die Migration `20261226190613_InstagramUnifiedLogin` mit dem [bestehenden Deployment samt Sicherungen](DEPLOYMENT.md) freigeben. Sie ergänzt sechs optionale Felder in `InstagramConnections`. Frühere Anmeldedaten bleiben bis zur erfolgreichen Umstellung oder manuellen Trennung erhalten. Der Import mit einem alten Instagram-Login pausiert.
- Ein Business-Portfolio muss die Meta-App besitzen. Das professionelle Instagram-Konto (Business oder Creator) muss im ausgewählten Portfolio verfügbar sein. Die Person, die die Einladung annimmt, braucht Zugriff auf diese Ressourcen. Siehe [Meta zu den Voraussetzungen](https://developers.facebook.com/documentation/instagram-platform/instagram-api-with-unified-login/eligibility-and-troubleshooting).
- Vereinsfreigaben, Bildrechte, Datenschutz, Widerrufe und Aufbewahrung klären. Änderungen und Löschungen bei Instagram werden später nicht synchronisiert. Auch die Website und ihre Entwürfe gesondert prüfen.
- Vor der ersten Anmeldung HTTPS und ausgehende Verbindungen zu Meta und Bildservern prüfen. Bei den Pfaden `/instagram/connect` und `/instagram/callback` dürfen weder Codes noch URLs mit Parametern in Protokollen landen. Die Nginx-Vorlage im Projekt enthält dafür Ausnahmen. Die tatsächlich aktive Konfiguration separat prüfen. Auch für die serverseitige Code-Einlösung bei Meta keine HTTP-Details mitschreiben. Den Data-Protection-Schlüsselring mit den Anwendungsdaten sichern und den SQLCipher-Schlüssel separat aufbewahren.

## 2. Meta-App konfigurieren

1. Im [App-Dashboard](https://developers.facebook.com/apps/) die App des Vereins auswählen. Unter „Use cases“ den Anwendungsfall „Manage messaging & content on Instagram“ öffnen. „Customize“ und „API setup with Unified login“ auswählen.
2. Unter „Create new configuration“ die angeforderten Rechte prüfen. Für eigene Medien verwendet die Website `instagram_basic`. Meta führt für die Standardkonfiguration auch `instagram_manage_messages` als Pflichtrecht auf. Die Website liest und versendet keine Nachrichten. Entfernt optionale Rechte für Werbung, Kommentare und Veröffentlichungen, sofern möglich. Nur mit abgestimmten Rechten fortfahren.
3. Systembenutzer-Token und Ablauf prüfen. Für die automatische Erneuerung befristeter Tokens ist zusätzlich `business_management` erforderlich. Der Verein kann stattdessen vor Ablauf erneut verbinden. [Berechtigungen](https://developers.facebook.com/documentation/instagram-platform/instagram-api-with-unified-login/permissions) und [Tokenverwaltung](https://developers.facebook.com/documentation/facebook-login/facebook-login-for-business#bisu-token-api).
4. „Use this configuration“ wählen und als Redirect URL genau `https://tischtennis-bogen.de/instagram/callback` speichern. Die Adresse muss mit der Anzeige der Website übereinstimmen. Konfigurations-ID (`config_id`) sowie die **Meta App-ID und das Meta App Secret** aus den App-Einstellungen bereithalten. Alte Instagram-App-Zugangsdaten sind ungeeignet.
5. Die in Meta geforderten Rollen, App-Prüfungen und Angaben zu Datenschutz, Deautorisierung und Datenlöschung abschließen. Für einen Test mit berechtigten App-Rollen kann Standard Access genügen. Der Login-Callback ist kein Lösch-Endpunkt. [Anleitung von Meta](https://developers.facebook.com/documentation/instagram-platform/instagram-api-with-unified-login/get-started).

## 3. Im Adminbereich speichern

Öffne [Administration → Instagram](https://tischtennis-bogen.de/admin/instagram). Trage die Meta App-ID, die Konfigurations-ID, den Benutzernamen `tischtennis1883bogen` und das Meta App Secret ein. Klicke auf „Meta-Einstellungen speichern“. Das Secret wird serverseitig verschlüsselt und bleibt beim nächsten Öffnen leer. Bei unveränderter App übernimmt ein leeres Feld den bisherigen Wert. Speichern macht offene Einladungen ungültig. Bei einem Wechsel von App, Konfiguration oder Benutzername zuerst die Verbindung trennen. Die bisherige Konto-ID bleibt zum Schutz der Importhistorie gebunden.

Der Eintrag im Adminbereich genügt. Optional werden für die Ersteinrichtung die geschützten Konfigurationswerte `Instagram:AppId`, `Instagram:ConfigId`, `Instagram:AppSecret` und `Instagram:Username` unterstützt. Ohne ConfigId werden alte App-Zugangsdaten ignoriert. Für abweichende Testumgebungen sind `Instagram:RedirectUri` und `Instagram:Version` konfigurierbar. Standard ist `v27.0`. Secrets gehören weder ins Repository noch in Screenshots oder den Chat.

## 4. Verbinden und prüfen

Unter **Administration → Instagram** (`/admin/instagram`) entweder selbst „Mit Instagram verbinden“ wählen oder „Autorisierungslink erstellen“ nutzen. Den vollständigen Link einmalig vertraulich zusammen mit [dieser Kurzanleitung](INSTAGRAM_ADMIN.md) weitergeben. Der Link ist 15 Minuten ab Erstellung gültig. Ein neuer Link ersetzt den vorherigen. Das Öffnen zeigt zunächst eine Bestätigungsseite. Erst der bestätigte Formularversand verbraucht die Einladung. Der zufällige OAuth-Zustand ist an denselben Browser gebunden. Auch bei aktivem Vorschauzugang sind nur diese beiden Instagram-Routen für die Autorisierung freigegeben.

Nach Rückkehr auf die Website **Verbindung prüfen**. Benutzername und Konto-ID abgleichen. Beim ersten Verbinden speichert die Website die Konto-ID und die Aktivierungszeit. Abweichende Konten werden gesperrt. Bei einer Umbenennung zuerst die Konfiguration des Benutzernamens berichtigen. Ein Kontowechsel erfordert eine geplante Umstellung der Zuordnung. „Verbindung trennen“ entfernt lokal Token und offene Links. Bei Bedarf zusätzlich in Instagram die App-Berechtigung widerrufen. Importhistorie und Erstaktivierung bleiben erhalten.

## 5. Regelbetrieb

Der im Dienst laufende Hintergrundprozess prüft etwa jede Minute die Fälligkeit. Automatik, Intervall (Standard 120 Minuten, 15 bis 10080), Einzelbilder, Karussells, Videos, Hashtags, Quellenlink und Aufbewahrung lassen sich speichern. Die manuelle Prüfung verschiebt den automatischen Termin nicht. Nach einem Neustart wird der gespeicherte Termin weiterverwendet. Eine unterbrochene Prüfung kann noch bis zu zwölf Minuten gesperrt sein.

Die Website liest [Kontomedien](https://developers.facebook.com/documentation/instagram-platform/instagram-graph-api/reference/ig-user/media) und die Kinder von [Karussells](https://developers.facebook.com/documentation/instagram-platform/reference/instagram-media) seitenweise. Sie berücksichtigt nur Beiträge nach der Erstaktivierung. Zur Absicherung verspäteter Ergebnisse überschneiden sich erfolgreiche Prüfungen um 24 Stunden. Sehr spät verfügbare oder bei Meta nicht mehr abrufbare Beiträge können fehlen. Die Kombination aus Konto und Medien-ID verhindert erneute Entwürfe. Stories werden übersprungen. Für Videos gibt es ein Vorschaubild, soweit verfügbar, und einen Link zum Original. Die Quellenoption betrifft den zusätzlichen Textlink.

Meta liefert ein Systembenutzer-Token. Die Website ermittelt die Business-ID und die zugewiesenen Konten, prüft den Vereinsnamen und speichert das Token verschlüsselt. Meldet Meta eine Laufzeit, erfolgt vor Ablauf ein Erneuerungsversuch, auch bei pausiertem Import. Fehlt die Berechtigung, warnt die Website und nutzt den gültigen Zugang bis zum Ablauf weiter. Ohne gemeldetes Ablaufdatum gibt es keinen festen Erneuerungstermin. Nach Widerruf oder Ablauf über „Verbindung erneuern“ neu anmelden.

## 6. Fehler eingrenzen

| Meldung oder Beobachtung | Vorgehen |
|---|---|
| Konfiguration ungültig | Meta-App-ID, Konfigurations-ID, Secret und die exakte HTTPS-Weiterleitung kontrollieren. |
| Link ungültig | Neuen Link erstellen, denselben Browser verwenden, Cookies zulassen und Uhrzeit prüfen. |
| Kein Zugriff | Portfolio, App-Rollen, Kontotyp, erwarteten Namen und Berechtigung prüfen. |
| Keine neuen Entwürfe | Erstaktivierung, Medienfilter, letzte erfolgreiche Prüfung und bereits verarbeitete IDs beachten. |
| Anfragelimit | Automatische Pause abwarten. Bei Fehlern steigt der Abstand in der Regel von 5 bis 120 Minuten. |
| Einzelner Import fehlgeschlagen | Nach Wiederverfügbarkeit „Fehlgeschlagene Importe erneut versuchen“. Automatisch erfolgen bis zu vier Versuche insgesamt pro fehlerhaftem Datensatz. |
| Bild fehlt | HTTPS, IPv4, CDN-Erreichbarkeit, Typ und Größe prüfen. Maximal 10 MiB, 32 Megapixel und 10 000 Pixel je Kante. Umleitungen werden abgelehnt. |
| Erneuerung nötig | Schlüsselring und Berechtigungen prüfen, mit demselben Konto erneut verbinden. |
| Dienst ausgefallen | Bereitschaft, freie Kapazität, Migration und Dienststatus prüfen. Keine Original-Tokens in Supportanfragen einfügen. |

Für die Abnahme nach echter Einrichtung den nächsten normalen Vereinsbeitrag abwarten. Den erstellten Entwurf prüfen, ohne ihn zu veröffentlichen. Die gesamte Redaktion ist in [Admin-Benachrichtigungen](ADMIN_BENACHRICHTIGUNGEN.md) beschrieben.
