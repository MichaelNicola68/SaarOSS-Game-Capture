## SaarOSS Game Capture 1.0.0 RC1 für Windows x64

Diese Vorabversion ist für Praxistests gedacht. Wer eine Szene verpasst hat, kann mit aktivem Instant Replay die letzten Sekunden sichern. Während einer Aufnahme markiert **Strg + Alt + F8** ein Highlight. Die Galerie exportiert die Szene als eigene MP4.

### Download und Start

1. Lade **SaarOSS-Game-Capture-1.0.0-RC1-Windows-x64.zip** herunter. Die automatisch erzeugten Quellcodearchive enthalten keine fertige App.
2. Prüfe den SHA-256-Wert, entpacke die ZIP vollständig und behalte die vorige Version als Reserve.
3. Starte die EXE im Ordner **Portable** oder verwende **Setup.msi**. Beide sind unsigniert. FFmpeg und FFprobe werden separat benötigt.

**SHA-256 der Windows-ZIP**

`32c081559efac9f704ca078e4191ff5214aa70cce5c86cf0503461f2ebae3d98`

### Das steckt in der RC1

- Einrichtung auf Deutsch und Englisch, lokale Werkzeugauswahl und zwei PDF-Handbücher
- Hardwareprüfung, Spielprofile, DirectX und optionaler Rust-Aufnahmeweg für NVIDIA NVENC
- Instant Replay, Screenshots, getrennte Tonspuren und zuschneidbare Clips
- Experimentelle lokale Szenenerkennung für Battlefield 6 und Diablo IV
- Kurze Videotour mit vier Ansichten und Tastenkürzeln

### Was noch offen ist

Die Registrierung globaler Tasten konnte in einer Teilprüfung wegen Windows-Fehler 5 nicht geprüft werden. Exklusives Vollbild kann das Overlay verdecken. Eine vollständige Installation mit Reparatur, Upgrade und Deinstallation sowie der Online-Updatekatalog stehen im Praxistest noch aus. Bitte teste zuerst eine kurze Aufnahme mit Ton.

**English** · This unsigned Windows x64 prerelease includes the installer, portable app and source code. Verify the Windows ZIP hash above before extracting. FFmpeg and FFprobe are required separately. Select English in **Einrichtung**, save and restart. See the English PDF for details. HUD detection is experimental. Please check hotkeys and audio before recording a full match.

[SaarOSS.de](https://saaross.de/) · Michael Nicola · Programmiert von ChatGPT (OpenAI) · GPL-3.0
