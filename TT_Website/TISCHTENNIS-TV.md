# Tischtennis TV

Unter **Admin → Einstellungen → Tischtennis TV** lassen sich ein YouTube-/Twitch-Link, eine Kamera-Adresse und die Startquelle speichern. Leere Adressen deaktivieren die jeweilige Quelle. Die bestehenden Texte und Bilder der CMS-Seite bleiben unter **Seiteninhalte** bearbeitbar. Es ist keine Datenbankmigration erforderlich.

Auf `/seite/tischtennis-tv` wechseln Zuschauer mit **YouTube / Twitch** und **Hallenkamera** zwischen den Quellen. **Player laden** stellt die Verbindung her; beim Wechsel oder Schließen wird der bisherige Player entfernt. Einstellungen gelten beim erneuten Öffnen der Seite.

## YouTube / Twitch

Unterstützt werden YouTube-Links mit konkreter Video-ID (`watch?v=…`, `youtu.be/…`, `/live/…`, `/embed/…`, `/shorts/…`) sowie Twitch-Kanallinks und Twitch-Aufzeichnungen (`/videos/…`). Für YouTube-Livestreams den Link zur konkreten Übertragung kopieren, nicht die allgemeine Kanal-Live-Seite. Die Anbieter müssen das Einbetten erlauben. Twitch erhält die aktuelle Website-Domain automatisch als `parent`.

## Kamera in der Halle

Die Kamera muss einen vom Zuschauer erreichbaren HTTPS-Stream liefern:

- **HLS:** HTTPS-Adresse der `.m3u8`-Wiedergabeliste. Safari nutzt native Wiedergabe, andere unterstützte Browser HLS.js. Wiedergabeliste und Videosegmente brauchen passende CORS-Header. Video-/Audiocodecs müssen vom Browser unterstützt werden, üblicherweise H.264/AAC.
- **Einbettbarer Player:** HTTPS-Adresse eines Web-Players, beispielsweise eines WebRTC-Players. Der Kameraserver muss das Einbetten per iframe erlauben. Ein reiner WHEP-Endpunkt ist keine Player-Seite.

Eine RTSP-Kamera oder eine nur im Hallennetz erreichbare Adresse kann ein öffentlicher Browser nicht direkt abspielen. Dafür ist ein Gateway wie MediaMTX notwendig: Kamera → RTSP → Gateway → HTTPS-HLS oder WebRTC-Player. Dieses Gateway sowie Kamera, Netzwerk und Zertifikat müssen separat eingerichtet werden; die Website übernimmt die Wiedergabe. Die Website ruft Kameraadressen nicht serverseitig ab.

Keine Gerätezugangsdaten in die Wiedergabeadresse aufnehmen. Diese Adresse wird an Zuschauer ausgeliefert; der globale Website-Login schützt keinen externen Kameraserver. Dessen Zugriffsschutz muss bei Bedarf separat eingerichtet werden.

HLS.js **1.7.3** ist lokal unter `wwwroot/lib/hls/` eingebunden (Apache-2.0, Lizenz liegt bei); der Player lädt keine Bibliothek von einem CDN nach.

Referenzen: [Twitch-Player](https://dev.twitch.tv/docs/embed/video-and-clips/), [YouTube-Player](https://developers.google.com/youtube/player_parameters), [HLS.js](https://github.com/video-dev/hls.js).
