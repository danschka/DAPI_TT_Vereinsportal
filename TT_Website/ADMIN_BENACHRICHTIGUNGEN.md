# Posteingang und News-Redaktion

## Aufgaben finden

Nach dem Admin-Login zeigt die Glocke oben rechts die Zahl der **ungelesenen offenen** Vorgänge. Bei null entfällt die Zahl, ab 100 steht dort „99+“. Im Menü stehen die sieben neuesten Einträge. Ein Klick öffnet den Antrag oder die Entwurfsvorschau und markiert diesen Vorgang für deine Kennung als gelesen. „Alle als gelesen markieren“ lässt alle Aufgaben offen.

Unter **Benachrichtigungen** (`/admin/notifications`) stehen die Anzahl offener Anträge, offener Entwürfe und ungelesener Meldungen. Nach Typ, offen, ungelesen oder erledigt filtern und die Reihenfolge wechseln. Der Server meldet Änderungen an verbundene Blazor-Sitzungen. Beim Seitenwechsel und beim erneuten Öffnen wird der Datenbankstand geladen. Nach längerem Verbindungsverlust gegebenenfalls neu anmelden.

## Gemeinsamer Zugang

Gib beim Admin-Login nur das bisherige gemeinsame Passwort ein. Alle, die sich über dieses Formular anmelden, teilen sich den Lesestand und die Zuordnung „shared“.

## Mitgliedsanträge

1. Einen Antrag über die Glocke oder „Mitgliedsanträge anzeigen“ öffnen und die Daten prüfen.
2. Die vereinsinterne Bearbeitung separat durchführen.
3. „Als erledigt markieren“ beendet die Aufgabe für alle. Dadurch wird kein Mitglied angelegt und keine Nachricht verschickt.

Vorhandene Anträge ohne Erledigungsvermerk erscheinen anfangs offen. Bitte einmal die Altbestände durchgehen. Anliegen bereits bestehender Mitglieder haben eine eigene **Versandwarteschlange** unter `/admin/requests`. Siehe [Mitgliederformular](MITGLIEDSCHAFT_FORMULAR.md).

## Instagram und Freigabe

Unter **Instagram** die Verbindung prüfen und bei Bedarf „Jetzt auf neue Beiträge prüfen“ wählen. Fehlerhafte Importe lassen sich gesondert erneut versuchen. Die Automatik prüft standardmäßig alle zwei Stunden. Die Einrichtung ist in [Instagram einrichten](INSTAGRAM_SETUP.md) beschrieben.

1. Unter **News-Entwürfe** (`/admin/drafts`) nach offen, angenommen oder abgelehnt filtern und nach Text suchen. Das Öffnen zeigt die spätere Darstellung. Quelle, Datum, Bildrechte, Einwilligungen und Namen prüfen.
2. Unter „Bearbeiten“ Titel, Datum, Text, Emojis, Quellenlink und Bilder anpassen. „Hashtags entfernen“ kürzt den Text. „Entwurf speichern und Vorschau aktualisieren“ sichert den Stand intern. Weitere Prüfungen überschreiben deine Änderungen nicht.
3. „Annehmen und veröffentlichen“ nach Prüfung bestätigen. Das veröffentlicht den zuletzt gespeicherten Stand sofort, auch wenn ein anderes Beitragsdatum eingetragen ist. Über den Link die News aufrufen. Spätere Änderungen unter **News verwalten** vornehmen. Bei einer zwischenzeitlichen Entscheidung eines anderen Admins den aktuellen Stand neu laden.
4. Zum Ablehnen optional eine interne Begründung eintragen und „Ablehnen“ bestätigen. Beide Entscheidungen erledigen die Meldung für alle. Auch nach Löschen einer veröffentlichten News verhindert die Instagram-ID einen erneuten Import.
5. Über „Abgelehnt“ lässt sich ein Entwurf ausdrücklich wiederherstellen. Dann ist er wieder offen. Bilder abgelehnter Beiträge werden standardmäßig nach 90 Tagen aus dem Entwurf entfernt. Unter Instagram sind 0 (behalten) bis 3650 Tage wählbar. Gegebenenfalls nach der Wiederherstellung Bilder ergänzen. Angenommene Entwürfe bleiben als damaliger Stand in der Historie.

## Bilder

Manuelle News und Entwürfe nutzen denselben Bildeditor. Mehrere Bilder auswählen, per Ziehen oder Pfeiltasten sortieren, aussagekräftige Alternativtexte ergänzen und bei Bedarf Bilder austauschen oder entfernen. „Als Titelbild“ setzt das Bild an Position eins. Speichern nicht vergessen.

In Übersichten zeigt das Symbol die Gesamtzahl ab zwei Bildern. Unter dem Artikeltext stehen die weiteren Bilder. Auf ein Bild tippen, dann wischen oder die Pfeile nutzen. Escape oder das Kreuz schließt die Vollbildansicht. Ein Play-Symbol öffnet den Originalbeitrag bei Instagram.
