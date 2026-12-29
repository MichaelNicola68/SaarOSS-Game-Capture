# SaarOSS Game Capture

**Windows x64 · 1.0.0 RC1 · GPL-3.0** &nbsp; | &nbsp; [English](README.en.md) · [Handbuch](Portable/Game-Capture-DE.pdf) · [SaarOSS.de](https://saaross.de/)

Nimm eine ganze Partie auf oder sichere nur die letzten Sekunden. SaarOSS Game Capture speichert deine Videos lokal als MP4. Du kannst direkt in der Galerie schneiden oder die Dateien in einem Videoeditor deiner Wahl öffnen. SaarOSS Video Studio Pro ist optional.

[**Windows-Paket und Prüfsumme**](https://github.com/MichaelNicola68/SaarOSS-Game-Capture/releases/tag/v1.0.0-rc.1) · [Videotour herunterladen · 20 Sekunden](https://github.com/MichaelNicola68/SaarOSS-Game-Capture/releases/download/v1.0.0-rc.1/SaarOSS-Game-Capture-1.0.0-RC1-Tour.mp4) · [Prüfbericht](Pruefbericht.txt)

[![Aufnahmeprofil der RC1 mit HEVC, 60 FPS und direkter GPU-Aufnahme](docs/start.png)](docs/capture-de.png)

## In drei Schritten zum ersten Clip

1. Lade bei der Vorabversion das **Windows-x64.zip** und die zugehörige **.sha256** herunter. Vergleiche den vollständigen Prüfwert mit `Get-FileHash .\SaarOSS-Game-Capture-1.0.0-RC1-Windows-x64.zip -Algorithm SHA256`. Bei Abweichung die Datei nicht starten.
2. Entpacke die ZIP vollständig in einen neuen Ordner. Schließe eine laufende ältere Version und behalte sie als Reserve. Starte `Portable\SaarOSS-Game-Capture.exe` oder installiere die App mit `Setup.msi`. Die RC1 ist eine **unsignierte Testversion**.
3. Wähle in der Einrichtung den Ordner mit **ffmpeg.exe** und **ffprobe.exe** aus einer vertrauenswürdigen [FFmpeg-Ausgabe](https://ffmpeg.org/download.html). Beide Programme sind separat erforderlich. Prüfe Monitor, Ton und Speicherort. Starte eine kurze Testaufnahme mit **Strg + Alt + F9** und beende sie mit denselben Tasten.

> Aufgenommene Bereiche können Benachrichtigungen und andere Fenster enthalten. Prüfe deine Clips vor dem Teilen. In Videos und Replays bleibt der kleine Hinweis „Erstellt mit SaarOSS Game Capture“ mit saaross.de sichtbar. Die Position lässt sich anpassen.

## Wenn die beste Szene schon vorbei ist

Aktiviere **Instant Replay** vor der Runde, zum Beispiel mit 30 Sekunden Puffer. Nach einem guten Spielzug reicht **Strg + Alt + F10**. Bei einer laufenden Aufnahme kannst du stattdessen eine Marke setzen. Mit dem abgebildeten Profil exportiert die App nach der Sitzung bis zu 15 Sekunden vor und 10 Sekunden nach jeder Marke als eigenen Clip.

| Aktion | Standardtaste |
| --- | --- |
| Aufnahme starten oder beenden | Strg + Alt + F9 |
| Laufenden Replay-Puffer sichern | Strg + Alt + F10 |
| Highlight markieren | Strg + Alt + F8 |
| Leistungsanzeige ein- oder ausblenden | Strg + Alt + F11 |
| PNG-Screenshot in Originalauflösung | F10, frei belegbar |

| Highlights und Clip-Export | Overlay und Wasserzeichen |
| --- | --- |
| [![BF6-Erkennung mit 15 Sekunden Vorlauf und 10 Sekunden Nachlauf](docs/highlights-de.png)](docs/highlights-de.png) | [![Auswahl von Messwerten, Größe und Position](docs/overlay-de.png)](docs/overlay-de.png) |

Die lokale Bilderkennung für Battlefield 6 und Diablo IV ist experimentell. Sie wertet sichtbare Spieleinblendungen aus. Verwende DirectX ohne Mauszeiger und wähle für Replay das Spiel direkt aus. Verdeckte oder skalierte Symbole können fehlen. Wichtige Szenen am besten zusätzlich von Hand markieren.

## Galerie und Schnitt

Wähle Start und Ende, speichere einen eigenen MP4-Clip und behalte die komplette Aufnahme. Die Grafik unter der Zeitleiste hilft, verspätete Bilder zu finden. Das Beispiel zeigt ein künstliches Testsignal.

![Galerie mit Vorschaubildern, Schnittmarken und Bilddiagnose](docs/gallery.png)

## Welche Einstellung passt zu meinem PC?

- **Bild** · Die Hardwareprüfung erkennt Monitore, Grafikkarte und verfügbare Encoder. Ein 240-Hz-Monitor verlangt keine Aufnahme mit 240 FPS. Für das getestete System mit RTX 5070 und 5120 × 1440 war HEVC mit 60 FPS und 40 Mbit/s die Empfehlung. Teste die Leistung mit deinem Spiel.
- **Aufnahmeweg** · Vergleiche den C#-Standardweg mit dem direkten Rust-Weg für kompatible NVIDIA-Hardware. HEVC und AV1 hängen von Hardware und Treiber ab.
- **Ton** · Du kannst Systemton und Mikrofon mischen oder getrennt aufzeichnen. Viele Player spielen nur eine Tonspur gleichzeitig ab.
- **Overlay** · Bei exklusivem Vollbild kann die Anzeige verborgen bleiben. Probiere den randlosen Fenstermodus oder den zweiten Monitor.

## Mitmachen

[Selbst bauen und testen](BUILD.md) · [Bekannte Einschränkungen](RELEASE.md) · [Fehler melden](https://github.com/MichaelNicola68/SaarOSS-Game-Capture/issues/new/choose)

Bitte nenne Version, Grafikkarte, Auflösung, Aufnahmeweg und Schritte zum Nachstellen. Entferne persönliche Pfade und Spielernamen aus Anhängen.

**SaarOSS.de – Michael Nicola** · Programmiert von ChatGPT (OpenAI) · [GPL-3.0](LICENSE) · [Drittanbieter](Portable/Lizenzen)
