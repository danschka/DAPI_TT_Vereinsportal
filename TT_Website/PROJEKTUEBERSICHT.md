# Orientierung im Vereinsportal

Stand: 09.10.2026 – erste Präsentation und Diskussion zur Online-Schaltung.

## Wo finde ich was?

| Bereich | Dateien / Ordner | Aufgabe |
| --- | --- | --- |
| Start und Anmeldung | `Program.cs` | Dienste, SQLite, Migrationen, Login, Zugriffsschutz und Routen |
| Startseite | `Components/Pages/Home.razor` | News-Bühne, Vorschauen, Training, Kalender, Galerie und Sponsoren |
| Navigation und Rahmen | `Components/Layout/` | Menü und gemeinsames Seitenlayout |
| Gestaltung | `wwwroot/` | CSS, JavaScript, Logos und statische Dateien |
| Öffentliche Seiten | `Components/Pages/Public/` | News, Mannschaften, Training, Galerie, Formulare, Impressum und Datenschutz |
| Verwaltung | `Components/Pages/Admin/` | Inhalte bearbeiten; Einstieg über `/admin` |
| CMS und Bildzuweisung | `AdminPages.razor`, `Services/ContentPageService.cs` | Seiteninhalte, Navigation und Bildgruppen pro Seite |
| News bearbeiten | `Components/Pages/Admin/EditNews.razor` | Titel, Abschnitte und Beitragsbild |
| News anzeigen | `Components/Pages/Public/News.razor`, `NewsDetails.razor` | Übersicht und vollständiger Beitrag |
| News-Vorschau | `Services/NewsTeaser.cs` | Entfernt Überschriftenmarker und kürzt Vorschautext |
| Abschnitt-Editor | `Components/Shared/StructuredContentEditor.razor`, `Models/CmsContentParser.cs` | Speichert und liest Überschriften und Textabschnitte |
| Galerie | `Components/Pages/Admin/AdminGallery.razor`, `Services/GalleryService.cs` | Upload, Bildgruppen und öffentliche/interne Sichtbarkeit |
| Galerie-Widget | `Components/Shared/GalleryGroupWidget.razor`, `Models/GalleryWidgetGroup.cs` | Gemeinsame Darstellung und Daten ohne Referenzzyklen |
| Upload-Prüfung | `Services/FileUploadService.cs`, `WebFilePathValidator.cs` | Dateiprüfung, Speicherung und vorhandene Dateien |
| Termine | `Components/Pages/Admin/AdminCalendar.razor`, `Services/CalendarEventService.cs` | Veranstaltungskalender |
| Vereinsdaten | `Components/Pages/Admin/AdminSettings.razor`, `Services/SiteSettingsService.cs` | Einstellungen, Rangliste und Mitgliederentwicklung |
| E-Mail und Anträge | `Services/EmailService.cs`, `MemberApplicationService.cs` | Benachrichtigungen und Mitgliedsanträge |
| Datenstruktur | `Models/`, `Data/AppDbContext.cs` | Datenmodelle und Datenbankbeziehungen |
| Schemaänderungen | `Migrations/` | Versionierte Änderungen der Datenbank |
| Anfangsinhalte | `Services/SiteSeedService.cs` | Ergänzt Ausgangsdaten beim Start |
| Konfiguration | `appsettings.json`, `appsettings.Development.example.json` | Grundeinstellungen und Vorlage; lokale Zugangsdaten gehören nicht ins Repository |
| Tests | `Tests/TT_Website.Tests/` | Automatisierte Prüfungen |
| Lokales Vorführpaket | `Mitarbeiter-Release-erstellen.bat`, `MITARBEITER_RELEASE.md`, `ReleaseTemplates/` | Windows-Paket für die lokale Vorführung |

Dateinamen ohne vollständigen Pfad in einer Zeile liegen im dort genannten Ordner.

## Häufige Änderungen

- **Bildgruppe auf der Startseite:** Unter `/admin/pages` die Startseite und eine Bildgruppe zuweisen. Die Gruppe muss öffentlich sein und vorhandene Bilder enthalten. Ohne Zuweisung zeigt die Startseite bis zu acht aktuelle öffentliche Gruppen.
- **News:** Unter `/admin/news` pflegen. Der Editor speichert Zwischenüberschriften mit `###`; die Vorschau entfernt diese Zeichen, die Detailseite zeigt Überschriften formatiert.
- **Aussehen:** Seitenaufbau in den Razor-Dateien, gemeinsame Darstellung in `Components/Layout/` und CSS in `wwwroot/`.
- **Daten sichern:** SQLite-Datenbank und `wwwroot/uploads/` gehören zusammen. Für eine Dateikopie die Anwendung vorher beenden; laufende SQLite-Datenbanken können zusätzliche WAL-Dateien verwenden.

## Prüfung für die Präsentation

Ergebnis am 09.10.2026 nach dem Aufräumen: **30 Tests bestanden, 0 fehlgeschlagen, 0 übersprungen**. Release-Build erfolgreich; `git diff --check` ohne Fehler. Der lokale Testbericht liegt unter `Tests/TT_Website.Tests/TestResults/presentation-tests.trx` und wird nicht versioniert.

Alle Tests ausführen:

```powershell
dotnet test Tests/TT_Website.Tests/TT_Website.Tests.csproj --no-restore -c Release
```

Release wird verwendet, damit die laufende Debug-Vorführung ihre Programmdateien behalten kann. Nach Codeänderungen die Vorführung neu starten bzw. das lokale Paket neu erstellen.

Die Tests prüfen Migrationen, CMS-Parser und Seitendienst, Kalender, Uploads, Galerie-Sichtbarkeit, Widget-Daten, Mitglieder-Login-Komponente und News-Vorschautext. Sie ersetzen keinen vollständigen Browser-Test und keine Prüfung eines öffentlich erreichbaren Servers.

Kurzer manueller Durchgang für die Vorführung: Startseite öffnen, News anlegen und Detailseite ansehen, öffentliche Bildgruppe zuweisen, Mitglieder-Login ausprobieren und Kalender prüfen. E-Mail-Versand nur mit einem dafür vorgesehenen Testempfänger prüfen.

## Punkte für die Diskussion zur Online-Schaltung

**Im aktuellen Code konkret offen:**

- Mitglieder- und Adminzugang verwenden jetzt konfigurierte Passwort-Hashes. Die Datenbank ist mit SQLCipher verschlüsselt; für den Server den separaten Schlüssel gemäß `SERVERBEREITSTELLUNG.md` konfigurieren.
- Galerie-Dateien werden vor der statischen Auslieferung auf ihre Gruppenfreigabe geprüft. Interne und nicht zugeordnete Galeriebilder benötigen eine Mitglieder- oder Adminanmeldung. Der Webserver darf diese Dateien nicht unter Umgehung der ASP.NET-Anwendung direkt ausliefern.

**Für den Betrieb noch festlegen und prüfen:**

- Hosting, Domain, HTTPS und Verantwortliche für Updates.
- Admin-Zugang und SMTP-Konfiguration auf dem Zielserver; tatsächlichen E-Mail-Versand prüfen.
- Sicherung und Wiederherstellung von Datenbank und Uploads.
- Impressum, Datenschutztext und Freigaben für Bilder und Inhalte mit den Verantwortlichen abstimmen.
- Browserprüfung auf Desktop und Mobilgerät sowie Login und Upload auf dem Zielserver.

Es wurde keine Online-Veröffentlichung durchgeführt. Bestandene Tests sind keine Freigabe für den öffentlichen Betrieb.
