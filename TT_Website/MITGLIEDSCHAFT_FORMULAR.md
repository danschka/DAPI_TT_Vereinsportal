# Anliegen bestehender Mitglieder

## Zugang und Ablauf

„Stammdatenänderung | Kündigung“ führt von der Mitgliedschaft und vom Mitgliedsantrag zu `/stammdatenaenderung`. Im Footer öffnet „Verträge hier kündigen“ dieselbe Seite mit vorausgewählter Kündigung. Die Seite und ihre übergeordnete Seite müssen aktiv sein. Die allgemeine Vorschau-Sperre bleibt wirksam. Im öffentlichen Betrieb ist kein Mitgliederkonto erforderlich. Bereits gespeicherte CMS-Hinweise zum alten Formular vor Veröffentlichung durchsehen und Aufforderungen zur Eingabe von Bankdaten entfernen.

Pflichtangaben sind bisheriger Vor- und Nachname, Straße, Hausnummer, PLZ, Ort und E-Mail. Anrede und Telefon sind optional. Mindestens ein Anliegen wählen.

| Anliegen | Ergänzende Angaben |
|---|---|
| Stammdatenänderung | Mindestens ein tatsächlich geändertes Namens-, Adress-, E-Mail- oder Telefonfeld. Unveränderte Felder leer lassen. |
| Kündigung | Nächstmöglicher Zeitpunkt oder gewünschtes Kündigungsdatum |
| Wechsel zur Fördermitgliedschaft | Optional ein gewünschtes Änderungsdatum |

Eine Stammdatenänderung darf mit einem der anderen Anliegen kombiniert werden. Kündigung und Fördermitgliedschaft schließen sich aus. Das Freitextfeld ist auf 2000 Zeichen begrenzt. Keine Kontodaten oder Passwörter eintragen.

„Angaben überprüfen“ zeigt die vollständige Erklärung. „Zurück und bearbeiten“ ermöglicht Korrekturen. Der abschließende Button heißt je nach Inhalt „Jetzt kündigen“, „Fördermitgliedschaft beantragen“ oder „Änderung absenden“. Erst die Bestätigung mit Vorgangsnummer und Eingangszeit bedeutet, dass die Website den Eingang gespeichert hat. Die Erklärung kann gedruckt oder als PDF gespeichert werden. Es werden weder Mitgliederdaten geändert noch Vertragsenden automatisch festgelegt.

## Texte und E-Mail

Die Standardtexte stehen in `MemberDeclarations` in `Services/MemberRequests.cs`. Unter `Membership:Declarations` lassen sich die sechs Werte über die vorhandene Konfiguration einzeln überschreiben. `CancelTitle` und `Cancel` betreffen die Kündigung, `ChangeTitle` und `Change` die Datenänderung, `SupportTitle` und `Support` den Wechsel. Nach einer Änderung neu starten. Zusammenfassung und beide E-Mails nutzen dieselben geprüften Angaben einschließlich eines abweichenden Wunschtermins.

1. Unter **Administration → Einstellungen** die „Ziel-E-Mail für Mitgliedsanträge und Mitgliederanliegen“ setzen und speichern. Der bisherige Ersatzwert ist `EmailSettings:ToEmail`. Das Postfach muss für beide Arten von Anfragen geeignet sein. Bei einer Änderung gehen noch ausstehende Vereinsnachrichten an das neu konfigurierte Ziel.
2. Bestehende Versandart prüfen. Für **SMTP** die vom Anbieter vorgegebenen Werte für Server, Port, Verschlüsselung (zum Beispiel STARTTLS auf 587 oder direktes TLS auf 465), Benutzername, Passwort bzw. erlaubtes App-Passwort, Absendername und berechtigte Vereinsadresse verwenden. Keine Zugangsdaten in Git speichern.
3. Bei bereits eingerichtetem **Microsoft 365 über Microsoft Graph** verwendet derselbe E-Mail-Dienst die bestehende Konfiguration aus Tenant-ID, Client-ID, Secret-Wert, berechtigtem Absenderpostfach und Freigabe zum Versand. Details in [Microsoft 365](MICROSOFT-365.md). Keine Sicherheitsstandards abschalten. Der aktive Anbieter gilt auch für die bestehenden Anträge.
4. Erst nach Freigabe mit einem vereinseigenen Testpostfach die Zustellung beider Nachrichten überprüfen. Nach einem Anbieterwechsel ausstehende Vorgänge beachten.

`MemberRequest.Compose` und `RequestLetter.Body` erzeugen Klartext. Der Betreff für den Verein enthält „TSV 1883 Bogen – Anliegen – Vorname Nachname“. Die separate Eingangsbestätigung geht an die angegebene **bisherige** E-Mail-Adresse. Sie enthält Vorgangsnummer, Zeit in Europe/Berlin, alle Erklärungen und Angaben sowie den Hinweis auf die ausstehende Prüfung. Die Absenderadresse kommt aus der Vereinskonfiguration. Es gibt keine automatische Bestätigung eines Beendigungsdatums.

## Zuverlässigkeit und Bearbeitung

Die Anwendung validiert serverseitig, prüft ein verstecktes Spamfeld und einen Formularschutz, begrenzt Eingänge pro IP auf fünf Versuche in zehn Minuten und signiert sowie verschlüsselt die Vorschau für 30 Minuten. Identische Eingänge innerhalb von zehn Minuten und Wiederholungen derselben Vorgangsnummer werden zusammengeführt. Bei abgelaufener Vorschau die Angaben erneut prüfen.

Unter **Versandwarteschlange** (`/admin/requests`) regelmäßig beide Versandstände prüfen. Offene Eingänge lassen sich mit „Eingang prüfen“ einsehen. Die geschützte Warteschlange bleibt über Neustarts erhalten. Der Dienst prüft etwa alle 15 Sekunden auf Arbeit. Bei Ausfall steigt die Wartezeit von zwei Minuten bis zwölf Stunden. Nach Behebung kann „Erneut vormerken“ den nächsten Versuch vorziehen. Bereits erfolgreich vermerkte Teilsendungen werden übersprungen. Ein Absturz zwischen Annahme durch den Anbieter und Speicherung kann eine doppelte Mail verursachen. Deshalb die Vorgangsnummer abgleichen.

„Versendet“ bedeutet, dass der Anbieter die Nachricht angenommen hat. Rückläufer und tatsächliche Bearbeitung im Verein separat überwachen. Nach erfolgreicher Übergabe beider Nachrichten wird der Inhalt aus der Warteschlange entfernt. Technische Versanddaten werden nach 30 Tagen bereinigt. Fehlgeschlagene Eingänge bleiben bis zur Klärung geschützt gespeichert. Bei dauerhaften Fehlern, etwa einer ungültigen Adresse, den Vorgang manuell aufnehmen und die weitere Behandlung mit dem Betreiber klären. Der alte Inhalt bleibt gegebenenfalls in Backups und Postfächern erhalten.

## Vor dem Onlinegang klären

- Zuständiges Postfach, Stellvertretung, Identitätsprüfung bei sensiblen Änderungen, Umgang mit Minderjährigen, Fristen, tatsächliche Kündigungsbestätigung, Beitrag und Wirksamkeit des Wechsels festlegen. Das Formular prüft keine Inhaberschaft der eingegebenen Adresse.
- Satzung und Anwendbarkeit von [§ 312k BGB](https://www.gesetze-im-internet.de/bgb/__312k.html) fachlich prüfen lassen. Dabei dauerhafte Erreichbarkeit ohne Vorschaupasswort, zumutbare Pflichtfelder, außerordentliche Kündigung mit Grund, Wortlaut, Nachweis und unverzügliche Bestätigung einschließlich Beendigungszeitpunkt abgleichen. Es gibt derzeit ein Freitextfeld und keinen gesonderten Schalter für eine außerordentliche Kündigung.
- Datenschutzerklärung, zulässigen Inhalt der Bestätigungs-E-Mail, Zugriff auf Postfächer und Sicherungen, Aufbewahrung, Löschung sowie Ausweichkontakt bei Ausfall verbindlich festlegen.
