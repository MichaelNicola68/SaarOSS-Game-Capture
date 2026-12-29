using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
namespace Game;

sealed record SavedGame(int Version,string Name,string Monitor,int Crop,int Fps,string Encoder,int Rate,int Seconds,
    bool SystemSound,bool Microphone,bool Pointer,bool Minimize,bool Direct,bool Hybrid,bool Reduce,int Gain,
    string? HudDevice,int HudCorner,int HudSize,int Inset,int Mark,int HudX=0,int HudY=0,int Opacity=90,int Metrics=63,bool Separate=false) {
    public override string ToString()=>Name;
    public void Validate(){
        if(Version!=1||string.IsNullOrWhiteSpace(Name)||Name.Length>48||Name.Any(char.IsControl)||
            string.IsNullOrEmpty(Monitor)||string.IsNullOrEmpty(Encoder)||Opacity is <20 or >100||Metrics is <0 or >63||Crop is <0 or >8||
            !Main.FrameRates.Contains(Fps)||Rate is not (8 or 15 or 25 or 40 or 60 or 90)||
            Seconds is not (15 or 30 or 60 or 120 or 300)||Gain is <0 or >12||HudCorner is <0 or >6||HudX is <0 or >1000||HudY is <0 or >1000||
            HudSize is <12 or >24||Inset is <0 or >180||Mark is <0 or >5||
            Hybrid&&(!Direct||Pointer||Encoder is not ("hevc_nvenc" or "av1_direct")))throw new IOException("Spielprofil ist ungültig oder stammt aus einer anderen Version.");
    }
    public static SavedGame Read(string path){
        if(new FileInfo(path).Length>16384)throw new IOException("Spielprofil zu groß.");
        var game=JsonSerializer.Deserialize<SavedGame>(File.ReadAllBytes(path))??throw new IOException("Leeres Profil.");
        game.Validate();return game;
    }
    public string WriteNew(string directory){
        Validate();
        Directory.CreateDirectory(directory);
        string file=Path.Combine(directory,Guid.NewGuid().ToString("N")+".json"),tmp=file+".tmp";
        using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            JsonSerializer.Serialize(stream,this);stream.Flush(true);
        }
        try{
            if(Read(tmp)!=this)throw new IOException("Profilprüfung fehlgeschlagen.");
            File.Move(tmp,file);return file;
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}

partial class Main {
    internal static readonly int[] FrameRates=[30,40,60,90,120];
    static string[] HudPlaces=>[..Places,"Frei verschieben"];
    static readonly string[] Places=["Unten rechts","Oben links","Unten links","Oben rechts","Oben mittig","Unten mittig"];
    static string GamesDir=>Path.Combine(Path.GetDirectoryName(shotConfig)!,"Spielprofile");
    int hudCorner=1,hudSize=15,hudInset=22,markCorner,hudX,hudY,hudOpacity=90,hudMetrics=63;
    bool applying;
    void ListGames(string? selected=null){
        List<object> list=[Ui.T("Profil wählen …")];
        int bad=0;
        try{
            if(Directory.Exists(GamesDir)){
                var games=new List<SavedGame>();
                foreach(var path in Directory.EnumerateFiles(GamesDir,"*.json")){
                    try{games.Add(SavedGame.Read(path));}catch{bad++;}
                }
                list.AddRange(games.OrderBy(g=>g.Name));
            }
        }catch{bad++;}
        Games.ItemsSource=list;
        Games.SelectedIndex=Math.Max(0,list.FindIndex(x=>x is SavedGame g&&g.Name==selected));
        Games.ToolTip=bad>0?$"{bad} Profile konnten nicht geladen werden. Die Dateien bleiben erhalten.":"Profil auswählen und mit Laden übernehmen.";
    }
    SavedGame SnapshotGame(string name){
        var s=GetProfile();
        return new(1,name,screens[Displays.SelectedIndex].DeviceName,Crop.SelectedIndex,s.Fps,s.Encoder,s.Rate,s.Seconds,
            s.SystemSound,s.Mic,s.Pointer,Minimize.IsChecked==true,s.Direct,s.Hybrid,Reduce.IsChecked==true,s.GainDb,
            SelectedHudDevice,hudCorner,hudSize,hudInset,markCorner,hudX,hudY,hudOpacity,hudMetrics,splitTracks);
    }
    void LoadGame(SavedGame game){
        game.Validate();
        int screen=Array.FindIndex(screens,s=>s.DeviceName==game.Monitor);
        int codec=pc!.Codecs.FindIndex(c=>c.Key==game.Encoder);
        if(screen<0||codec<0)throw new IOException("Monitor oder Encoder ist nicht verfügbar. Einstellungen bleiben unverändert.");
        if(game.Crop==7&&screens[screen].Bounds.Width<=3*screens[screen].Bounds.Height)
            throw new IOException("Das gewählte Warteprofil benötigt einen breiteren Monitor.");
        applying=true;
        try{
            Displays.SelectedIndex=screen;
            Crop.SelectedIndex=game.Crop;
            Fps.SelectedIndex=Array.IndexOf(FrameRates,game.Fps);
            Encoders.SelectedIndex=codec;
            Rate.SelectedIndex=Array.IndexOf(rates,game.Rate);
            Duration.SelectedIndex=Array.IndexOf(times,game.Seconds);
            Desktop.IsChecked=game.SystemSound;Mic.IsChecked=game.Microphone;Pointer.IsChecked=game.Pointer;
            Minimize.IsChecked=game.Minimize;Direct.IsChecked=game.Direct;Reduce.IsChecked=game.Reduce;
            Gain.Value=game.Gain;Route.SelectedIndex=game.Hybrid?1:0;
            (hudCorner,hudSize,hudInset,markCorner,hudX,hudY)=(game.HudCorner,game.HudSize,game.Inset,game.Mark,game.HudX,game.HudY);
            splitTracks=game.Separate;hudOpacity=game.Opacity;hudMetrics=game.Metrics;
            HudDisplay.SelectedIndex=Array.FindIndex(screens,s=>s.DeviceName==game.HudDevice)+1;
            StopPreviewMeter();ApplyHudStyle();PositionHud(true);
        }finally{applying=false;Refresh();}
    }
    void RecallClick(object sender,RoutedEventArgs e){
        if(busy||session!=null)return;
        if(Games.SelectedItem is not SavedGame game){Note("Bitte ein vorhandenes Spielprofil wählen.");return;}
        try{
            if(game.Microphone&&Mic.IsChecked!=true&&MessageBox.Show(this,"Dieses Profil aktiviert das Mikrofon bei der nächsten Aufnahme. Profil laden?",
                "Mikrofon im Spielprofil",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            LoadGame(game);
            Note($"Geladen  ·  {game.Name}  ·  {game.Fps} FPS  ·  {game.Rate} Mbit/s  ·  {Places[markCorner]}  ·  Mikrofon "+(game.Microphone?"an":"aus"));
        }catch(Exception ex){Note(ex.Message);}
    }
    void StoreClick(object sender,RoutedEventArgs e){
        if(busy||session!=null)return;
        var box=new TextBox{MaxLength=48,Background=Field(),Foreground=Brushes.White,Padding=new Thickness(10,8,10,8),
            BorderBrush=Brushes.SlateGray,Margin=new Thickness(0,8,0,10)};
        var body=new StackPanel();
        body.Children.Add(LabelText("Name des Spiels oder der Variante"));
        body.Children.Add(box);
        body.Children.Add(LabelText("Das Profil speichert die Aufnahme- und Toneinstellungen, das Overlay und die Position des Wasserzeichens. Der Videoordner und die Tastenkürzel bleiben unabhängig."));
        box.Loaded+=(_,_)=>box.Focus();
        Dialog("Spielprofil speichern",body,"Speichern",()=>{
            string title=box.Text.Trim();
            if(title.Length==0)throw new IOException("Bitte einen Namen eingeben.");
            if(Games.Items.OfType<SavedGame>().Any(g=>string.Equals(g.Name,title,StringComparison.OrdinalIgnoreCase)))
                throw new IOException("Der Name ist schon vergeben. Bitte eine neue Variante benennen.");
            SnapshotGame(title).WriteNew(GamesDir);
            ListGames(title);Note("Spielprofil gespeichert  ·  "+title);
        });
    }
    static Brush Field()=>new SolidColorBrush(Color.FromRgb(15,27,43));
    static TextBlock LabelText(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap,Foreground=new SolidColorBrush(Color.FromRgb(191,210,231)),LineHeight=21};
    Window BuildDialog(string title,StackPanel body,string accept,Action apply){
        var content=new StackPanel{Margin=new Thickness(24)};
        var dialog=new Window{Title=title,Owner=this,Width=510,SizeToContent=SizeToContent.Height,MaxHeight=SystemParameters.WorkArea.Height*.94,
            Background=Background,Foreground=Foreground,FontFamily=FontFamily,FontSize=14,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Content=new ScrollViewer{Background=Background,Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
        foreach(var type in new[]{typeof(Button),typeof(ComboBox),typeof(ComboBoxItem)})dialog.Resources[type]=FindResource(type);
        content.Children.Add(new TextBlock{Text=title,Foreground=(Brush)FindResource("mint"),FontSize=21,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,18)});
        content.Children.Add(body);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,20,0,0)};
        actions.Children.Add(new Button{Content="Abbrechen",IsCancel=true});
        var ok=new Button{Content=accept,IsDefault=true,Margin=new Thickness(10,0,0,0),Background=(Brush)FindResource("mint"),Foreground=Field()};
        ok.Click+=(_,_)=>{try{apply();dialog.DialogResult=true;}catch(Exception ex){MessageBox.Show(dialog,ex.Message,title,MessageBoxButton.OK,MessageBoxImage.Warning);}};
        actions.Children.Add(ok);content.Children.Add(actions);
        Ui.Paint(dialog);
        if(preview)dialog.ContentRendered+=(_,_)=>{
            var surface=(FrameworkElement)dialog.Content;
            var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(surface.ActualWidth),(int)Math.Ceiling(surface.ActualHeight),96,96,PixelFormats.Pbgra32);
            bmp.Render(surface);
            var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using var output=new FileStream("Dialog-"+Guid.NewGuid().ToString("N")[..8]+".png",FileMode.CreateNew);
            png.Save(output);
            if(title.StartsWith("Empfehlung")&&Environment.GetCommandLineArgs().Contains("--empfehlungstest"))apply();
            dialog.DialogResult=false;
        };
        return dialog;
    }
    void Dialog(string title,StackPanel body,string accept,Action apply)=>BuildDialog(title,body,accept,apply).ShowDialog();
    static (int X,int Y) Anchor(System.Drawing.Rectangle b,int w,int h,int corner,int inset,int px=0,int py=0){
        if(corner==6)return (b.Left+Math.Max(0,b.Width-w)*px/1000,b.Top+Math.Max(0,b.Height-h)*py/1000);
        int x=corner switch{1 or 2=>inset,4 or 5=>(b.Width-w)/2,_=>b.Width-w-inset};
        int y=corner is 1 or 3 or 4?inset:b.Height-h-inset;
        return (b.Left+Math.Clamp(x,0,Math.Max(0,b.Width-w)),b.Top+Math.Clamp(y,0,Math.Max(0,b.Height-h)));
    }
    void ApplyHudStyle(){
        hudText.FontSize=hudSize;
        if(hud?.Content is Border panel)panel.Background=new SolidColorBrush(Color.FromArgb((byte)Math.Round(255*hudOpacity/100d),10,19,32));
        RenderHud();
        if(hud?.IsVisible==true){hud.UpdateLayout();PositionHud(true);}
    }
    void LookClick(object sender,RoutedEventArgs e){
        var body=new StackPanel();
        var pos=new ComboBox{ItemsSource=HudPlaces.Select(Ui.T).ToArray(),SelectedIndex=hudCorner,Margin=new Thickness(0,5,0,14)};
        var mark=new ComboBox{ItemsSource=Places.Select(Ui.T).ToArray(),SelectedIndex=markCorner,Margin=new Thickness(0,5,0,10),IsEnabled=session==null};
        body.Children.Add(LabelText("Statusanzeige auf dem Monitor"));body.Children.Add(pos);
        Slider Scale(string name,int current,int min,int max,string unit=" px"){
            name=Ui.T(name);var text=LabelText(name+"   ·   "+current+unit);
            var slider=new Slider{Minimum=min,Maximum=max,Value=current,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(0,7,0,16)};
            slider.ValueChanged+=(_,_)=>text.Text=name+"   ·   "+(int)slider.Value+unit;
            body.Children.Add(text);body.Children.Add(slider);return slider;
        }
        var size=Scale("Schriftgröße",hudSize,12,24);
        var offset=Scale("Randabstand der Anzeige",hudInset,0,180);
        var alpha=Scale("Deckkraft des Hintergrunds",hudOpacity,20,100," %");
        var options=new WrapPanel{Margin=new Thickness(0,8,0,9)};
        var checks=new List<CheckBox>();
        foreach(var label in new[]{"CPU","GPU","VRAM","RAM","Temperaturen","Aufnahmeleistung"}){
            var cb=new CheckBox{Content=label,IsChecked=(hudMetrics&(1<<checks.Count))!=0,Foreground=Brushes.White,Margin=new Thickness(0,0,16,8)};
            checks.Add(cb);options.Children.Add(cb);
        }
        body.Children.Add(LabelText("Messwerte im Overlay"));
        body.Children.Add(options);
        body.Children.Add(LabelText("GPU-Temperatur über NVIDIA. CPU-Temperatur bei laufendem Libre Hardware Monitor mit WMI. Ein Strich steht für fehlende Sensorwerte."));
        int px=hudX,py=hudY;
        var canvas=new Canvas{Background=Field(),Height=100,Margin=new Thickness(0,4,0,14),ClipToBounds=true,Cursor=System.Windows.Input.Cursors.SizeAll};
        var badge=new Border{Background=(Brush)FindResource("mint"),Width=104,Height=25,CornerRadius=new CornerRadius(4),
            Child=new TextBlock{Text="CPU  GPU  VRAM",Foreground=Field(),FontSize=12,FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
        canvas.Children.Add(badge);
        badge.Opacity=alpha.Value/100;
        alpha.ValueChanged+=(_,_)=>badge.Opacity=alpha.Value/100;
        void Draw(){
            if(canvas.ActualWidth<105)return;
            var (x,y)=Anchor(new(0,0,(int)canvas.ActualWidth,100),104,25,pos.SelectedIndex,(int)offset.Value/12,px,py);
            Canvas.SetLeft(badge,x);Canvas.SetTop(badge,y);
            offset.IsEnabled=pos.SelectedIndex!=6;
        }
        void Drag(System.Windows.Input.MouseEventArgs m){
            var pt=m.GetPosition(canvas);
            px=(int)Math.Clamp(1000*(pt.X-52)/Math.Max(1,canvas.ActualWidth-104),0,1000);
            py=(int)Math.Clamp(1000*(pt.Y-12.5)/75,0,1000);
            pos.SelectedIndex=6;Draw();
        }
        canvas.SizeChanged+=(_,_)=>Draw();
        canvas.MouseLeftButtonDown+=(_,m)=>{canvas.CaptureMouse();Drag(m);};
        canvas.MouseMove+=(_,m)=>{if(canvas.IsMouseCaptured)Drag(m);};
        canvas.MouseLeftButtonUp+=(_,_)=>canvas.ReleaseMouseCapture();
        pos.SelectionChanged+=(_,_)=>Draw();
        offset.ValueChanged+=(_,_)=>Draw();
        body.Children.Add(LabelText("Für eine freie Position die Anzeige im Beispiel verschieben."));
        body.Children.Add(canvas);
        body.Children.Add(LabelText("Wasserzeichen im Video und Replay"));body.Children.Add(mark);
        body.Children.Add(LabelText(session!=null?"Das Wasserzeichen bleibt bis zum Sitzungsende fest.":"„Erstellt mit SaarOSS Game Capture“ und „saaross.de“ bleiben sichtbar. Wähle eine Stelle ohne Spielanzeigen."));
        Dialog("Overlay & Logo",body,"Übernehmen",()=>{
            (hudCorner,hudSize,hudInset,hudX,hudY)=(pos.SelectedIndex,(int)size.Value,(int)offset.Value,px,py);
            hudOpacity=(int)alpha.Value;hudMetrics=0;
            for(int i=0;i<checks.Count;i++)if(checks[i].IsChecked==true)hudMetrics|=1<<i;
            if(session==null)markCorner=mark.SelectedIndex;
            ApplyHudStyle();Note("Overlay  ·  "+HudPlaces[hudCorner]+"    •    Wasserzeichen  ·  "+Places[markCorner]);
        });
    }
}

