# SaarOSS Game Capture

**Windows x64 · 1.0.0 RC1 · GPL-3.0** · [Deutsch](README.md) · [English manual](Portable/Game-Capture-EN.pdf) · [Download RC1](https://github.com/MichaelNicola68/SaarOSS-Game-Capture/releases/tag/v1.0.0-rc.1)

Record an entire game or save the last few seconds. Your MP4 files stay in the folder you choose. Trim clips in the gallery or open them in your preferred editor. SaarOSS Video Studio Pro is optional.

[![Main window with a DirectX capture profile](docs/capture-en.png)](docs/capture-en.png)

## First recording

1. Download the **Windows-x64.zip** release asset and its **.sha256** file. In PowerShell, run `Get-FileHash .\SaarOSS-Game-Capture-1.0.0-RC1-Windows-x64.zip -Algorithm SHA256`. Stop if the hash differs.
2. Keep the previous version and recordings. Close the app and extract the entire ZIP into a new folder. Run `Portable\SaarOSS-Game-Capture.exe` or install via `Setup.msi`. This prerelease is unsigned.
3. Select a trusted local folder containing matching **ffmpeg.exe** and **ffprobe.exe** binaries. [FFmpeg](https://ffmpeg.org/download.html) is required separately. In **Einrichtung**, choose English, click **Speichern** and restart the app. Some messages and the installer are in German.
4. Choose a screen, encoder and sound source. Check the recording area for notifications. Press **Ctrl + Alt + F9** to start a short recording. Press the same keys to stop. Videos and replays include a small SaarOSS credit with a configurable position.

## During a game

| Action | Default shortcut |
| --- | --- |
| Start or stop recording | Ctrl + Alt + F9 |
| Save the rolling buffer after enabling Instant Replay | Ctrl + Alt + F10 |
| Mark a highlight | Ctrl + Alt + F8 |
| Toggle performance overlay | Ctrl + Alt + F11 |
| Save a full-resolution PNG | F10, configurable |

| [Highlight options](docs/highlights-en.png) | [Overlay and watermark](docs/overlay-en.png) |
| --- | --- |
| ![Event detection and clip duration](docs/highlights-en.png) | ![Overlay settings](docs/overlay-en.png) |

Select the game manually for Replay. Experimental Battlefield 6 and Diablo IV detection uses visible HUD cues and needs DirectX with cursor capture off. Scaled or obscured cues can cause missed events. Mark important moments manually as a backup.

Hardware tests help compare the standard C# path with direct GPU capture via Rust on compatible NVIDIA systems. Results depend on game load, drivers and encoder support. Exclusive fullscreen may hide the overlay. Try borderless mode or a second display.

[Build instructions (German)](BUILD.md) · [Test report (German)](Pruefbericht.txt) · [Report a problem](https://github.com/MichaelNicola68/SaarOSS-Game-Capture/issues/new/choose)

**SaarOSS.de – Michael Nicola** · Programmed by ChatGPT (OpenAI) · [GPL-3.0](LICENSE) · [Third-party notices](Portable/Lizenzen)
