# Technischer Umsetzungsplan

1. Bestehende Daten und Schluessel unveraendert erhalten; nur mit Kopien testen.
2. Produktionsstart: vorhandene SQLCipher-Datei verlangen, Schema pruefen, Seeds nur in Development.
3. Kontrollierte CLI fuer Integritaet, verschluesseltes Backup und Migration mit vorherigem Backup.
4. Konfigurierbare externe Uploads und persistente Data-Protection-Keys; nur Loopback-Proxy vertrauen.
5. Linux-Publish ohne Daten, Uploads und Authentifizierungs-Konfiguration.
6. Release-Verzeichnisse, eingeschraenkter systemd-Dienst, Nginx-IP-Vorschau und spaeteres TLS.
7. PowerShell fuer Publish/Staging und getrennte Erstuebertragung, ausdrueckliche Aktivierung.
8. Offline-Gesamtsicherung, systemd-Timer, getrennte Schluesselsicherung und kontrollierte Wiederherstellung.
9. Regressionstests, Linux-Publish, Skriptvalidierung und vollstaendige Betriebsanleitung.

SSH-Vorabpruefung: 116.203.86.126 erreichbar; ttadmin akzeptiert die beiden lokal vorhandenen Keys im Batchmodus nicht. Keine Serveraenderungen vorgenommen. Oeffentliche Aktivierung erfordert gesonderte ausdrueckliche Freigabe des Benutzers.
