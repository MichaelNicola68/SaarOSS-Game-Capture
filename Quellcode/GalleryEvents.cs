using System.Windows;
using System.Windows.Controls;
namespace Game;
partial class Gallery {
    GameVision mode;
    Film? movie;
    Dictionary<int,Moment> labels=[];
    readonly Dictionary<string,(GameVision Game,Dictionary<int,Moment> Items)> cache=new();
    (string Game,string Event,string Label) TagFor(string path){
        if(!cache.TryGetValue(path,out var value)){
            var r=ClipReport.Read(path)??"";
            value=(EventInfo.Mode(r),EventInfo.Parse(r,int.MaxValue));
        }
        string title=EventInfo.Game(value.Game);
        var hit=value.Items.Values.OrderByDescending(x=>x.Count).FirstOrDefault();
        var key=value.Items.Count==0?"":hit.Name;
        return(title,key,title+(key==""?"":" · "+key));
    }
    FileInfo[] SortedFiles(){
        var files=Videos(folder).Concat(Videos(clips));
        if(SortBy.SelectedIndex<1)return files.OrderByDescending(f=>f.LastWriteTimeUtc).ToArray();
        return files.OrderBy(f=>{
            var tag=TagFor(f.FullName);
            string key=SortBy.SelectedIndex==1?tag.Game:tag.Event;
            return key==""?"\uffff":key;
        },StringComparer.Ordinal).ThenByDescending(f=>f.LastWriteTimeUtc).ToArray();
    }
    void SortChanged(object s,SelectionChangedEventArgs e){if(IsLoaded&&export==null)Reload(s,e);}
    void LockView(bool locked){
        Transport.IsEnabled=Editor.IsEnabled=Library.IsEnabled=RefreshBtn.IsEnabled=SortBy.IsEnabled=
        ScanBtn.IsEnabled=ScanMode.IsEnabled=Quality.IsEnabled=!locked;
    }
    async void ScanClick(object sender,RoutedEventArgs e){
        if(file is not FrameFile source||export!=null)return;
        var game=(GameVision)(ScanMode.SelectedIndex+1);
        using var cts=new CancellationTokenSource();export=cts;
        Stop();LockView(true);Progress.Value=0;Progress.Visibility=CancelBtn.Visibility=Visibility.Visible;
        try{
            Note("Analysiere sichtbare Spielanzeigen …  Die Datei bleibt unverändert.");
            var result=await Task.Run(()=>SceneScan.Find(source,game,cts.Token,p=>Dispatcher.Invoke(()=>Progress.Value=p)));
            cts.Token.ThrowIfCancellationRequested();
            var original=ClipReport.Indices(ClipReport.Read(source.Path)??"",source.Count);
            marks.ExceptWith(labels.Keys.Except(original));
            labels=result;mode=game;cache[source.Path]=(mode,new(result));
            marks.UnionWith(result.Keys);
            UpdateStars();
            if(result.Count>0)Seek.Value=result.Keys.Min();
            if(Library.SelectedItem is ListBoxItem {Content:StackPanel card}&&card.Children[^1] is TextBlock detail)
                detail.Text=source.Position(source.Count)[..8]+"  ·  "+TagFor(source.Path).Label;
            Note(result.Count>0?$"{result.Count} Vorschläge. Über ★ prüfen und ggf. entfernen. „Alle Highlights“ speichert auch manuelle Marken.":"Keine passenden Anzeigen erkannt. Spielauswahl und HUD prüfen.");
        }catch(OperationCanceledException){Note("Suche abgebrochen. Bisherige Marken bleiben erhalten.");}
        catch(Exception ex){Note(ex.Message);}
        finally{
            export=null;LockView(false);
            Progress.Visibility=CancelBtn.Visibility=Visibility.Collapsed;
        }
    }
    internal static string Evaluate(Film f,PerformancePoint[] data){
        double fps=f.VideoSeconds>0?f.Frames/f.VideoSeconds:0;
        var report=ClipReport.Read(f.Path)??"";
        var line=report.Split('\n',15).FirstOrDefault(x=>x.StartsWith(RecordingGrade.Prefix,StringComparison.Ordinal));
        var lines=new List<string>{line is {Length:<260}?line.Trim():RecordingGrade.Summary(f,data,report.Contains("Kein Pegel in der Sitzung"))};
        if(data.Length>0&&fps>0){
            int late=data.Sum(v=>v.Late);
            int slow=data.Count(v=>v.Late>fps*.1);
            int repeats=data.Sum(v=>Math.Max(0,(int)Math.Round(fps)-v.Updates));
            lines.Add($"{data.Length} Messsekunden   ·   {late:N0} verspätete Ausgaben\n{slow} s mit mehr als 10 % verspäteten Bildern\n{repeats:N0} geschätzte Wiederholungen");
            var worst=data.MaxBy(x=>x.Late);
            if(slow>0)lines.Add($"Höchste Verspätungszahl bei {TimeSpan.FromSeconds(worst.Second):hh\\:mm\\:ss}. Bei Rucklern 75 % Auflösung oder weniger FPS testen.");
            int high=data.Count(v=>v.GPU>=95||v.CPU>=95);
            if(high>0)lines.Add($"CPU oder GPU in {high} Messsekunden bei mindestens 95 %.");
            lines.Add("Standbilder erzeugen ebenfalls Wiederholungen. Die Messwerte beschreiben die Aufnahme, keine Spiel-FPS.");
        }else lines.Add("Keine DirectX-Messreihe für dieses Video vorhanden.");
        if(!f.Sound)lines.Add("Keine Tonspur vorhanden.");
        else if(f.AudioSeconds>0){
            var diff=Math.Abs(f.AudioSeconds-f.VideoSeconds)*1000;
            lines.Add($"{f.AudioTracks} Tonspur(en)   ·   Längendifferenz {diff:F0} ms"+(diff>100?"\nBild und Ton am Ende prüfen.":""));
        }else lines.Add("Tondauer fehlt.");
        if(report.Contains("Kein Pegel in der Sitzung"))lines.Add("Kein Tonpegel gemessen. Windows-Ausgabegerät prüfen.");
        lines.Add("Spurlängen allein zeigen keinen hörbaren Versatz.");
        return string.Join("\n\n",lines);
    }
    void QualityClick(object sender,RoutedEventArgs e){
        if(movie!=null)MessageBox.Show(this,Evaluate(movie,series),"Aufnahmequalität");
    }
}
