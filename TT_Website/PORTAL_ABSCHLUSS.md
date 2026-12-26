# Vereinsportal · Stand 24. Dezember 2026

**Lokal implementiert und geprüft** auf `feature/seiten-kalender-vorschau`. Der laufende Server, die produktive Datenbank, Nginx, DNS und Firewall blieben unverändert. Kein Upload, kein Push, keine Verbindung eines echten Instagram-Kontos und keine echten E-Mails.

## Ergebnis

| Bereich | Bedienung und Verhalten |
|---|---|
| Instagram | Unter `/admin/instagram` das Konto direkt oder über einen 15 Minuten gültigen Einmallink verbinden. Automatische Prüfung alle 120 Minuten, manuelle Prüfung, Status, Wiederholung, Token-Erneuerung und Importfilter. Nur neue Beiträge nach der ersten Verbindung. |
| Redaktion | Unter `/admin/drafts` Entwürfe mit Vorschau durchsuchen, bearbeiten, ablehnen, wiederherstellen oder ausdrücklich veröffentlichen. Keine automatische Veröffentlichung. Die Datenbank verhindert doppelte Übernahmen. |
| Bilder | Gemeinsamer Editor für manuelle News und Importe. Mehrfachupload, Sortierung, Bildwechsel, Alternativtexte, Titelbild, Anzahl, Lightbox mit Tastatur und Wischen. Videos verweisen auf Instagram. |
| Benachrichtigungen | Glocke und `/admin/notifications` zeigen Anträge und Entwürfe. Der Lesestand gehört zur Kennung. Der Erledigt-Status gilt für alle. |
| Mitgliedschaft | Die bisherige Route `/stammdatenaenderung` verarbeitet Änderungen, Kündigungen und Fördermitgliedschaft. Prüfansicht, druckbarer Beleg, separate Eingangsbestätigung, geschützte Warteschlange und Wiederholungen. Die Mitgliederverwaltung entscheidet weiterhin selbst. |
| Datenschutz und Footer | Nur notwendige Funktionen vorausgewählt, optionale Medien gesperrt. Auswahl, Widerruf, Ablauf und Versionierung im Browser. „Folge uns“ mit Instagram, Regionalinfo und Bewegungslandkarte. |
| Handy und Tablet | Kürzere Navigation mit aufklappbaren Untermenüs, angepasste Suche und Glocke, lesbare Überschriften, größere Bedienelemente, optimierte Startseite, Kalender und Diagramme, kompaktere Formulare und Verwaltungskarten. Bearbeiten springt zur Eingabemaske. Lange Tabellen lassen sich innerhalb ihres Bereichs bewegen. |

## Daten und Betrieb

Die EF-Core-Migration `20261224141549_PortalWorkflows` erweitert bestehende Tabellen und legt fünf Tabellen an. Die Vorwärtsmigration löscht keine vorhandenen Datensätze.

- `NewsPosts` erhält GalleryJson, Imported, Source und VideoSource. Das erste Galeriebild ist das Titelbild. Alte Einzelbilder nutzen weiterhin ImagePath.
- `MemberApplications` erhält CompletedAt und CompletedBy. Alte Anträge erscheinen zunächst offen.
- `InstagramConnections` hält Verbindung, geschütztes Token, Erstaktivierung, Einstellungen und Prüfstatus. `InstagramImports` enthält den privaten Entwurf, Entscheidungen und die eindeutige Kombination aus Konto und Medien-ID. Bei Löschung einer veröffentlichten News bleibt der Import erhalten.
- `NewsAssets` speichert komprimierte Bilder und Vorschauen in der bestehenden SQLCipher-Datenbank. Das vermeidet einen zweiten Backup-Pfad. Neue Medien sind über die geschützte Route nur für Admins oder bei öffentlicher Verwendung verfügbar. Identische Dateien teilen sich denselben Inhalt. Bereinigung ungenutzter Bilder nach mindestens zwei Tagen, abgelehnte Entwurfsbilder standardmäßig nach 90 Tagen.
- `NoticeReads` hält Lesestände. Der fachliche Status stammt direkt aus Antrag bzw. Entwurf. Die Aktualisierung über Blazor-Ereignisse setzt wie im aktuellen Betrieb eine einzelne App-Instanz voraus.
- `MemberMessages` enthält den verschlüsselten Eingang, Zustellstände und den nächsten Versuch. Der Inhalt wird nach Annahme beider Nachrichten durch den Anbieter entfernt. Technische Versanddaten werden nach 30 Tagen bereinigt.

Das vorhandene Backup umfasst Datenbank, Uploads, Data-Protection-Schlüsselring und geschützte Konfiguration. **Den SQLCipher-Schlüssel separat sichern.** Speicherbedarf und Dauer der Sicherung wachsen mit den Bildern. Nach einer Wiederherstellung vor Wiederaufnahme des Betriebs den Versandstand mit den Postfächern abgleichen. Bereits versandte Nachrichten könnten sonst erneut versendet werden.

## Abhängigkeiten

- Anwendung mit `SkiaSharp` und `SkiaSharp.NativeAssets.Linux.NoDependencies`, jeweils 4.159.0. Keine kostenpflichtigen UI-Komponenten oder Dienste hinzugefügt.
- Testprojekt mit explizitem `Microsoft.Extensions.Validation` 10.0.16 wegen der NuGet-Warnung zur indirekt verwendeten Version. Das aktualisiert die installierte ASP.NET-Core-Laufzeit nicht. Lokal ist 10.0.15 installiert. Auf Entwicklungsrechner und Server vor Freigabe den Patchstand prüfen und mindestens 10.0.16 oder einen neueren gewarteten 10.0-Patch einplanen. Siehe [Microsoft-Sicherheitshinweis](https://github.com/advisories/GHSA-rqwp-67g9-2w53).
- Der zusätzliche Browser-Test benötigt Python, Playwright und einen Chromium-Browser. Er ist unabhängig vom normalen .NET-Deployment.

## Prüfung und behobene Fehler

| Prüfung | Lokales Ergebnis |
|---|---|
| `dotnet build TT_Website.csproj -c Release --no-restore` | 0 Fehler und 0 Warnungen |
| `powershell.exe -NoProfile -File .\deploy.ps1 -PublishOnly` | 197 von 197 .NET-Tests bestanden, 0 übersprungen. Linux-x64-Paket erzeugt und SHA-256 sowie native Bibliotheken und Styles geprüft. |
| Neue .NET-Tests | 18 Fälle einschließlich simuliertem OAuth, Erstaktivierung, Ablauf, Erneuerung, Ratenlimit, fehlerhaften Antworten, parallelen Aktionen, abgelehnten und gelöschten News, Bildschutz, Galerien, Leseständen, Validierung und Mailausfall. |
| `Tests/Browser/portal.py` | Edge mit 320, 375, 768, 820, 1024 und 1366 Pixeln. Einwilligung, Speicherung, Widerruf, Ablauf, Versionswechsel, blockierte Inhalte, Footer und Layout. Auf schmalen Ansichten zusätzlich Navigation und Suche. |
| Weitere lokale Browserprüfungen | 34 öffentliche und administrative Routen bei sieben Breiten von 320 bis 1440 Pixeln untersucht. Stichproben mit Bildschirmaufnahmen, unter anderem Tablet quer, Admin-Login, Glocke, Seiteneditor, Diagramm, Bilderupload, Lightbox, Kündigung und Beleg. Externe Browseraufrufe blockiert. Temporäre lokale Testdaten. |
| Versionsverwaltung | `git diff --check` ohne Formatfehler. Git weist auf die Normalisierung einzelner Zeilenenden hin. |

Korrigiert wurden unter anderem der letzte Seitenwechsel bei Karussells mit leerem Paging-Feld, weitere Anfragen nach Erreichen eines API-Limits, der erneute Versand nach bereits erfolgreicher SMTP-Übergabe bei einem Verbindungsfehler beim Abmelden, abgeschnittene Überschriften, umbrechende Achsenzahlen und wiederholte identische Aufmacher bei wenigen News. Der lokale Testserver wurde beendet. Die Tests liefen in einem Desktop-Browser mit simulierten Fenstergrößen. Eine Abnahme auf physischen Geräten, insbesondere Safari auf iOS, steht aus.

## Bis zur Freigabe

1. **Daniel und Vereinsvorstand** prüfen Zugriffsrechte, Bildrechte, Einwilligungen, Medienaufbewahrung, Anträge aus dem Altbestand und die bisherigen CMS-Texte. Das Loginformular nutzt das gemeinsame Admin-Passwort und damit einen gemeinsamen Lesestand. [Admin-Anleitung](ADMIN_BENACHRICHTIGUNGEN.md)
2. **Daniel oder Meta-App-Betreiber** richtet Meta Unified Login mit Business-Portfolio, Konfigurations-ID, Konto-Rollen, ggf. App Review und HTTPS-Rückleitung nach [Instagram-Setup](INSTAGRAM_SETUP.md) ein. Die Erweiterung benötigt die Migration `20261226190613_InstagramUnifiedLogin`. Die Meta-Freigabe, Kontoberechtigung, realen CDN-Antworten und Token-Erneuerung lassen sich erst dann verifizieren.
3. **Serverbetreiber** prüft Patchstand, HTTPS, Proxy- und Fehlerprotokolle, Secret-Datei, vorhandene Schlüssel, Speicherplatz und Wiederherstellung. Ausschließlich die lokale Nginx-Vorlage wurde angepasst. Den vorhandenen Ablauf mit Backup und ausdrücklicher Migrationsfreigabe erst nach Freigabe verwenden. Bei diesem Stand ist die Migration erforderlich. Danach Dienst, Bereitschaft und Website kontrollieren. [Betriebsanleitung](DEPLOYMENT.md)
4. **Instagram-Administrator** bestätigt Kontoname und Typ, nimmt bei Bedarf die Einladung an und genehmigt die Verbindung über den vertraulichen Link. Keine Passwörter oder Codes weitergeben. Den nächsten regulären Beitrag zur Prüfung abwarten. [Kurzanleitung zum Weitergeben](INSTAGRAM_ADMIN.md)
5. **Mailverantwortliche** prüfen Vereinsziel und den vorhandenen Anbieter. Für SMTP werden Server, Port, TLS-Modus, Benutzer, Passwort und berechtigte Absenderadresse benötigt. Wenn Microsoft Graph eingerichtet ist, bleibt dieser Versandweg aktiv. Keine zweite Mailkonfiguration erforderlich. Echte Zustellung, Rückläufer und Wiederanlauf erst nach ausdrücklicher Freigabe testen. [Formular und Mailversand](MITGLIEDSCHAFT_FORMULAR.md)
6. **Datenschutz und Vereinsrecht** prüfen tatsächliche Anbieter, Speicherfristen, Empfänger, Rechtsgrundlagen, Löschprozesse, Nachweis der Einwilligung und Drittlandtransfers. Anwendbarkeit und Anforderungen an die Online-Kündigung rechtlich klären. Der Vorschauzugang schützt weiterhin auch die Mitgliederseite. [Cookie-Anleitung](COOKIE_SETUP.md) und [offene Formularfragen](MITGLIEDSCHAFT_FORMULAR.md)

## Dateiverzeichnis

Die Aufstellung bezieht sich auf diesen Auftrag. Die bereits begonnenen Microsoft-365-Arbeiten im Arbeitsverzeichnis wurden beibehalten. Die darin bereits vorhandene Datei `Components/Shared/EmailSettingsForm.razor` wurde für diesen Auftrag mitangepasst.

### Neu angelegt

- `ADMIN_BENACHRICHTIGUNGEN.md`
- `COOKIE_SETUP.md`
- `Components/Pages/Admin/DraftReview.razor`
- `Components/Pages/Admin/Drafts.razor`
- `Components/Pages/Admin/Inbox.razor`
- `Components/Pages/Admin/Instagram.razor`
- `Components/Pages/Admin/MemberOutboxPage.razor`
- `Components/Shared/CookieChoices.razor`
- `Components/Shared/GalleryLightbox.razor`
- `Components/Shared/MemberAddressFields.razor`
- `Components/Shared/NewsArticle.razor`
- `Components/Shared/NewsBadge.razor`
- `Components/Shared/NewsEditor.razor`
- `Components/Shared/NotificationBell.razor`
- `INSTAGRAM_ADMIN.md`
- `INSTAGRAM_SETUP.md`
- `MITGLIEDSCHAFT_FORMULAR.md`
- `Migrations/20261224141549_PortalWorkflows.Designer.cs`
- `Migrations/20261224141549_PortalWorkflows.cs`
- `Models/Portal.cs`
- `PORTAL_ABSCHLUSS.md`
- `Services/DraftService.cs`
- `Services/InstagramApi.cs`
- `Services/InstagramEndpoints.cs`
- `Services/InstagramSync.cs`
- `Services/MemberRequests.cs`
- `Services/NewsMedia.cs`
- `Services/Notifications.cs`
- `Tests/Browser/portal.py`
- `Tests/TT_Website.Tests/PortalComponentTests.cs`
- `Tests/TT_Website.Tests/PortalWorkflowTests.cs`
- `wwwroot/js/portal.js`
- `wwwroot/portal.css`
- `wwwroot/responsive.css`

### Geändert

- `Components/App.razor`
- `Components/Layout/MainLayout.razor`
- `Components/Layout/NavMenu.razor`
- `Components/Pages/Admin/AdminCalendar.razor`
- `Components/Pages/Admin/AdminDashboard.razor`
- `Components/Pages/Admin/AdminGallery.razor`
- `Components/Pages/Admin/AdminLogin.razor`
- `Components/Pages/Admin/AdminMemberApplications.razor`
- `Components/Pages/Admin/AdminNews.razor`
- `Components/Pages/Admin/AdminPages.razor`
- `Components/Pages/Admin/AdminSettings.razor`
- `Components/Pages/Admin/AdminSponsors.razor`
- `Components/Pages/Admin/AdminTeams.razor`
- `Components/Pages/Admin/EditNews.razor`
- `Components/Pages/Home.razor`
- `Components/Pages/Public/AllNews.razor`
- `Components/Pages/Public/CmsPage.razor`
- `Components/Pages/Public/Contact.razor`
- `Components/Pages/Public/MasterDataChange.razor`
- `Components/Pages/Public/MemberApplication.razor`
- `Components/Pages/Public/News.razor`
- `Components/Pages/Public/NewsDetails.razor`
- `Components/Pages/Public/Privacy.razor`
- `Components/Pages/Public/Teams.razor`
- `Components/Pages/Public/Teams.razor.css`
- `Components/Pages/Public/Training.razor`
- `Components/Shared/EmailSettingsForm.razor`
- `Components/Shared/GalleryGroupWidget.razor`
- `Components/Shared/InstagramLink.razor`
- `Components/Shared/MemberDevelopmentChart.razor`
- `Components/Shared/MemberDevelopmentChart.razor.css`
- `Components/Shared/TableTennisTv.razor`
- `Data/AppDbContext.cs`
- `Migrations/AppDbContextModelSnapshot.cs`
- `Models/GalleryWidgetGroup.cs`
- `Models/MembershipApplication.cs`
- `Models/NewsPost.cs`
- `Program.cs`
- `Services/EmailService.cs`
- `Services/MemberApplicationService.cs`
- `Services/NewsArchiveService.cs`
- `Services/NewsService.cs`
- `Services/PreviewAccessMiddleware.cs`
- `Services/SiteSeedService.cs`
- `TT_Website.csproj`
- `Tests/TT_Website.Tests/TT_Website.Tests.csproj`
- `Tests/TT_Website.Tests/TableTennisTvTests.cs`
- `deploy.ps1`
- `hosting/nginx/tt-bogen-https.conf`
