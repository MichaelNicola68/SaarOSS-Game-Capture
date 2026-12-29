using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path=System.IO.Path;
namespace Game;
partial class Main {
    void GalleryClick(object sender,RoutedEventArgs e){
        if(busy||session!=null)return;
        var gallery=new Gallery(folder,pc?.Codecs??[]){Owner=this};
        gallery.Resources.MergedDictionaries.Add(Resources);
        gallery.ShowDialog();
    }
}
partial class Gallery:Window {
    readonly string folder,clips;
    readonly List<Codec> codecs;
    readonly int[] times=[0,2,5,10,15,20,30,45,60,90,120];
    CancellationTokenSource? loading,focus,still,playing,export;
    FrameFile? file;
    int first,last;
    bool closed,changing;
    bool sound;
    string encoder="";
    readonly SortedSet<int> marks=[];
    PerformancePoint[] series=[];
    Line? cursor;
    int Index=>(int)Seek.Value;
    internal Gallery(string dir,List<Codec> available){
        folder=dir;clips=Path.Combine(dir,"Clips");codecs=available;
        InitializeComponent();Ui.Paint(this);
        SortBy.ItemsSource=new[]{"Datum ↓","Spiel","Ereignis"}.Select(Ui.T).ToArray();SortBy.SelectedIndex=0;
        ScanMode.ItemsSource=new[]{"Battlefield 6","Diablo IV"};ScanMode.SelectedIndex=0;
        Before.ItemsSource=After.ItemsSource=times.Select(t=>t+" s").ToArray();
        Before.SelectedIndex=4;After.SelectedIndex=2;
        ChartMode.ItemsSource=new[]{"Bildausgabe","Systemlast"}.Select(Ui.T).ToArray();ChartMode.SelectedIndex=0;
        Loaded+=(_,_)=>Reload(this,new());
        Closing+=(_,e)=>{if(export!=null){e.Cancel=true;Note("Export läuft. Zum Beenden zuerst abbrechen.");}};
        Closed+=(_,_)=>{closed=true;loading?.Cancel();focus?.Cancel();Stop();};
    }
    void Note(string text){Message.Text=Ui.T(text);Message.ToolTip=Message.Text;}
    static BitmapImage ImageFrom(byte[] data,int size=0){
        using var buffer=new MemoryStream(data);
        var bmp=new BitmapImage();bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;
        if(size>0)bmp.DecodePixelWidth=size;
        bmp.StreamSource=buffer;bmp.EndInit();bmp.Freeze();return bmp;
    }
    static IEnumerable<FileInfo> Videos(string dir){
        if(!Directory.Exists(dir))yield break;
        foreach(var f in new DirectoryInfo(dir).EnumerateFiles("*.mp4")){
            if((f.Attributes&FileAttributes.ReparsePoint)==0&&f.Length>0)yield return f;
        }
    }
    async void Reload(object sender,RoutedEventArgs e){
        if(export!=null)return;
        loading?.Cancel();
        using var cts=new CancellationTokenSource();loading=cts;
        try{
            Library.Items.Clear();Clear();
            var entries=SortedFiles();
            Total.Text=$"Videos   ·   {entries.Length}";
            Note(entries.Length==0?"Noch keine MP4 im Aufnahmeordner.":"Lade Vorschauen …");
            var queue=new List<(FileInfo File,Image Preview,TextBlock Detail)>();
            foreach(var info in entries){
                var card=new StackPanel();
                var thumb=new Image{Height=78,Stretch=Stretch.Uniform};
                card.Children.Add(new Border{Background=Brushes.Black,Child=thumb});
                card.Children.Add(new TextBlock{Text=info.Name,TextTrimming=TextTrimming.CharacterEllipsis,FontSize=13,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,6,0,3)});
                var desc=new TextBlock{Text=info.LastWriteTime.ToString("dd.MM.yyyy   HH:mm"),Foreground=Brushes.LightSteelBlue,FontSize=12};
                card.Children.Add(desc);
                Library.Items.Add(new ListBoxItem{Tag=info.FullName,ToolTip=info.Name,Content=card});
                queue.Add((info,thumb,desc));
            }
            if(entries.Length>0)Library.SelectedIndex=0;
            foreach(var item in queue){
                if(cts.IsCancellationRequested)return;
                try{
                    while(playing!=null||export!=null)await Task.Delay(350,cts.Token);
                    var f=await Task.Run(()=>FrameFile.Open(item.File.FullName),cts.Token);
                    int n=Math.Min(f.Count/3,(int)(f.Fps*5));
                    var bytes=await Task.Run(()=>f.Read(n,true,cts.Token),cts.Token);
                    if(cts.IsCancellationRequested)return;
                    item.Preview.Source=ImageFrom(bytes,320);
                    string report=ClipReport.Read(f.Path)??"";
                    int count=ClipReport.Indices(report,f.Count).Length;
                    var tag=TagFor(f.Path);
                    item.Detail.Text=f.Position(f.Count)[..8]+"  ·  "+(tag.Label.Length>0?tag.Label:$"{f.Width} × {f.Height}"+(count>0?$"  ·  ★ {count}":""));
                }catch{if(!cts.IsCancellationRequested)item.Detail.Text="Vorschau nicht verfügbar";}
            }
        }catch(Exception ex){if(!closed)Note(ex.Message);}
        finally{if(loading==cts)loading=null;}
    }
    void Clear(){
        ScanResult.Text="";ScanBtn.IsEnabled=Quality.IsEnabled=false;labels.Clear();mode=GameVision.Off;
        focus?.Cancel();Stop();file=null;Picture.Source=null;FileTitle.Text=Format.Text=Timecode.Text="";
        Transport.IsEnabled=Editor.IsEnabled=false;series=[];marks.Clear();UpdateStars();Graph();
    }
    async void Selected(object sender,SelectionChangedEventArgs e){
        if(export!=null)return;
        Clear();
        if(Library.SelectedItem is not ListBoxItem {Tag:string path})return;
        using var cts=new CancellationTokenSource();focus=cts;
        try{
            Note("Öffne Video …");FileTitle.Text=Path.GetFileName(path);
            var view=await Task.Run(()=>FrameFile.Open(path),cts.Token);
            var info=await Task.Run(()=>Media.Probe(path),cts.Token);
            if(cts.IsCancellationRequested)return;
            var report=ClipReport.Read(path)??"";
            series=PerformancePoint.Parse(report).Where(x=>x.Second<info.Duration).ToArray();
            marks.UnionWith(ClipReport.Indices(report,view.Count));
            file=view;sound=info.Sound;movie=info;
            mode=EventInfo.Mode(report);labels=EventInfo.Parse(report,view.Count);
            if(cache.TryGetValue(path,out var saved)){
                mode=saved.Game;labels=new(saved.Items);marks.UnionWith(labels.Keys);
            }
            if(mode!=GameVision.Off)ScanMode.SelectedIndex=(int)mode-1;
            ScanBtn.IsEnabled=Quality.IsEnabled=true;
            Format.Text=$"{view.Width} × {view.Height}  ·  {view.Fps:0.##} FPS  ·  {view.Codec.ToUpperInvariant()}  ·  {info.AudioTracks}× Ton";
            changing=true;Seek.Maximum=last=view.Count-1;first=0;Seek.Value=0;changing=false;
            encoder=ClipExport.Choose(codecs,view.Width);
            CodecInfo.Text=encoder.Length==0?"Kein Export-Encoder":"MP4  ·  "+encoder;
            CodecInfo.ToolTip="Bildgenauer Export mit neuer Kodierung. Alle Tonspuren bleiben getrennt.";
            Transport.IsEnabled=Editor.IsEnabled=true;
            UpdateStars();Graph();UpdateCut();ShowStill();
            Note((info.AudioTracks>1?"Vorschau spielt Spur 1. ":"")+"Markierungen gelten für diese Auswahl. Exporte landen im Unterordner Clips.");
        }catch(Exception ex){if(!cts.IsCancellationRequested)Note(ex.Message);}
        finally{if(focus==cts)focus=null;}
    }
    void Stop(){
        playing?.Cancel();playing=null;still?.Cancel();still=null;
        Play.Content="▶ Start";
    }
    void Position(){
        if(file==null)return;
        Timecode.Text=file.Position(Index)+" / "+file.Position(file.Count)[..8];
        AddStar.Content=Ui.T(marks.Contains(Index)?"★ Entfernen":"★ Markieren");
        if(cursor!=null)cursor.X1=cursor.X2=Chart.ActualWidth*Index/Math.Max(1,file.Count-1);
    }
    async void ShowStill(){
        Stop();Position();
        if(file is not FrameFile current)return;
        int n=Index;
        using var cts=new CancellationTokenSource();still=cts;
        try{
            await Task.Delay(100,cts.Token);
            var data=await Task.Run(()=>current.Read(n,true,cts.Token),cts.Token);
            if(!cts.IsCancellationRequested)Picture.Source=ImageFrom(data);
        }catch(Exception ex){if(!cts.IsCancellationRequested)Note(ex.Message);}
        finally{if(still==cts)still=null;}
    }
    async void TogglePlay(object sender,RoutedEventArgs e){
        if(file is not FrameFile current)return;
        if(playing!=null){ShowStill();return;}
        Stop();
        using var cts=new CancellationTokenSource();playing=cts;Play.Content="Ⅱ Pause";
        int start=Index>=current.Count-1?0:Index;
        WriteableBitmap? screen=null;
        try{
            await Task.Run(()=>Playback.Run(current,start,sound,(data,w,h,n)=>{
                if(cts.IsCancellationRequested)return;
                Dispatcher.Invoke(()=>{
                    if(cts.IsCancellationRequested)return;
                    screen??=new WriteableBitmap(w,h,96,96,PixelFormats.Bgra32,null);
                    screen.WritePixels(new Int32Rect(0,0,w,h),data,w*4,0);Picture.Source=screen;
                    changing=true;Seek.Value=n;changing=false;Position();
                });
            },msg=>Dispatcher.Invoke(()=>{if(!cts.IsCancellationRequested)Note(msg);}),cts.Token));
            if(!cts.IsCancellationRequested){Seek.Value=current.Count-1;ShowStill();}
        }catch(Exception ex){if(!cts.IsCancellationRequested)Note(ex.Message);}
        finally{if(playing==cts){playing=null;Play.Content="▶ Start";}}
    }
    void SeekChanged(object sender,RoutedPropertyChangedEventArgs<double> e){if(!changing&&file!=null)ShowStill();}
    void Prev(object s,RoutedEventArgs e){Stop();Seek.Value--;}
    void Next(object s,RoutedEventArgs e){Stop();Seek.Value++;}
    void SetIn(object s,RoutedEventArgs e){first=Index;UpdateCut();}
    void SetOut(object s,RoutedEventArgs e){last=Index;UpdateCut();}
    void UpdateCut(){
        if(file==null)return;
        Begin.Text=file.Position(first);End.Text=file.Position(last);
        Span.Text=first<=last?$"{(last-first+1)/file.Fps:F2} s":"Ende vor Start";
        Export.IsEnabled=first<=last&&encoder!="";
        Batch.IsEnabled=marks.Count>0&&encoder!="";
    }
    void UpdateStars(){
        ScanResult.Text=mode==GameVision.Off?"Lokale Bilderkennung":$"{EventInfo.Game(mode)}  ·  {labels.Keys.Count(marks.Contains)} erkannte Szenen";
        Stars.Items.Clear();Stars.Items.Add($"★  Highlights ({marks.Count})");
        if(file!=null)foreach(int n in marks)Stars.Items.Add("★  "+file.Position(n)[..8]+(labels.TryGetValue(n,out var m)?"  "+m.Name:""));
        Stars.SelectedIndex=0;Stars.IsEnabled=marks.Count>0;UpdateCut();Position();
    }
    void ToggleStar(object sender,RoutedEventArgs e){
        if(file==null)return;
        if(!marks.Remove(Index))marks.Add(Index);
        UpdateStars();Note("Markierungen für diese Auswahl geändert. Der ursprüngliche Bericht bleibt erhalten.");
    }
    void GoStar(object s,SelectionChangedEventArgs e){
        if(Stars.SelectedIndex<=0)return;
        Stop();Seek.Value=marks.ElementAt(Stars.SelectedIndex-1);Stars.SelectedIndex=0;
    }
    void CancelExport(object s,RoutedEventArgs e)=>export?.Cancel();
    void OpenOutput(object s,RoutedEventArgs e){
        try{
            Directory.CreateDirectory(clips);
            var psi=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")){UseShellExecute=false};
            psi.ArgumentList.Add(clips);Process.Start(psi)?.Dispose();
        }catch(Exception ex){Note(ex.Message);}
    }
    async void ExportClick(object sender,RoutedEventArgs e){
        if(file is not FrameFile source||export!=null||encoder=="")return;
        var stars=marks.ToArray();bool batch=sender==Batch;
        Cut[] cuts=batch?stars.Select(n=>Cut.Around(source,n,times[Before.SelectedIndex],times[After.SelectedIndex])).ToArray():[new(first,last)];
        if(batch&&Before.SelectedIndex==0&&After.SelectedIndex==0){Note("Bitte einen Vor- oder Nachlauf wählen.");return;}
        if(cuts.Length>10&&MessageBox.Show(this,$"{cuts.Length} einzelne MP4-Dateien erzeugen?","Highlights",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        using var cts=new CancellationTokenSource();export=cts;
        Stop();LockView(true);
        Progress.Value=0;Progress.Visibility=CancelBtn.Visibility=Visibility.Visible;
        int finished=0,issues=0;
        try{
            foreach(var cut in cuts){
                cts.Token.ThrowIfCancellationRequested();
                Note($"Export {finished+1} von {cuts.Length}   ·   {source.Position(cut.First)} bis {source.Position(cut.Last)}");
                var f=await Task.Run(()=>ClipExport.Save(source,cut,clips,encoder,stars,batch,cts.Token,
                    p=>Dispatcher.Invoke(()=>{Progress.Value=(finished+p)/cuts.Length;}),mode,labels.Values.ToArray()));
                if(f.ReportError!=null)issues++;
                finished++;
            }
            Note($"{finished} MP4-Datei(en) im Clip-Ordner gespeichert. „Neu laden“ zeigt die Clips."+(issues>0?$" {issues} Berichte fehlen.":""));
        }catch(OperationCanceledException){Note($"Abgebrochen. {finished} fertige Clips bleiben erhalten.");}
        catch(Exception ex){Note(ex.Message);}
        finally{
            export=null;LockView(false);
            Progress.Visibility=CancelBtn.Visibility=Visibility.Collapsed;
        }
    }
    void ModeChanged(object sender,SelectionChangedEventArgs e){if(Chart!=null)Graph();}
    void ResizeGraph(object s,SizeChangedEventArgs e)=>Graph();
    void Jump(object sender,System.Windows.Input.MouseButtonEventArgs e){
        if(export==null&&file!=null)Seek.Value=Math.Round(Seek.Maximum*e.GetPosition(Chart).X/Math.Max(1,Chart.ActualWidth));
    }
    void Graph(){
        Chart.Children.Clear();cursor=null;
        double w=Chart.ActualWidth,h=Chart.Height;
        bool load=ChartMode.SelectedIndex==1;
        double top=load?100:file?.Fps??60;
        Legend.Inlines.Clear();
        void Label(string t,Brush b)=>Legend.Inlines.Add(new System.Windows.Documents.Run(t){Foreground=b});
        Label(load?"●  CPU":"●  Neue Bilder",Brushes.Aquamarine);
        Label(load?"      ●  GPU":"      ●  Verspätet",Brushes.LightPink);
        Label(load?"     0 – 100 %":$"     0 – {top:0} pro s",Brushes.LightSteelBlue);
        if(file==null||w<10)return;
        for(int i=1;i<4;i++)Chart.Children.Add(new Line{X1=0,Y1=h*i/4,X2=w,Y2=h*i/4,Stroke=Brushes.SlateGray,Opacity=.22});
        if(series.Length==0||load&&!series.Any(v=>v.CPU>=0||v.GPU>=0))
            Chart.Children.Add(new TextBlock{Text="Keine Messreihe vorhanden   ·   ab 0.9.0 mit DirectX",Foreground=Brushes.LightSteelBlue,Margin=new Thickness(12,26,0,0)});
        else{
            void Plot(Func<PerformancePoint,int> get,Brush b){
                Polyline? line=null;
                foreach(var v in series){
                    int value=get(v);
                    if(value<0){line=null;continue;}
                    if(line==null){line=new Polyline{Stroke=b,StrokeThickness=1.6};Chart.Children.Add(line);}
                    double y=h-3-Math.Min(1,value/top)*(h-6);
                    line.Points.Add(new Point(v.Second*file.Fps*w/file.Count,y));
                    line.Points.Add(new Point((v.Second+1)*file.Fps*w/file.Count,y));
                }
            }
            Plot(v=>load?v.CPU:v.Updates,Brushes.Aquamarine);Plot(v=>load?v.GPU:v.Late,Brushes.LightPink);
        }
        cursor=new Line{Y1=0,Y2=h,Stroke=Brushes.White,StrokeThickness=1.4};Chart.Children.Add(cursor);Position();
    }
}
