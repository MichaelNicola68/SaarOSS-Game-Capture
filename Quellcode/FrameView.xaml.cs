using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
namespace Game;
partial class Main {
    FrameView? frameWindow;
    async void PickFrame(object sender,RoutedEventArgs e){
        if(busy||closing||frameWindow!=null)return;
        string? path=null;
        bool live=session?.Replay==true;
        if(!live){
            var pick=new Microsoft.Win32.OpenFileDialog{Title="Aufnahme oder Replay auswählen",Filter="Game Capture |*.mp4",CheckFileExists=true};
            if(Directory.Exists(folder))pick.InitialDirectory=folder;
            if(File.Exists(latest))pick.FileName=latest;
            if(pick.ShowDialog(this)!=true)return;
            path=pick.FileName;
        }
        await Act(async ()=>{
            try{
                if(live){
                    Note("Bereite die letzten bis zu 30 Sekunden vor …");
                    path=await session!.SnapshotReplay();
                }
                var file=await FrameFile.Open(path!);
                var view=new FrameView(file,folder,live){Owner=this};
                view.Resources.MergedDictionaries.Add(Resources);
                view.Saved+=name=>{ShotStatus($"PNG gespeichert  ·  {file.Width} × {file.Height}");ShotInfo.ToolTip=name;};
                view.Closed+=(_,_)=>{frameWindow=null;if(!closing&&!quit)Refresh();};
                view.Show();frameWindow=view;
                Note(live?"Bildausschnitt aus dem Replay geöffnet. Der Puffer läuft weiter.":"MP4 zur Bildauswahl geöffnet.");
            }catch{
                if(live&&path!=null)FrameFile.RemovePreview(path);
                throw;
            }
        });
    }
}
partial class FrameView:Window {
    readonly FrameFile file;
    readonly string target;
    CancellationTokenSource? active;
    public event Action<string>? Saved;
    bool closed,saving,started;
    int loaded=-1;
    internal FrameView(FrameFile source,string folder,bool temporary){
        file=source;target=folder;
        InitializeComponent();Ui.Paint(this);
        SourceName.Text=temporary?"Momentaufnahme des Replay-Puffers":Path.GetFileName(file.Path);
        Format.Text=$"{file.Width} × {file.Height}   ·   {file.Fps:0.##} FPS";
        Seek.Maximum=file.Count-1;
        Seek.Value=Math.Max(0,file.Count-1-Math.Round(file.Fps));
        if(!temporary&&ClipReport.Read(source.Path) is string report){
            var positions=ClipReport.Indices(report,source.Count);
            if(positions.Length>0){
                Stars.Visibility=Visibility.Visible;
                Stars.Items.Add("★  Highlights ("+positions.Length+")");
                foreach(var n in positions)Stars.Items.Add("★  "+file.Position(n));
                Stars.SelectedIndex=0;
                Stars.SelectionChanged+=(_,_)=>{if(Stars.SelectedIndex>0&&!saving){Seek.Value=positions[Stars.SelectedIndex-1];Stars.SelectedIndex=0;}};
            }
        }
        Loaded+=(_,_)=>{started=true;LoadPreview();};
        Closed+=(_,_)=>{
            closed=true;active?.Cancel();
            if(temporary)FrameFile.RemovePreview(file.Path);
        };
    }
    void Message(string text){Info.Text=text;Info.ToolTip=text;}
    void SeekChanged(object sender,RoutedPropertyChangedEventArgs<double> e){if(started)LoadPreview();}
    int Index=>(int)Seek.Value;
    async void LoadPreview(){
        int index=Index;
        active?.Cancel();
        using var cts=new CancellationTokenSource();
        active=cts;
        Export.IsEnabled=false;
        Previous.IsEnabled=index>0;
        Following.IsEnabled=index<file.Count-1;
        Position.Text=$"{file.Position(index)}   ·   {index+1} / {file.Count}";
        Message("Lade Bild …");
        try{
            await Task.Delay(95,cts.Token);
            var bytes=await Task.Run(()=>file.Read(index,true,cts.Token),cts.Token);
            if(closed||cts.IsCancellationRequested)return;
            var bmp=new BitmapImage();
            using var stream=new MemoryStream(bytes);
            bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;bmp.StreamSource=stream;bmp.EndInit();
            bmp.Freeze();Picture.Source=bmp;
            loaded=index;Export.IsEnabled=true;Message("PNG in Videoauflösung speichern");
        }catch(Exception e){if(!closed&&!cts.IsCancellationRequested){Picture.Source=null;Message("Vorschau fehlgeschlagen. "+e.Message);}}
        finally{if(active==cts)active=null;}
    }
    void Prev(object s,RoutedEventArgs e)=>Seek.Value--;
    void Next(object s,RoutedEventArgs e)=>Seek.Value++;
    void Done(object s,RoutedEventArgs e)=>Close();
    void KeyPress(object sender,KeyEventArgs e){
        if(e.Key==Key.Escape){Close();return;}
        if(e.Key is not (Key.Left or Key.Right))return;
        e.Handled=true;
        if(!saving)Seek.Value+=(e.Key==Key.Left?-1:1)*((Keyboard.Modifiers&ModifierKeys.Control)!=0?Math.Round(file.Fps):1);
    }
    async void SaveFrame(object sender,RoutedEventArgs e){
        if(loaded!=Index||saving||active!=null)return;
        int index=Index;
        using var cts=new CancellationTokenSource();
        active=cts;saving=true;
        Stars.IsEnabled=Seek.IsEnabled=Export.IsEnabled=Previous.IsEnabled=Following.IsEnabled=false;
        Message("Speichere PNG …");
        try{
            string path=await Task.Run(()=>file.Save(target,index,cts.Token),cts.Token);
            if(!closed){Saved?.Invoke(path);Message("Gespeichert   ·   "+Path.GetFileName(path));Info.ToolTip=path;}
        }catch(Exception ex){if(!closed)Message("Fehler. "+ex.Message);}
        finally{
            active=null;saving=false;
            Stars.IsEnabled=Seek.IsEnabled=Export.IsEnabled=true;
            Previous.IsEnabled=index>0;Following.IsEnabled=index<file.Count-1;
        }
    }
}
