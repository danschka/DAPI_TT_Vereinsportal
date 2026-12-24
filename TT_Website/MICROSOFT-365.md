# Microsoft 365 für den E-Mail-Versand des TT Vereinsportals einrichten

Die Website sendet Mitgliedsanträge, Stammdatenänderungen und Test-E-Mails über Microsoft Graph. Dafür nutzt sie eine eigene App mit OAuth 2.0 und einem Client-Secret. Die Microsoft-365-Sicherheitsstandards bleiben aktiv. SMTP AUTH, Postfachpasswort, interaktive Benutzeranmeldung und Umleitungs-URI sind für diesen Weg entbehrlich.

## Was wird wo eingetragen?

| Angabe | Woher kommt sie? | Wo wird sie benötigt? |
| --- | --- | --- |
| Verzeichnis-ID (Tenant-ID) | Microsoft Entra, Übersicht der App-Registrierung | Website |
| Anwendungs-ID (Client-ID) | Übersicht der App-Registrierung | Website und Exchange |
| Client-Secret **als Wert** | App-Registrierung, Zertifikate und Geheimnisse | Nur im geschützten Eingabefeld der Website |
| Anmeldename des Absenderpostfachs (UPN) | Microsoft 365, Benutzer bzw. Exchange Online | Website und Exchange |
| Ziel-E-Mail des Vereins | Vom Verein freigegebene Adresse für Mitgliederdaten | Website unter „Allgemein“ |
| Objekt-ID des Dienstprinzipals | Entra, Unternehmensanwendungen, Übersicht der App | Nur für die Exchange-Einrichtung |
| Ablaufdatum des Secrets | App-Registrierung, Zertifikate und Geheimnisse | Erinnerung zur rechtzeitigen Erneuerung |

## 1. App im Vereinsmandanten registrieren

1. Im [Microsoft Entra Admin Center](https://entra.microsoft.com/) unter **App-Registrierungen → Neue Registrierung** eine eigene App anlegen, etwa „TT Bogen Vereinsportal“. Nur Konten im eigenen Mandanten auswählen. Das Feld für die Umleitungs-URI bleibt leer.
2. Tenant-ID und Client-ID aus der Übersicht kopieren. Für die Exchange-Einrichtung unter **Unternehmensanwendungen** dieselbe Anwendung über die Client-ID suchen und dort die **Objekt-ID** des Dienstprinzipals kopieren. Die Objekt-ID der App-Registrierung ist eine andere.
3. Das Absenderpostfach muss in Exchange Online vorhanden sein. Den Benutzerprinzipalnamen (UPN) prüfen, da er von der angezeigten E-Mail-Adresse abweichen kann.

[Microsoft-Anleitung zur App-Registrierung](https://learn.microsoft.com/en-us/entra/identity-platform/quickstart-register-app)

## 2. Senderecht auf das Vereinspostfach begrenzen

Der Exchange-Administrator weist der Anwendung die Rolle **Application Mail.Send** mit einem auf genau das Absenderpostfach beschränkten Bereich zu. Hierzu dient [Exchange Online Application RBAC](https://learn.microsoft.com/en-us/exchange/permissions-exo/application-rbac). Die Website braucht keine Leserechte.

**Wichtig** – Bei diesem Verfahren keine zusätzliche mandantenweite Graph-Anwendungsberechtigung Mail.Send in Entra erteilen. Beide Berechtigungen würden sich addieren. Vorhandene Berechtigungen einer bereits verwendeten App prüfen. Im Zweifel eine eigene App für das Portal anlegen.

Beispiel für eine neue App mit installiertem ExchangeOnlineManagement-Modul und passenden Administratorrechten. Die drei Platzhalter ersetzen. Die Befehle zum Anlegen nur einmal ausführen. Für eine bereits eingerichtete App zuerst die vorhandenen Zuweisungen prüfen.

```powershell
$ErrorActionPreference = 'Stop'
Connect-ExchangeOnline
$appId = [guid]'<Client-ID>'
$principalId = [guid]'<Objekt-ID der Unternehmensanwendung>'
$sender = '<UPN des Vereinspostfachs>'
$scope = 'TT-Bogen-Versandpostfach'

$mailbox = Get-Mailbox -Identity $sender
if ($mailbox.UserPrincipalName -ne $sender) { throw 'Bitte den UPN des Postfachs verwenden.' }
$filter = "UserPrincipalName -eq '$($sender.Replace("'","''"))'"
$matchesForScope = @(Get-Recipient -Filter $filter -ResultSize Unlimited)
if ($matchesForScope.Count -ne 1 -or $matchesForScope[0].Guid -ne $mailbox.Guid) {
    throw 'Der Bereich muss genau das vorgesehene Postfach enthalten.'
}

New-ServicePrincipal -AppId $appId -ObjectId $principalId -DisplayName 'TT Bogen Vereinsportal'
New-ManagementScope -Name $scope -RecipientRestrictionFilter $filter
New-ManagementRoleAssignment -Name 'TT-Bogen-Mailversand' -Role 'Application Mail.Send' -App $principalId -CustomResourceScope $scope
Test-ServicePrincipalAuthorization -Identity $principalId -Resource $sender
```

Für das Vereinspostfach muss die Rolle „Application Mail.Send“ im Bereich liegen (InScope = True). Die Prüfung zusätzlich mit einem anderen vorhandenen Postfach ausführen. Dieses darf für die Rolle nicht im Bereich liegen. Der Test bewertet nur Exchange-Rollen. Die Entra-Berechtigungen separat kontrollieren. Laut Microsoft können Änderungen wegen Zwischenspeicherung 30 Minuten bis zwei Stunden benötigen.

## 3. Client-Secret erzeugen

Unter **App-Registrierungen → eigene App → Zertifikate und Geheimnisse → Neuer geheimer Clientschlüssel** einen Schlüssel mit passender Laufzeit erstellen. Den **Wert** sofort sicher übernehmen. Die Geheimnis-ID funktioniert im Portal nicht. Microsoft zeigt den Wert nur beim Anlegen an. Das Ablaufdatum im Teamkalender vormerken.

Den Wert direkt über HTTPS im Adminbereich eintragen. Keine Zugangsdaten per Chat oder E-Mail weitergeben, in Screenshots zeigen oder in Git ablegen. Die aktuelle Integration verwendet ein Client-Secret. Falls der Mandant ausschließlich Zertifikate zulässt, muss die Anwendung dafür erweitert werden.

[Microsoft-Anleitung zu Anmeldeinformationen](https://learn.microsoft.com/en-us/entra/identity-platform/how-to-add-credentials)

## 4. Im Portal eintragen und testen

1. Nach dem Deployment als Website-Admin **Einstellungen** öffnen. Unter **Allgemein** die freigegebene Ziel-E-Mail kontrollieren und speichern.
2. Unter **E-Mail-Versand** die Versandart **Microsoft 365 · Microsoft Graph (OAuth 2.0)** auswählen.
3. Tenant-ID, Client-ID, Absenderpostfach (UPN) und Client-Secret eingeben. **Versandart und Einstellungen speichern** anklicken. Die Änderung gilt sofort für alle drei Mailtypen. Die Website schützt die Zugangsdaten mit ASP.NET Core Data Protection. Ein Serverneustart ist dafür nicht nötig.
4. **Test-E-Mail senden** anklicken. Danach Eingang und Spamordner der Zieladresse sowie „Gesendete Elemente“ des Absenders prüfen. Der Konfigurationsstatus prüft die Eingaben lokal. Erst der Test kontaktiert Microsoft. Eine [Annahme mit HTTP 202](https://learn.microsoft.com/en-us/graph/api/user-sendmail?view=graph-rest-1.0) bestätigt noch keine Zustellung.
5. Bei einer Erneuerung den neuen Secret-Wert speichern, eine Testmail prüfen und erst danach den alten Schlüssel entfernen. Bei unveränderter App behält ein leeres Eingabefeld den bisherigen Wert. Ein Wechsel der Tenant-ID oder Client-ID erfordert den passenden Secret-Wert.

## Falls der Versand scheitert

- **Anmeldung fehlgeschlagen** – Tenant-ID, Client-ID, Secret-Wert und Ablaufdatum kontrollieren.
- **403** – Exchange-Zuweisung und Geltungsbereich für den Absender prüfen. Bei einer neuen Zuweisung die Aktualisierung abwarten.
- **Postfach nicht gefunden** – UPN und vorhandenes Exchange-Online-Postfach prüfen.
- **Zeitüberschreitung** – Ausgehendes HTTPS zu login.microsoftonline.com und graph.microsoft.com prüfen. Vor einem erneuten Versuch in „Gesendete Elemente“ nachsehen.
- **Zurück zu SMTP** – Versandart SMTP auswählen, die bisherigen Einstellungen überprüfen und speichern. Der Wechsel erfolgt nur manuell.
