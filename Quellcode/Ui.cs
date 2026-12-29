using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
namespace Game;
static class Ui{
    public static bool English;
    public static string Pick(string de,string en)=>English?en:de;
    internal const string Help="SaarOSS Game Capture 1.0.0 RC1 • Windows x64\nSaarOSS.de - Michael Nicola • Developed by ChatGPT (OpenAI)\nGPL-3.0 Open Source\n\nCtrl + Alt + F8   Mark a highlight\nCtrl + Alt + F9   Start or stop recording\nCtrl + Alt + F10   Save an active replay\nCtrl + Alt + F11   Toggle status overlay\nF10   Take a PNG screenshot\n\nChoose Setup to review FFmpeg and your display. Recordings include all visible windows in the selected area. System audio can include other apps. Keep private notifications off. Use borderless mode if a game hides the overlay.\n\nHighlights can detect BF6 kills or the German Diablo IV streak display. Use Gallery & Trim to find scenes or save clips. Select Manual for the full English guide. Technical logs and some advanced messages remain in German.";
    public static string T(string s){
        if(!English||string.IsNullOrEmpty(s))return s;
        var k=s.Trim();
        if(k.Length>0&&map.TryGetValue(k,out var value))return s.Replace(k,value);
        return s.Replace("Programmiert von","Developed by").Replace("Sichern ·","Save ·").Replace("Strg","Ctrl").Replace(" Sekunden"," seconds").Replace(" ·  Mitte"," ·  Center").Replace(" ·  Links"," ·  Left").Replace(" ·  Rechts"," ·  Right");
    }
    public static void Paint(Window w){
        if(!English)return;
        w.Title=T(w.Title);
        void Walk(DependencyObject d){
            if(d is FrameworkElement e&&e.ToolTip is string tip)e.ToolTip=T(tip);
            if(d is TextBlock t){foreach(var r in t.Inlines.OfType<Run>().ToArray())if(!string.IsNullOrEmpty(r.Text)&&r.Text!=T(r.Text))r.Text=T(r.Text);return;}
            if(d is ContentControl c&&c.Content is string s)c.Content=T(s);
            if(d is ItemsControl or TextBox)return;
            foreach(var o in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().ToList())Walk(o);
        }
        Walk(w);
    }
    public static void Refresh(Main m){
        if(!English)return;
        foreach(var b in new[]{m.ArmBtn,m.RecordBtn,m.HighlightsBtn,m.HighlightBtn,m.BindButton})if(b.Content is string c)b.Content=T(c);
        foreach(var t in new[]{m.RecordHint,m.AudioInfo,m.Limiter,m.RouteHint,m.CreatorState,m.Method,m.AutoState,m.Latest,m.Plan}){
            if(t==m.Latest&&t.Text!="Noch kein Clip gespeichert")continue;
            t.Text=T(t.Text);
        }
        m.Plan.Text=m.Plan.Text.Replace("Auto bis","Auto up to").Replace("ca.","approx.").Replace("GB frei","GB free");
        m.CreatorState.Text=m.CreatorState.Text.Replace("Webcam aus","Camera off").Replace("Webcam an","Camera on").Replace("Gemeinsame Tonspur","Mixed audio").Replace("Getrennte Tonspuren","Separate tracks").Replace("Trennung bei zwei Quellen","Separate with two inputs");
        m.RecognitionLine.Text=m.RecognitionLine.Text.Replace("Erkennung","Detection").Replace("Clip-Export","Clip export").Replace("Replay-Automatik","Auto replay").Replace(" bereit"," ready").Replace(" aktiv"," active").Replace(" aus"," off").Replace(" an"," on").Replace(" davor"," before").Replace(" danach"," after").Replace("pausiert","paused").Replace("Spiel unbekannt","unknown game").Replace("ohne Mauszeiger nötig","without pointer required").Replace("Start per","Start with").Replace("Strg","Ctrl");
        m.RecognitionLine.ToolTip=m.HighlightsBtn.ToolTip=m.RecognitionLine.Text;
    }
    static readonly Dictionary<string,string> map=Strings.Split('\n',StringSplitOptions.RemoveEmptyEntries).Select(line=>line.TrimEnd('\r').Split('|',2)).ToDictionary(x=>x[0],x=>x[1]);
    const string Strings="""
Haupt|Primary
Schriftgröße|Font size
Randabstand der Anzeige|Margin
Deckkraft des Hintergrunds|Background opacity
Temperaturen|Temperatures
Aufnahmeleistung|Capture performance
Breite|Width
Deckkraft|Opacity
GPU direkt aktiv|Direct GPU active
Standard aktiv|Standard active
C# als Ersatz aktiv|C# fallback active
GDI für Mauszeiger|GDI for pointer
GDI  ·  Kompatibilitätsmodus|GDI  ·  Compatibility mode
Hohe Bildrate · Empfehlung vorab prüfen|High frame rate · Check recommendation first
Fester Ausschnitt · Bildteile können fehlen|Fixed area · Parts of the image may be cut off
Wartet auf sichtbares Spielbild (max. 45 s)|Waiting for the game (up to 45 s)
Start bei stabilen 3:1-Rändern (max. 90 s)|Wait for stable 3:1 bars (up to 90 s)
Start erst bei stabilen Seitenrändern (max. 45 s)|Wait for stable side bars (up to 45 s)
Alle Töne des Windows-Standardgeräts aufnehmen|Record all sounds from the default playback device
Standardmikrofon mit dem Systemton mischen|Mix the default microphone with system audio
Schnelle Bildschirmkopie. Bei Mauszeiger, CPU-Encoder oder fehlendem Zugriff wird GDI verwendet.|GDI is used with the pointer or CPU encoder, or if DirectX is unavailable.
90 und 120 FPS benötigen genügend Reserven. Empfehlung mit Testbildern prüfen.|90 and 120 FPS need extra headroom. Check the recommendation first.
Auswertung und Highlights der letzten MP4|Analysis and highlights of the last MP4
Zeitmarke für Aufnahme und gepuffertes Replay setzen|Mark this moment during recording or replay
Sichern · Strg + Alt + F10|Save · Ctrl + Alt + F10
Für flüssige Spielszenen und moderaten Speicherbedarf.|Smooth gameplay with moderate storage needs.
Mehr Daten für feine Strukturen und schnelle Bewegungen beim späteren Schnitt.|More detail for editing fast motion and fine textures.
Entlastet die Aufnahme während eines externen Livestreams. Speichert lokal, startet keinen Stream.|Lower recording load during external streaming. Saves locally and does not start a stream.
Info & Hilfe|Info & help
Info und Hilfe|Info & help
Einrichtung|Setup
Handbuch|Manual
Desktop-Icon|Desktop shortcut
Bilddiagnose|Diagnostics
Bildwechsel und Wiederholungen der laufenden oder letzten Sitzung|Frame updates and repeats for the current or previous session
CPU, GPU und VRAM auch ohne Aufnahme anzeigen. Für Vollbildspiele den randlosen Fenstermodus oder den zweiten Monitor wählen.|See CPU, GPU and VRAM even when idle. Use borderless mode or a second monitor for full-screen games.
Hardware wird geprüft …|Checking hardware …
Live-Aufnahme|Recording
Aufnahme starten   ·   Strg + Alt + F9|Start recording   ·   Ctrl + Alt + F9
Aufnahme stoppen   ·   Strg + Alt + F9|Stop recording   ·   Ctrl + Alt + F9
Sichern   ·   Strg + Alt + F10|Save   ·   Ctrl + Alt + F10
Aktivieren|Enable
Deaktivieren|Disable
Als MP4 auf diesem PC speichern|Save an MP4 on this PC
Bei schmalem Intro bleibt die volle Breite|Keep full width during narrow intros
Aufnahme läuft  •  Auf diesem PC|Recording  •  On this PC
Aufnahme zusätzlich zum Replay starten|Record alongside replay
Webcam & Ton|Webcam & audio
Vorlagen|Presets
Galerie & Schnitt|Gallery & Trim
Spielprofil|Game profile
Kein Profil gewählt|No profile selected
Profil wählen …|Choose a profile …
Laden|Load
Automatik …|Auto …
Speichern …|Save …
Empfehlung|Recommend
Aufnahmeprofil|Recording settings
Hardware prüfen|Check hardware
Leistungstest|Benchmark
FFmpeg wählen|Choose FFmpeg
Bereich prüfen|Check area
Bildschirm|Display
Bildbereich|Capture area
Bildrate|Frame rate
Video-Encoder|Video encoder
Replay-Dauer|Replay length
Systemton|System audio
Mikrofon|Microphone
Mauszeiger|Pointer
Beim Start minimieren|Minimize on start
DirectX bevorzugen|Prefer DirectX
Aufnahmeweg|Capture method
Vergleich|Compare
Auto-Test|Auto test
Systemton im Video|Recording volume
Auflösung auf 75 % reduzieren|Scale output to 75%
Speicherort|Save to
Ändern|Change
Ordner öffnen|Open folder
Im Explorer zeigen|Show in Explorer
Bericht|Report
Puffer retten|Rescue buffer
Noch kein Clip gespeichert|No clip saved yet
Bilder öffnen|Open images
Taste ändern|Change key
Replay-Bild|Replay frame
PNG  ·  Originalauflösung|PNG  ·  Original size
Spielautomatik|Auto profiles
Keine Zuordnung|No profile linked
Über „Automatik …“ ein Spiel zuordnen|Use Auto to link a game
Abbrechen|Cancel
Übernehmen|Apply
Speichern|Save
Aus|Off
Voller Bildschirm|Full screen
Automatisch  ·  Spielbereich|Auto  ·  Game area
Auf Seitenränder warten|Wait for side bars
3:1  ·  Auf Spielbereich warten|3:1  ·  Wait for game
Smart  ·  Nur schwarze Ränder|Smart  ·  Black bars only
Rust  ·  GPU direkt|Rust  ·  Direct GPU
Systemton aktiviert|System audio on
Systemton + Mikrofon|System + mic
Nur Mikrofon|Mic only
Ohne Ton|No audio
Leise|Quiet
Tonsignal|Audio detected
Kein Pegel|No signal
Begrenzer aktiv|Limiter on
Originalpegel|Original level
DirectX  ·  GDI als Ersatz bei fehlendem Zugriff|DirectX  ·  GDI fallback if unavailable
DirectX  ·  HEVC direkt auf der GPU|DirectX  ·  HEVC on GPU
DirectX  ·  AV1 direkt auf der GPU|DirectX  ·  AV1 on GPU
Auto-Test vergleicht beide Wege und wählt aus|Auto test selects a capture method
NVENC erhält das Bild direkt von der GPU|NVENC receives GPU frames directly
Für Rust HEVC NVENC und DirectX ohne Mauszeiger wählen|Rust needs HEVC NVENC and DirectX without pointer
Bereit. Der gewählte Bildschirmbereich umfasst alle sichtbaren Fenster und Benachrichtigungen.|Ready. All visible windows and notifications in the chosen area will be recorded.
Prüfe Hardware und Video-Encoder mit Testbildern …|Checking hardware and encoders with test images …
Für die Aufnahme werden FFmpeg und FFprobe benötigt.|Recording requires FFmpeg and FFprobe.
Kein Encoder verfügbar. Unter „Hardware prüfen“ findest du die Details.|No encoder available. See Check hardware for details.
Unten rechts|Bottom right
Unten links|Bottom left
Oben rechts|Top right
Oben links|Top left
Oben mittig|Top center
Unten mittig|Bottom center
Frei verschieben|Custom position
Spielmonitor|Game monitor
Spielprofil speichern|Save game profile
Name des Spiels oder der Variante|Game or profile name
Das Profil speichert die Aufnahme- und Toneinstellungen, das Overlay und die Position des Wasserzeichens. Der Videoordner und die Tastenkürzel bleiben unabhängig.|Profiles store recording and audio settings, the overlay and the watermark position. The video folder and shortcuts are independent.
Statusanzeige auf dem Monitor|Monitor overlay
Messwerte im Overlay|Overlay statistics
Wasserzeichen im Video und Replay|Recording and replay watermark
Für eine freie Position die Anzeige im Beispiel verschieben.|Drag the sample to set a custom position.
„Erstellt mit SaarOSS Game Capture“ und „saaross.de“ bleiben sichtbar. Wähle eine Stelle ohne Spielanzeigen.|The Game Capture and saaross.de watermark stays visible. Choose a position clear of the game HUD.
Das Wasserzeichen bleibt bis zum Sitzungsende fest.|The watermark position is locked until the session ends.
GPU-Temperatur über NVIDIA. CPU-Temperatur bei laufendem Libre Hardware Monitor mit WMI. Ein Strich steht für fehlende Sensorwerte.|GPU temperature via NVIDIA. CPU temperature requires Libre Hardware Monitor with WMI. A dash indicates missing data.
Ordner mit ffmpeg.exe und ffprobe.exe für diese Sitzung auswählen|Choose the folder containing ffmpeg.exe and ffprobe.exe for this session
Lokale Bilderkennung   ·   Testfunktion|Local event detection   ·   Experimental
Battlefield 6   ·   Abschusssymbole|Battlefield 6   ·   Kill icons
Diablo IV   ·   Massaker-Serie (DE)|Diablo IV   ·   Kill streak (German HUD)
Automatisch   ·   Start per Strg + Alt + F9|Automatic   ·   Start with Ctrl + Alt + F9
Bei reinem Replay erkannte Szenen sichern|Save detected events in replay-only mode
Markierte Szenen nach der Sitzung exportieren|Export marked scenes after the session
DirectX ohne Mauszeiger. „Automatisch“ prüft den EXE-Namen bei Strg + Alt + F9. Für Replay oder Start per Klick das Spiel direkt wählen. Die Erkennung setzt Marken in der Aufnahme. Bei reinem Replay wird auf Wunsch der ganze Puffer nach dem Ereignis als MP4 gesichert. Erkennungsfehler sind möglich.|Use DirectX without the pointer. Automatic checks the foreground EXE on Ctrl + Alt + F9. For replay or mouse start, select a game manually. Detected events become markers. Replay-only mode can save the available buffer as an MP4. Detection can make mistakes.
Spiel, Export, Replay-Automatik und Zeiten bleiben nach einem Neustart gespeichert. Der Export beansprucht GPU und Speicherplatz. Die Clips liegen im Unterordner „Clips“. Mit Strg + Alt + F9 kannst du den Export abbrechen. Einzelne gespeicherte Replays lassen sich in der Galerie schneiden.|Game, export, automatic replay and timing persist after restart. Exports use GPU and disk space. Files go to Clips. Press Ctrl + Alt + F9 to cancel. Edit saved replays in the gallery.
Vorlauf|Lead-in
Nachlauf|Tail
Systemton und Mikrofon als eigene Spuren speichern|Record system sound and mic on separate tracks
Ton am Bildtakt ausrichten (DirectX)|Align audio to video timing (DirectX)
Dafür beide Quellen im Hauptfenster aktivieren. Spur 1 enthält den Systemton, Spur 2 das Mikrofon. Übliche Player spielen eine Spur ab. Ohne Haken bleibt der bisherige Mix.|Enable both sources first. Track 1 is system audio and track 2 is the microphone. Most players play one track. Leave unchecked to mix.
Ordnet Systemton und Mikrofon nach dem Aufnahmezeitpunkt ein. Bei Problemen für einen Vergleich ausschalten. Gilt bis zum Programmende.|Align system audio and mic by capture time. Disable for comparison. Applies until exit.
Webcam   ·   DirectX ohne Mauszeiger|Webcam   ·   DirectX without pointer
Keine Webcam gefunden. Anschluss und DirectShow-Unterstützung prüfen.|No webcam found. Check the connection and DirectShow support.
Eine gewählte Kamera erscheint bei der nächsten Aufnahme und im Replay, auch beim Start per Taste. Sie bleibt bis zum Ausschalten oder Programmende ausgewählt.|The selected camera appears in the next recording and replay, including hotkey starts, until disabled or the app closes.
Aufnahmevorlagen|Recording presets
Gaming   ·   Ausgewogen|Gaming   ·   Balanced
YouTube   ·   Hohe Bildqualität|YouTube   ·   High quality
Streaming   ·   Lokale Begleitaufnahme|Streaming   ·   Local copy
Bildbereich, Encoder, Kamera und Ton bleiben erhalten. Zur dauerhaften Nutzung anschließend als Spielprofil speichern.|Capture area, encoder, camera and audio remain unchanged. Save a game profile to keep these settings.
Clip-Ordner|Clips folder
Neu laden|Refresh
Aufnahmen|Recordings
Qualität|Quality
Szenen suchen|Find scenes
★ Markieren|★ Mark
★ Entfernen|★ Remove
Clip speichern|Save clip
Ende ]|End ]
Alle Highlights|All highlights
Schließen|Close
Replay-Bild auswählen|Select a replay frame
PNG speichern|Save PNG
← Voriges Bild|← Previous frame
Nächstes Bild →|Next frame →
Strg + Pfeil  ·  1 Sekunde|Ctrl + arrow  ·  1 second
Datum ↓|Date ↓
Spiel|Game
Ereignis|Event
Bildausgabe|Video output
Systemlast|System load
Lokale Bilderkennung|Local detection
Lade Vorschauen …|Loading previews …
Öffne Video …|Opening video …
Noch keine MP4 im Aufnahmeordner.|No MP4 in the recording folder.
Markierungen gelten für diese Auswahl. Exporte landen im Unterordner Clips.|Markers apply to this selection. Exports go to Clips.
EXE wählen …|Select EXE …
Ausgewählte Zuordnung entfernen|Remove selected link
Spielprogramm   ·   z. B. Diablo IV.exe oder bf6.exe|Game executable   ·   e.g. Diablo IV.exe or bf6.exe
Profil für dieses Spiel|Game profile
Vorhandene Zuordnungen|Existing links
Zuerst ein Spielprofil speichern. Die Zuordnung gilt beim Start mit Strg + Alt + F9, wenn das Spiel im Vordergrund ist. Ein laufendes Replay behält sein Profil.|Save a profile first. Press Ctrl + Alt + F9 in the foreground game to use the linked profile. Active replay keeps its profile.
Nur der EXE-Name zählt. Die App startet kein Spiel. Gleichnamige Programme verwenden dasselbe Profil. Ein ausgeschaltetes Mikrofon bleibt aus. Nach Sitzungsende kehrt deine Auswahl zurück.|Only the EXE name is checked. No game is launched. Matching names use the same profile. A disabled mic stays off. Your selection returns when the session ends.
""";
}
