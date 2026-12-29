using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Text;
namespace Game;

readonly record struct PerformancePoint(int Second,int Updates,int Late,int CPU,int GPU){
    public static IEnumerable<PerformancePoint> Parse(string report){
        foreach(var line in report.Split('\n')){
            if(!line.StartsWith("~ "))continue;
            var a=line[2..].Split(',');
            if(a.Length==5&&a.All(x=>int.TryParse(x,out _))){
                var v=a.Select(int.Parse).ToArray();
                if(v[0]>=0&&v[1] is >=0 and <=240&&v[2] is >=0 and <=240&&v[3] is >=-1 and <=100&&v[4] is >=-1 and <=100)
                    yield return new(v[0],v[1],v[2],v[3],v[4]);
            }
        }
    }
}
sealed partial class Session {
    internal LoadMeter? Meter{set{if(video!=null)video.Meter=value;}}
    internal PerformancePoint[] Points(int from,int count){
        if(video==null||count<Settings.Fps)return [];
        return video.History.Where(v=>v.Second>=from&&v.Second-from<count/Settings.Fps)
            .Select(v=>v with{Second=v.Second-from}).ToArray();
    }
    static internal void WriteGraph(StringBuilder b,PerformancePoint[] data){
        if(data.Length==0)return;
        b.AppendLine("\nVerlauf   ·   Sekunde, neue Bilder, verspätete Ausgaben, CPU %, GPU %   ·   −1 ohne Messung");
        foreach(var v in data)b.AppendLine($"~ {v.Second},{v.Updates},{v.Late},{v.CPU},{v.GPU}");
    }
    readonly Stopwatch elapsedMedia=new();
    readonly List<int> markers=[];
    public string? ActiveProfile{get;init;}
    internal int? Missed=>video?.Stats.Late;
    internal int? FramesOut=>video?.Frames;
    internal int? MarkNow(){
        if(Stopped||(!Recording&&!Replay)||p==null)return null;
        int n=(video?.Frames??(int)(elapsedMedia.Elapsed.TotalSeconds*Settings.Fps))-1;
        if(n<0||markers.Count>=10000)return null;
        if(markers.Count==0||markers[^1]!=n)markers.Add(n);
        return Math.Max(0,n-(capture??Math.Max(first,open-Settings.Seconds))*Settings.Fps);
    }
    internal int[] ClipMarks(int from,int count)=>ClipReport.Relative(markers.Concat(detected.Keys).Order(),from*Settings.Fps,count);
}

static class ClipReport {
    public static string PathFor(string mp4)=>Path.ChangeExtension(mp4,".Bericht.txt");
    public static string? Read(string mp4){
        try{
            var path=PathFor(mp4);
            if(File.Exists(path)&&new FileInfo(path).Length<=8388608)return File.ReadAllText(path);
        }catch{}
        return null;
    }
    internal static int[] Relative(IEnumerable<int> marks,int first,int count)=>marks.Where(n=>n>=first&&n-first<count).Select(n=>n-first).Distinct().ToArray();
    public static int[] Indices(string report,int count)=>report.Split('\n')
        .Where(x=>x.StartsWith("★ ",StringComparison.Ordinal)).Select(x=>x.Split('|'))
        .Select(x=>x.Length==2&&int.TryParse(x[1],out var n)?n:-1)
        .Where(n=>n>=0&&n<count).Distinct().Take(10000).ToArray();
    public static string At(int index,double fps)=>TimeSpan.FromSeconds(index/fps).ToString(@"hh\:mm\:ss\.fff");
    internal static string Describe(Film f,Session? session,int from){
        var b=new StringBuilder();
        var advice=new List<string>();
        double fps=f.VideoSeconds>0?f.Frames/f.VideoSeconds:0;
        var s=session?.Settings;
        var marks=session?.ClipMarks(from,f.Frames)??[];
        if(s!=null&&fps>0&&Math.Abs(fps-s.Fps)>0.1)advice.Add("Bildrate prüfen");
        if(f.Sound&&f.AudioSeconds>0&&f.VideoSeconds>0&&Math.Abs(f.VideoSeconds-f.AudioSeconds)>.1)advice.Add("Spurlängen prüfen");
        if(f.Sound&&session is {Heard:false})advice.Add("Kein Pegel in der Sitzung");
        if(session is {FramesOut:>0,Missed:>0}&&session.Missed*10>session.FramesOut)advice.Add("Aufnahmeleistung prüfen");
        b.AppendLine((advice.Count==0?"MP4 geprüft":string.Join("  ·  ",advice))+(marks.Length>0?"  ·  ★ "+marks.Length:""));
        b.AppendLine("SaarOSS Game Capture 1.0.0 RC1   ·   saaross.de");
        b.AppendLine(Path.GetFileName(f.Path));
        var data=session?.Points(from,f.Frames)??[];
        b.AppendLine(RecordingGrade.Summary(f,data,f.Sound&&session is {Heard:false},session?.LateAudio??0));
        if(session!=null){
            b.AppendLine("Erkennung   "+(session.Mode=="GDI"?"aus (GDI)":s!.Vision==GameVision.Off?"aus":EventInfo.Game(s.Vision)));
            if(f.Sound)b.AppendLine("Tonabgleich   "+(session.Mode=="DirectX"&&s!.SyncAudio?"Bildtakt":"Standard")+"   ·   verspätete Tonpakete der Sitzung "+session.LateAudio);
        }
        if(data.Length>0){
            var peak=data.MaxBy(x=>x.Late);
            if(peak.Late>0)b.AppendLine($"Maximal {peak.Late} verspätete Ausgaben bei {TimeSpan.FromSeconds(peak.Second):hh\\:mm\\:ss} im Video");
            b.AppendLine("Auffällig sind Sekunden mit über 10 % verspäteten Ausgaben. Übergänge können den Wert beeinflussen.");
        }
        if(session?.ActiveProfile!=null)b.AppendLine("Spielprofil   "+session.ActiveProfile);
        b.AppendLine($"\n{f.Width} × {f.Height}   ·   {f.Codec.ToUpperInvariant()}   ·   {f.Duration:F2} s");
        if(fps>0)b.AppendLine($"{f.Frames:N0} Bilder   ·   Ø {fps:F2} FPS in der MP4");
        if(s!=null)b.AppendLine($"Ziel   {s.Fps} FPS   ·   {s.Rate} Mbit/s   ·   {(s.Hybrid?"Rust / NVENC":session!.Mode)}");
        if(File.Exists(f.Path))b.AppendLine($"Gesamte Datei   Ø {new FileInfo(f.Path).Length*8d/f.Duration/1e6:F1} Mbit/s");
        b.AppendLine(!f.Sound?"Keine Tonspur":f.AudioSeconds>0&&f.VideoSeconds>0?
            $"Tonspur vorhanden   ·   Längendifferenz {Math.Abs(f.AudioSeconds-f.VideoSeconds)*1000:F0} ms":"Tonspur vorhanden");
        if(f.AudioTracks==2)b.AppendLine("Zwei getrennte Stereospuren   ·   Systemton / Mikrofon");
        if(s!=null){
            b.AppendLine("\nMesswerte der gesamten Sitzung bis zum Export");
            if(session!.FramesOut is int n&&n>0){
                b.AppendLine($"{session.Missed} von {n} Ausgaben verspätet   ·   {100d*session.Missed/n:F1} %");
                if(session.Missed*10>n)b.AppendLine(s.Fps>60?"Tipp   60 FPS testen.":"Tipp   Skalierung auf 75 % oder niedrigere Bildrate testen.");
                b.AppendLine(session.Summary);
                b.AppendLine("Wiederholungen sind bei Standbildern normal. Die Werte messen keine Spiel-FPS.");
            }else b.AppendLine("Keine DirectX-Zeitmessung verfügbar.");
            if(session.HybridError!=null||session.Fallback!=null)b.AppendLine("Ersatzweg aktiv. Details in der Bilddiagnose.");
        }
        b.AppendLine("\nGeprüft wurden die MP4-Spuren und ihre Metadaten. Die Prüfung erkennt keine inhaltlichen Bildfehler oder Tonverschiebungen.");
        if(marks.Length>0){
            b.AppendLine("\nHighlights   ·   Zeit im Clip | Bildindex ab 0");
            if(session!.Mode=="GDI")b.AppendLine("GDI-Zeiten sind geschätzt.");
            foreach(int n in marks)b.AppendLine($"★ {At(n,s!.Fps)} | {n}");
        }
        if(session?.Mode=="DirectX")EventInfo.Append(b,session.Settings.Vision,session.Moments(from,f.Frames));
        Session.WriteGraph(b,data);
        return b.ToString();
    }
    public static Film Save(Film film,Session? session,int from){
        string? text=null;
        try{
            text=Describe(film,session,from);
            using var stream=new FileStream(PathFor(film.Path),FileMode.CreateNew,FileAccess.Write,FileShare.Read);
            using var writer=new StreamWriter(stream);
            writer.Write(text);
            return film with{Report=text};
        }catch(Exception e){return film with{Report=text,ReportError=e.Message};}
    }
}
partial class Main {
    Film? lastFilm;
    DateTime starUntil;
    string starText="";
    void HighlightClick(object sender,RoutedEventArgs e){
        if(session==null||busy)return;
        if(session.MarkNow() is int n){
            starText=session.Recording?"★ Highlight   "+ClipReport.At(n,session.Settings.Fps):"★ Im Puffer markiert   ·   Replay rechtzeitig sichern";
        }else starText="Noch kein Bild oder Markierungslimit erreicht.";
        starUntil=DateTime.UtcNow.AddSeconds(3);
        Note(starText);RenderHud();
    }
    void ReportClick(object sender,RoutedEventArgs e){
        if(latest==null)return;
        var film=lastFilm?.Path==latest?lastFilm:null;
        var report=film?.Report??ClipReport.Read(latest);
        if(report==null){Note("Kein Bericht zur letzten MP4 vorhanden.");return;}
        var body=new StackPanel();
        var info=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Background=Field(),Foreground=Brushes.White,
            BorderThickness=new Thickness(0),Padding=new Thickness(14),MaxHeight=460,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            Text=report.Split("\nVerlauf   ·")[0].Trim()};
        body.Children.Add(info);
        if(report.Contains("\n~ "))body.Children.Add(LabelText("Leistungskurven unter „Galerie & Schnitt“ öffnen."));
        body.Children.Add(LabelText(film?.ReportError!=null?"Bericht nur im Speicher. "+film.ReportError:
            "Neben der MP4 gespeichert. Für markierte Stellen „Replay-Bild“ öffnen und die MP4 auswählen."));
        var dialog=BuildDialog("Aufnahmebericht",body,"Im Explorer zeigen",()=>Explorer(true));
        dialog.ShowDialog();
    }
}
