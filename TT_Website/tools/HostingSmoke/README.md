# Lokale Gesamtprüfung

Im Website-Verzeichnis ausführen:

```powershell
dotnet test Tests/TT_Website.Tests/TT_Website.Tests.csproj --no-restore -p:OutputPath=bin/FullVerification/
dotnet publish TT_Website.csproj --no-restore -c Release -o artifacts/security-publish
dotnet build tools/HostingSmoke/HostingSmoke.csproj --no-restore -p:OutputPath=bin/FullVerification/
dotnet tools/HostingSmoke/bin/FullVerification/HostingSmoke.dll --browser
```

Die HTTP-Prüfung startet den veröffentlichten Produktionsbuild mit einer eigens erzeugten, verschlüsselten Datenbank, zufälligen Testpasswörtern und einem temporären HTTPS-Zertifikat. Bestehende Vereinsdaten und Zugangsdaten werden nicht verwendet. Die Datenbank bleibt während der Testvorbereitung geöffnet, damit die SQLCipher-Schlüsselableitung nicht für jeden einzelnen Seed-Schritt wiederholt werden muss.

`--browser` ergänzt Prüfungen in einem unsichtbaren Chrome- oder Edge-Browser bei 360, 390, 768 und 1440 Pixeln. Geprüft werden Graph-Infotexte, Menü, Mannschaftstabellen, Newsbegrenzung, Suche und Nachladen beim Scrollen. Der Browser nutzt ein eigenes temporäres Profil. Zertifikatsprüfungen werden ausschließlich in dieser Testinstanz für das lokale Testzertifikat deaktiviert.

Ohne `--browser` laufen nur die HTTP-Prüfungen. Windows muss das Laden temporärer HTTPS-Zertifikate und das Starten der Testprozesse erlauben. Der Testlauf beendet seine Prozesse und entfernt sein temporäres Verzeichnis anschließend.

Echte SMTP-Zustellung wird damit nicht geprüft. Diese lässt sich nach Eingabe der Zugangsdaten über „Test-E-Mail senden“ im Adminbereich prüfen.
