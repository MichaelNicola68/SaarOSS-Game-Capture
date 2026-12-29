using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Screen=System.Windows.Forms.Screen;
namespace Game;
partial class Main:Window {
    readonly int[] times=[15,30,60,120,300],rates=[8,15,25,40,60,90];
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(350)};
    static readonly string DefaultDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),"SaarOSS Game Capture");
    string folder=DefaultDir;
    CancellationTokenSource? areaWait;
    string lastReport="Starte eine Aufnahme oder ein Replay mit DirectX. Hier siehst du die Bildwechsel, Wiederholungen und Wartezeiten der Sitzung.";
    void Diagnosis(object sender,RoutedEventArgs e)=>MessageBox.Show(this,CurrentReport,"Bilddiagnose · "+(session==null?"Letzte Sitzung":"Laufende Sitzung"));
    Machine? pc;
    Session? session;
    LoadMeter? meter;
    string CurrentReport=>session==null?lastReport:session.Diagnostics+"\n\n"+meter?.Text;
    Screen[] screens=[];
    bool ready,busy=true,closing,quit,armedOverlay=true;
    string notice="",keys="";
    DateTime confirmation;
    string? latest;
    Window? hud;
    TextBlock hudText=new(){FontFamily=new FontFamily("Consolas"),FontSize=15,FontWeight=FontWeights.Bold,Foreground=Brushes.Aquamarine};
    IntPtr hwnd;
    [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(IntPtr h,int id,uint mod,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h,int affinity);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int i,int value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr pos,int x,int y,int w,int height,uint flags);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int v,int len);
    readonly bool preview;
    public Main(bool preview=false){
        this.preview=preview;
        InitializeComponent();
        Height=Math.Max(MinHeight,Math.Min(Height,SystemParameters.WorkArea.Height-20));
        Ui.Paint(this);
        if(Ui.English)SaveBtn.Content="Save   ·   Ctrl + Alt + F10";
        BindButton.LostKeyboardFocus+=(_,_)=>EndBinding();
        Deactivated+=(_,_)=>EndBinding();
        UpdateGain();
        using var ico=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        if(ico!=null)Icon=Imaging.CreateBitmapSourceFromHIcon(ico.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
        Route.ItemsSource=new[]{"C#  ·  Standard",Ui.T("Rust  ·  GPU direkt")};Route.SelectedIndex=0;
        Crop.ItemsSource=new[]{"Voller Bildschirm","16:9  ·  Mitte","16:9  ·  Links","16:9  ·  Rechts","Automatisch  ·  Spielbereich","3:1  ·  Mitte","Auf Seitenränder warten","3:1  ·  Auf Spielbereich warten","Smart  ·  Nur schwarze Ränder"}.Select(Ui.T).ToArray();Crop.SelectedIndex=4;
        Fps.ItemsSource=FrameRates.Select(f=>$"{f} FPS").ToArray();Fps.SelectedIndex=2;
        Rate.ItemsSource=rates.Select(x=>x+" Mbit/s");Rate.SelectedIndex=3;
        Duration.ItemsSource=times.Select(x=>x+Ui.T(" Sekunden"));Duration.SelectedIndex=1;
        foreach(var cb in new[]{Desktop,Mic,Pointer,Direct,Reduce})cb.Click+=(_,_)=>Refresh();
        SourceInitialized+=(_,_)=>{
            hwnd=new WindowInteropHelper(this).Handle;
            int on=1;DwmSetWindowAttribute(hwnd,20,ref on,4);
            HwndSource.FromHwnd(hwnd).AddHook(HotKey);
            InitShot();
            if(!preview&&shotKey==new ShotKey(3,0x77))HighlightBtn.Content="★  Highlight   ·   Kürzel für PNG aktiv";
            else if(!preview&&!RegisterHotKey(hwnd,276,0x4003,0x77)){
                HighlightBtn.Content="★  Highlight   ·   Taste belegt";keys+=" Strg+Alt+F8";
            }
            if(!preview)for(int i=0;i<3;i++)if(!RegisterHotKey(hwnd,270+i,0x4003,0x78u+(uint)i))keys+=" F"+(9+i);
        };
        if(!preview){ListGames();ReadLinks();ReadHighlightSettings();}
        else Games.ItemsSource=new[]{Ui.T("Kein Profil gewählt")};
        Games.SelectedIndex=0;
        Closing+=ClosingWindow;
        Closed+=(_,_)=>{timer.Stop();if(!preview)UnregisterHotKey(hwnd,276);StopPreviewMeter();hud?.Close();if(shotId!=0)UnregisterHotKey(hwnd,shotId);for(int i=0;i<3;i++)UnregisterHotKey(hwnd,270+i);};
        timer.Tick+=Tick;
        Loaded+=async (_,_)=>{
            await Detect();
            if(!preview&&!closing&&IsVisible&&(!LocalSetup.Saved||pc?.Codecs.Count is null or 0||LocalSetup.Warning!=null))Configure();
            if(preview){
                await Task.Delay(350);Snapshot();
                Configure();UpdatesClick(this,new());
                if(ready&&Encoders.SelectedIndex>=0){
                    VerifyProfileUI();
                    PresetClick(this,new());
                    HighlightsClick(this,new());
                    CreatorClick(this,new());
                    if(Environment.GetCommandLineArgs().Contains("--galerietest")){
                        var w=new Gallery(Path.GetFullPath("creatortest"),pc!.Codecs){Owner=this};
                        w.Resources.MergedDictionaries.Add(Resources);
                        w.Show();
                        try{await w.VerifyView();}finally{w.Close();}
                        await VerifyAutomaticExport();
                    }
                    if(Environment.GetCommandLineArgs().Contains("--empfehlungstest")){
                        await Recommend();
                        if(!notice.StartsWith("Empfehlung übernommen"))throw new IOException(notice);
                        File.WriteAllText("Empfehlung-"+Guid.NewGuid().ToString("N")[..8]+".txt",notice+"\n"+Output(GetProfile()).Input);
                        quit=true;Close();return;
                    }
                    var full=GetProfile();Crop.SelectedIndex=1;var cropped=GetProfile();
                    Crop.SelectedIndex=5;
                    if(GetProfile().Width!=GetProfile().Height*3)throw new IOException("3:1");
                    Crop.SelectedIndex=7;
                    if(!WaitWide||!Automatic||GetProfile()!=full||!RecordHint.Text.Contains("90 s"))throw new IOException("Warteprofil");
                    Crop.SelectedIndex=4;
                    if(GetProfile()!=full)throw new IOException("Automatik");
                    if(full.CanHybrid){
                        Route.SelectedIndex=1;
                        if(!GetProfile().Hybrid)throw new IOException("Rust-Auswahl");
                        Pointer.IsChecked=true;Refresh();
                        if(GetProfile().Hybrid||Route.IsEnabled)throw new IOException("Mauszeiger");
                        Pointer.IsChecked=false;Refresh();
                        Route.SelectedIndex=0;
                    }
                    Reduce.IsChecked=true;
                    if(full.Width>=800&&Output(full).Width>=full.Width)throw new IOException("Skalierung");
                    Reduce.IsChecked=false;
                    if(cropped.Width*9!=cropped.Height*16||cropped.Width>full.Width)throw new IOException("Bildbereich");
                    ToggleOverlay(this,new());await Task.Delay(120);
                    if(hud?.IsVisible!=true)throw new IOException("Overlay fehlt");
                    await CheckHudPreview();
                    ToggleOverlay(this,new());
                    if(hud.IsVisible)throw new IOException("Overlay bleibt sichtbar");
                }
                quit=true;Close();return;
            }
            timer.Start();
        };
    }
    void Snapshot(){
        var view=(FrameworkElement)Content;
        var img=new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
        img.Render(view);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(img));
        using var f=new FileStream("Vorschau-"+Guid.NewGuid().ToString("N")[..8]+".png",FileMode.CreateNew);png.Save(f);
    }
    async Task Detect(){
        busy=true;ready=false;
        string? selectedHud=SelectedHudDevice;
        screens=Screen.AllScreens.OrderByDescending(s=>s.Primary).ToArray();
        Displays.ItemsSource=screens.Select(Machine.ScreenLabel).ToArray();
        Displays.SelectedIndex=0;
        FillHudDisplays(selectedHud);
        Note("Prüfe Hardware und Video-Encoder mit Testbildern …");Refresh();
        try{
            pc=await Task.Run(()=>Machine.Detect(folder));
            Device.Text=string.Join("   /   ",pc.GPUs.Select(g=>g.Name))+"    •    "+screens.Length+(Ui.English?(screens.Length==1?" display":" displays"):" Bildschirm"+(screens.Length==1?"":"e"));
            Device.ToolTip=pc.SystemInfo;
            Encoders.ItemsSource=pc.Codecs;
            Encoders.SelectedIndex=pc.Codecs.Count==0?-1:0;
            ready=true;ChooseCodec();
            Note(pc.Codecs.Count==0?"Kein Encoder verfügbar. Unter „Hardware prüfen“ findest du die Details.":"Bereit. Der gewählte Bildschirmbereich umfasst alle sichtbaren Fenster und Benachrichtigungen.");
            if(!preview)FindLatest();
        }catch(Exception e){Note("Hardwareprüfung fehlgeschlagen. "+e.Message);}
        finally{busy=false;Refresh();}
    }
    void FindLatest(){
        latest=null;ShowGrade(null);
        if(!Directory.Exists(folder))return;
        latest=new DirectoryInfo(folder).EnumerateFiles("*.mp4").Where(f=>f.Name.StartsWith("Aufnahme-")||f.Name.StartsWith("Replay-")||f.Name.StartsWith("Gerettet-")).OrderByDescending(f=>f.LastWriteTimeUtc).FirstOrDefault()?.FullName;
        var root=Path.Combine(folder,"SaarOSS-Puffer");
        if(latest!=null)ShowGrade(ClipReport.Read(latest));
        if(Directory.Exists(root)&&Directory.EnumerateDirectories(root).Any(d=>Directory.EnumerateFiles(d,"teil????????.mkv").Any(Session.MayHaveMedia)))Note("Nicht abgeschlossene Sitzung gefunden. Über „Puffer retten“ eine MP4-Kopie erstellen.");
    }
    Profile Output(Profile p)=>Reduce.IsChecked==true?p.Reduced():p;
    bool Automatic=>Crop.SelectedIndex is 4 or 6 or 7 or 8;
    bool SmartArea=>Crop.SelectedIndex==8;
    bool WaitWide=>Crop.SelectedIndex==7;
    string AreaText(Profile p){
        var screen=screens[Displays.SelectedIndex].Bounds;
        double reduction=100*(1-(double)p.Width*p.Height/((double)screen.Width*screen.Height));
        return p.Width+" × "+p.Height+(reduction>0.1?$"  ·  {reduction:F1} % weniger Pixel":"  ·  volle Fläche");
    }
    void ChooseCodec(){
        if(pc==null||pc.Codecs.Count==0||Displays.SelectedIndex<0)return;
        var bounds=screens[Displays.SelectedIndex].Bounds;
        int w=Crop.SelectedIndex switch{1 or 2 or 3=>Math.Min(bounds.Width/32,bounds.Height/18)*32,5=>Math.Min(bounds.Width/12,bounds.Height/4)*12,_=>bounds.Width};
        Encoders.SelectedItem=pc.Ranked(screens[Displays.SelectedIndex].DeviceName,w).FirstOrDefault()??pc.Codecs[0];
    }
    Profile GetProfile(){
        if(!ready||Displays.SelectedIndex<0||Encoders.SelectedItem is not Codec c)throw new IOException("Kein Aufnahmeprofil verfügbar.");
        var r=Screenshots.Area(screens[Displays.SelectedIndex].Bounds,Crop.SelectedIndex);
        return new Profile(folder,r.Left,r.Top,r.Width,r.Height,FrameRates[Math.Max(0,Fps.SelectedIndex)],times[Duration.SelectedIndex],c.Key,rates[Rate.SelectedIndex],Desktop.IsChecked==true,Mic.IsChecked==true,Pointer.IsChecked==true,Direct:Direct.IsChecked==true,GainDb:(int)Gain.Value,Hybrid:WantsGpu(),MarkCorner:markCorner,Split:splitTracks,Camera:webcam);
    }
    void Changed(object sender,SelectionChangedEventArgs e){
        if(!ready)return;
        if(applying)return;
        if(sender==Crop||sender==Displays)ChooseCodec();
        if(sender==Encoders&&Av1Direct)Route.SelectedIndex=1;
        if(sender==Displays){StopPreviewMeter();PositionHud(true);}
        Refresh();
    }
    void Note(string message){
        notice=message;message=Ui.T(message);
        State.Text=(keys.Length>0?"Tastenkonflikt bei"+keys+". Bitte Schaltflächen verwenden.  ":"")+message;
    }
    static string Time(int sec)=>TimeSpan.FromSeconds(sec).ToString(@"hh\:mm\:ss");
    void UpdateGain(){
        if(GainValue==null||Gain==null||Limiter==null)return;
        int db=(int)Gain.Value;
        GainValue.Text=db==0?"0 dB":$"+{db} dB";
        Limiter.Text=db>0?"Begrenzer aktiv":"Originalpegel";
        session?.SetGain(db);
    }
    void GainChanged(object sender,RoutedPropertyChangedEventArgs<double> args)=>UpdateGain();
    void ResetGain(object sender,RoutedEventArgs e)=>Gain.Value=0;
    bool Av1Direct=>Encoders.SelectedItem is Codec {Key:"av1_direct"};
    bool WantsGpu()=>Av1Direct||Route.SelectedIndex==1&&Direct.IsChecked==true&&Pointer.IsChecked!=true&&Encoders.SelectedItem is Codec {Key:"hevc_nvenc"};
    void AudioStatus(){
        bool enabled=Desktop.IsChecked==true||Mic.IsChecked==true;
        int level=session?.Peak??0;
        Meter.Value=100*Math.Sqrt(level/32768d);
        AudioInfo.Text=!enabled?"Ohne Ton":session==null?
            (Desktop.IsChecked==true?(Mic.IsChecked==true?"Systemton + Mikrofon":"Systemton aktiviert"):"Nur Mikrofon"):
            level>32?"Tonsignal":session.Heard?"Leise":"Kein Pegel";
        AudioInfo.Foreground=(!enabled||session!=null&&!session.Heard)?Brushes.LightSalmon:Brushes.LightSteelBlue;
        if(session==null)Method.Text=Av1Direct?"DirectX  ·  AV1 direkt auf der GPU":WantsGpu()?"DirectX  ·  HEVC direkt auf der GPU":Pointer.IsChecked==true?"GDI für Mauszeiger":Direct.IsChecked!=true||Encoders.SelectedItem is Codec {Key:"libx264"}?"GDI  ·  Kompatibilitätsmodus":"DirectX  ·  GDI als Ersatz bei fehlendem Zugriff";
        else Method.Text=(session.Settings.Hybrid?"Rust · GPU direkt":session.HybridError!=null&&session.Mode=="DirectX"?"C# · Ersatz":session.Mode)+(session.Mode=="DirectX"?"  ·  "+session.Live:session.Fallback!=null?"  ·  DirectX nicht verfügbar":"  ·  Kompatibilitätsmodus");
        Method.ToolTip=session?.HybridError??session?.Fallback??"Aktualisierungen der Bildquelle, keine Messung der Spiel-FPS";
        AudioInfo.ToolTip=pc?.Audio;
    }
    void Refresh(){
        bool running=session!=null,recording=session?.Recording==true,replay=session?.Replay==true;
        bool ok=ready&&!busy&&Encoders.SelectedIndex>=0;
        bool eligible=Direct.IsChecked==true&&Pointer.IsChecked!=true&&Encoders.SelectedItem is Codec {Key:"hevc_nvenc"};
        Route.IsEnabled=CompareGpu.IsEnabled=CompareOnly.IsEnabled=eligible;
        RouteHint.Text=running?(session!.Settings.Hybrid?"GPU direkt aktiv":session.HybridError!=null?"C# als Ersatz aktiv":"Standard aktiv"):
            Av1Direct?"AV1 benötigt DirectX ohne Mauszeiger":!eligible?"Für Rust HEVC NVENC und DirectX ohne Mauszeiger wählen":
            Route.SelectedIndex==1?"NVENC erhält das Bild direkt von der GPU":"Auto-Test vergleicht beide Wege und wählt aus";
        if(running&&meter!=null)RouteHint.Text=meter.Values.Select(7);
        RouteHint.ToolTip=session?.HybridError??(running?"Systemweite CPU-Last, GPU-Auslastung und belegter dedizierter Grafikspeicher. Ein Strich bedeutet, dass kein Messwert verfügbar ist.":RouteHint.Text);
        Setup.IsEnabled=Updates.IsEnabled=!running&&!busy&&!takingShot;
        Settings.IsEnabled=ChangeFolder.IsEnabled=!running&&!busy;
        AutoStateText();
        GalleryBtn.IsEnabled=!running&&!busy;
        CreatorBtn.IsEnabled=PresetsBtn.IsEnabled=ok&&!running;
        HighlightsBtn.IsEnabled=cutting!=null||ok&&!running;
        HighlightsBtn.Content=cutting!=null?"Abbrechen":"★ Highlights";
        HighlightsBtn.ToolTip=RecognitionLine.ToolTip=RecognitionLine.Text=DetectionStatus(false);
        RecognitionLine.Foreground=visionMode==GameVision.Off&&configIssue==null?System.Windows.Media.Brushes.LightSteelBlue:
            RecognitionLine.Text.Contains("Erkennung   aus")||configIssue!=null||RecognitionLine.Text.Contains("nötig")?System.Windows.Media.Brushes.LightSalmon:System.Windows.Media.Brushes.Aquamarine;
        CreatorState.Text=(webcam==null?"Webcam aus":"● Webcam an")+"  ·  "+(splitTracks?(Desktop.IsChecked==true&&Mic.IsChecked==true?"Getrennte Tonspuren":"Trennung bei zwei Quellen"):"Gemeinsame Tonspur");
        CreatorState.Foreground=webcam==null? (Brush)FindResource("dim"):Brushes.LightPink;
        HighlightBtn.IsEnabled=running&&!busy&&!session!.Stopped;
        ReportBtn.IsEnabled=!busy&&latest!=null;
        AutoBtn.IsEnabled=Games.IsEnabled=RecallBtn.IsEnabled=StoreBtn.IsEnabled=SuggestBtn.IsEnabled=ok&&!running;
        LookBtn.IsEnabled=!busy;
        HardwareBtn.IsEnabled=Tools.IsEnabled=Recover.IsEnabled=!running&&!busy;
        Benchmark.IsEnabled=!running&&ok;
        Inspect.IsEnabled=Automatic&&!running&&ok;
        RecordBtn.IsEnabled=ArmBtn.IsEnabled=ok;SaveBtn.IsEnabled=ok&&replay&&session!.Started;
        RecordBtn.Content=(recording?"Aufnahme stoppen":"Aufnahme starten")+"   ·   Strg + Alt + F9";
        FramesBtn.IsEnabled=!busy&&frameWindow==null&&(!replay||session!.Started);
        if(cutting!=null){
            RecordBtn.IsEnabled=true;
            RecordBtn.Content="Export abbrechen   ·   Strg + Alt + F9";
        }
        if(areaWait!=null){
            RecordBtn.IsEnabled=true;
            RecordBtn.Content="Warten abbrechen   ·   Strg + Alt + F9";
        }
        ArmBtn.Content=replay?"Deaktivieren":"Aktivieren";
        RecordHint.Text=recording?"Aufnahme läuft  •  Auf diesem PC":replay?"Aufnahme zusätzlich zum Replay starten":"Als MP4 auf diesem PC speichern";
        if(session is {Advice.Length:>0})RecordHint.Text=session.Advice;
        if(session?.Reconnecting==true)RecordHint.Text="Bildquelle wird neu verbunden …";
        if(!running&&Displays.SelectedIndex>=0&&Displays.SelectedIndex<screens.Length){
            var bounds=screens[Displays.SelectedIndex].Bounds;
            if(Crop.SelectedIndex is 1 or 2 or 3 or 5 && Screenshots.Area(bounds,Crop.SelectedIndex).Size!=bounds.Size)
                RecordHint.Text="Fester Ausschnitt · Bildteile können fehlen";
            if(Crop.SelectedIndex==4&&bounds.Width>2*bounds.Height)
                RecordHint.Text="Bei schmalem Intro bleibt die volle Breite";
        }
        if(!running&&FrameRates[Math.Max(0,Fps.SelectedIndex)]>60)
            RecordHint.Text="Hohe Bildrate · Empfehlung vorab prüfen";
        if(!running&&SmartArea)RecordHint.Text=areaWait==null?"Wartet auf sichtbares Spielbild (max. 45 s)":"Prüfe Bild und Ränder …";
        if(!running&&WaitWide)RecordHint.Text=areaWait==null?"Start bei stabilen 3:1-Rändern (max. 90 s)":"Warte auf 3:1-Spielbereich …";
        if(!running&&Crop.SelectedIndex==6)RecordHint.Text=areaWait==null?"Start erst bei stabilen Seitenrändern (max. 45 s)":"Warte auf stabile Seitenränder …";
        Clock.Text=Time(session?.Length??0);
        int sec=times[Math.Max(0,Duration.SelectedIndex)],filled=replay?session!.Buffered:0;
        Buffer.Text=$"{filled} / {sec} s";Bar.Maximum=sec;Bar.Value=filled;
        Dir.Text=folder;Dir.ToolTip=folder;
        ShowBtn.IsEnabled=latest!=null;
        Latest.Text=latest==null?"Noch kein Clip gespeichert":Path.GetFileName(latest);
        if(ready&&Encoders.SelectedIndex>=0){
            var s=session?.Settings??Output(GetProfile());
            string space="";
            try{long available=session is {Available:>0}?session.Available:Media.Free(folder);
                space=$"   •   {available/1073741824d:F1} GB frei";}catch{}
            string area=WaitWide&&session==null?"3:1  ·  "+Output(BorderSize.ThreeToOne(GetProfile())).Size:Automatic&&session==null?$"Auto bis {s.Width} × {s.Height}":AreaText(s);
            Plan.Text=$"{area}   •   ca. {s.Rate*.0075:F2} GB/min   •   Replay ca. {s.Seconds*s.Rate/8} MB"+space;
        }else Plan.Text="Für die Aufnahme werden FFmpeg und FFprobe benötigt.";
        AudioStatus();
        Ui.Refresh(this);
        RenderHud();
    }
    void RenderHud(){
        if(hud?.IsVisible==true){
            bool running=session!=null,recording=session?.Recording==true,replay=session?.Replay==true;
            hudText.Text="SaarOSS  "+(recording?"● REC "+Clock.Text:"")+(replay?"  ↶ "+Buffer.Text:"")+(!running?"BEREIT":"")+(busy?"  …":DateTime.UtcNow<confirmation?"  ✓ MP4":"");
            if(areaWait!=null)hudText.Text="SaarOSS   Warte auf "+(SmartArea?"Spielbild":WaitWide?"3:1":"Seitenränder")+"   ·   Abbruch Strg + Alt + F9";
            if(session!=null){
                if(webcam!=null)hudText.Text+="  CAM";
                if(autoName!=null)hudText.Text+="  ·  "+autoName;
                if((hudMetrics&32)!=0)hudText.Text+="  "+session.Settings.Size+"  "+(session.Mode=="DirectX"?(session.Settings.Hybrid?"Rust ":"DX ")+session.Live:"GDI");
                hudText.Text+=!session.Settings.SystemSound&&!session.Settings.Mic?"  OHNE TON":session.Peak>32?"  TON ✓":session.Heard?"  TON ·":"  KEIN PEGEL";
            }
            if(running)hudText.Text+="\n"+DetectionStatus(true);
            if(DateTime.UtcNow<shotNotice)hudText.Text+=shotHud;
            var stats=running?meter:previewMeter;
            if(stats!=null&&stats.Values.Select(hudMetrics) is {Length:>0} values)hudText.Text+="\n"+values;
            if(DateTime.UtcNow<starUntil)hudText.Text+="\n"+starText;
            if(session is {Advice.Length:>0})hudText.Text+="\n"+session.Advice;
            if(Ui.English)hudText.Text=hudText.Text.Replace("BEREIT","READY").Replace("OHNE TON","MUTED").Replace("KEIN PEGEL","NO SIGNAL").Replace("  TON ","  AUDIO ").Replace("Clip-Export an","Clip export on").Replace("Clip-Export aus","Clip export off").Replace(" aktiv"," active").Replace("Replay automatisch","Auto replay").Replace("Replay manuell","Manual replay");
            hudText.Foreground=recording?Brushes.LightPink:Brushes.Aquamarine;
        }
    }
    IntPtr HotKey(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled){
        if(msg==0x312&&IsEnabled&&(!closing||cutting!=null)){
            handled=true;
            int id=w.ToInt32();
            if(bindingShot){
                EndBinding();
                if(id!=shotId)ShotStatus("Für Aufnahme, Replay oder Overlay reserviert.",true);
                return IntPtr.Zero;
            }
            if(id!=0&&id==shotId){TakeShot();return IntPtr.Zero;}
            switch(id){
                case 276:if(HighlightBtn.IsEnabled)HighlightClick(this,new());break;
                case 270:if(RecordBtn.IsEnabled){if(cutting!=null)cutting.Cancel();else if(areaWait!=null)areaWait.Cancel();else _=ToggleRecord(true);}break;
                case 271:if(SaveBtn.IsEnabled)SaveClick(this,new());break;
                case 272:ToggleOverlay(this,new());break;
            }
        }
        return IntPtr.Zero;
    }
    void ShowHud(){
        if(hud==null){
            hud=new Window{Topmost=true,ShowInTaskbar=false,ShowActivated=false,Focusable=false,IsHitTestVisible=false,AllowsTransparency=true,Background=Brushes.Transparent,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,SizeToContent=SizeToContent.WidthAndHeight,Content=new Border{Child=hudText,Background=new SolidColorBrush(Color.FromArgb(230,10,19,32)),CornerRadius=new CornerRadius(8),Padding=new Thickness(14,9,14,9)}};
            hud.SizeChanged+=(_,_)=>{if(hudCorner!=1)PositionHud(true);};
            hud.IsVisibleChanged+=(_,_)=>{if(hud.IsVisible!=true)StopPreviewMeter();};
            hud.SourceInitialized+=(_,_)=>{
                var ptr=new WindowInteropHelper(hud).Handle;
                SetWindowLong(ptr,-20,GetWindowLong(ptr,-20)|0x080000A0);
                if(!SetWindowDisplayAffinity(ptr,0x11))Note("Overlay kann in der Aufnahme sichtbar sein.");
            };
        }
        ApplyHudStyle();
        hud.Show();
        UpdatePreviewMeter();
        PositionHud(true);
        Refresh();
    }
    void ToggleOverlay(object sender,RoutedEventArgs e){
        armedOverlay=hud?.IsVisible!=true;
        confirmation=DateTime.MinValue;
        if(armedOverlay)ShowHud();else hud?.Hide();
    }
    void RestoreWindow(){
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        Activate();
    }
    void CheckMonitor(){
        if(!Screen.AllScreens.Any(s=>s.DeviceName==screens[Displays.SelectedIndex].DeviceName&&s.Bounds==screens[Displays.SelectedIndex].Bounds))
            throw new IOException("Monitor geändert. Bitte „Hardware prüfen“ anklicken.");
    }
    async Task<Profile> ReadArea(Profile p){
        CheckMonitor();
        bool wide=WaitWide;
        bool smart=SmartArea;
        var result=await Task.Run(()=>smart?GameArea.Smart(p,default,true):GameArea.Detect(p,wide:wide));
        CheckMonitor();
        return result;
    }
    async void InspectClick(object sender,RoutedEventArgs e)=>await Act(async ()=>{
        if(!Automatic||session!=null)return;
        var source=GetProfile();
        var previous=WindowState;
        bool shown=hud?.IsVisible==true;
        Profile found;
        try{
            hud?.Hide();
            WindowState=WindowState.Minimized;
            await Task.Delay(420);
            found=await ReadArea(source);
        }finally{
            WindowState=previous;Activate();
            if(shown)ShowHud();
        }
        if(WaitWide&&found==source){Note("Noch keine stabilen 3:1-Ränder. Die Aufnahme wartet beim Start bis zu 90 Sekunden.");return;}
        Note(AreaText(Output(found))+(found==source?"  •  Kein sicherer Zuschnitt. Volles Bild bleibt erhalten.":"  •  Erneute Prüfung bei Aufnahmebeginn."));
    });
    async Task Start(bool replay,bool fromGame=false){
        try{
            var exe=fromGame?ForegroundExe():null;
            if(fromGame)UseGame(exe);
            await StartCore(replay,EventInfo.Resolve(visionMode,exe));
        }finally{if(session==null)RestoreGame();}
    }
    async Task StartCore(bool replay,GameVision selected){
        var profile=GetProfile();
        if(webcam!=null&&(!profile.Direct||profile.Pointer||profile.Encoder=="libx264"))throw new IOException("Für die Webcam DirectX und Hardware-Encoder ohne Mauszeiger wählen.");
        CheckMonitor();
        Note(Automatic?"Ermittle den Spielbereich …":"Prüfe das gewählte Aufnahmeformat …");
        if(Minimize.IsChecked==true){WindowState=WindowState.Minimized;await Task.Delay(350);}
        bool failed=false;
        if(Crop.SelectedIndex is 6 or 7 or 8){
            bool smart=SmartArea;
            bool wide=WaitWide;
            using var cancel=new CancellationTokenSource();
            areaWait=cancel;
            bool shown=hud?.IsVisible==true;
            try{
                if(!smart&&armedOverlay)ShowHud();
                if(smart)hud?.Hide();
                Note(smart?"Smart prüft bis zu 45 Sekunden. Danach bei Unsicherheit Vollbild. Abbruch mit Strg + Alt + F9.":wide?"Warte bis zu 90 Sekunden auf 3:1. Abbruch mit Strg + Alt + F9.":"Warte auf Seitenränder. Abbrechen mit Strg + Alt + F9.");Refresh();
                profile=await Task.Run(()=>smart?GameArea.Smart(profile,cancel.Token):GameArea.Detect(profile,true,cancel.Token,wide));
                cancel.Token.ThrowIfCancellationRequested();
            }catch(OperationCanceledException){
                Note("Abgebrochen. Keine Aufnahme gestartet.");RestoreWindow();return;
            }finally{
                areaWait=null;
                if(!shown)hud?.Hide();else if(smart)ShowHud();
                Refresh();
            }
        }else if(Automatic){
            try{profile=await ReadArea(profile);}
            catch(System.ComponentModel.Win32Exception){failed=true;}
            catch(System.Runtime.InteropServices.ExternalException){failed=true;}
        }
        CheckMonitor();
        profile=Output(profile);
        starUntil=default;
        profile=profile with{Vision=selected,SyncAudio=syncAudio};
        var current=new Session(profile,replay){ActiveProfile=autoName};
        try{
            await current.Start();
            session=current;UpdateGain();
            var luid=current.AdapterId;
            if(luid==0&&pc?.GPUs.Count==1)luid=pc.GPUs[0].Luid;
            StopPreviewMeter();
            meter=new LoadMeter(luid);current.Meter=meter;
        }catch{current.Dispose();throw;}
        confirmation=DateTime.MinValue;
        if(armedOverlay)ShowHud();
        Note((visionMode==GameVision.Foreground&&selected==GameVision.Off?"Keine Spielzuordnung. Erkennung aus. ":visionMode!=GameVision.Off&&current.Mode=="GDI"?"Erkennung inaktiv (GDI). ":"")+(failed?"Bereichsprüfung fehlgeschlagen. Vollbild aktiv.  ":Automatic?AreaText(profile)+"  •  ":"")+(current.Fallback!=null?"DirectX nicht verfügbar. GDI aktiv. Bei Ruckeln 75 % oder 30 FPS wählen.":current.HybridError!=null?"GPU direkt nicht verfügbar. C# aktiv. Details unter Bilddiagnose.":replay?"Replay aktiv. Mit Strg + Alt + F10 die letzten Sekunden sichern.":"Aufnahme läuft. Mit Strg + Alt + F9 beenden."));
    }
    void Saved(Film film){
        if(session==null)film=ClipReport.Save(film,null,0);
        lastFilm=film;ShowGrade(film.Report);QueueHighlights(film);
        confirmation=DateTime.UtcNow.AddSeconds(3);latest=film.Path;Note($"MP4 gesichert  •  {film.Duration:F1} s  •  {film.Width} × {film.Height}  •  {film.Codec.ToUpperInvariant()}"+(film.Sound?(session!=null&&!session.Heard?"  •  kein Tonpegel erkannt":"  •  mit Tonspur"):"  •  ohne Ton")+(session==null?"":"  •  "+session.Summary)+(film.ReportError==null?"  •  "+film.Report?.Split('\n')[0]:"  •  Bericht nur im Speicher"));
    }
    async Task Finish(bool interrupted=false){
        var current=session;
        if(current==null)return;
        try{
            await current.Stop();
            if(!interrupted&&current.Replay&&!current.Recording&&current.PendingReplay&&saveDetected)
                Saved(await current.Clip(true));
            else if(current.Recording)Saved(await current.Clip(false));
            else if(interrupted){
                Note("Replay unterbrochen. Der Puffer bleibt für die Wiederherstellung erhalten.");
                return;
            }else Note("Replay ausgeschaltet. Gespeicherte Clips bleiben erhalten.");
            current.Clean();
        }finally{lastReport=CurrentReport;meter?.Dispose();meter=null;session=null;current.Dispose();hud?.Hide();RestoreGame();
            await FlushHighlights();
        }
    }
    async Task Act(Func<Task> action){
        if(busy||closing)return;
        busy=true;Refresh();
        try{await action();}
        catch(NoVideoException e){
            RestoreWindow();Note("Keine Videobilder empfangen. Bitte Bilddiagnose prüfen.");
            MessageBox.Show(this,e.Message,"SaarOSS Game Capture",MessageBoxButton.OK,MessageBoxImage.Warning);
        }
        catch(Exception e){
            RestoreWindow();Note("Fehler. "+e.Message);
            MessageBox.Show(this,e.Message+"\n\nGesicherte MP4-Dateien bleiben erhalten. Bei einem Abbruch kannst du über „Puffer retten“ lesbare Abschnitte sichern.","SaarOSS Game Capture",MessageBoxButton.OK,MessageBoxImage.Warning);
        }finally{busy=false;Refresh();}
    }
    void RecordClick(object sender,RoutedEventArgs e){
        if(cutting!=null){cutting.Cancel();return;}
        if(areaWait!=null){areaWait.Cancel();return;}
        _=ToggleRecord();
    }
    async Task ToggleRecord(bool fromGame=false)=>await Act(async ()=>{
        if(session==null)await Start(false,fromGame);
        else if(!session.Recording){session.EnableRecording();Note("Aufnahme und Replay aktiv.");}
        else if(session.Replay){Note("Sichere die Aufnahme …");Saved(await session.Clip(false));}
        else {Note("Schließe Aufnahme ab …");await Finish();}
    });
    async void ArmClick(object sender,RoutedEventArgs e)=>await Act(async ()=>{
        if(session==null)await Start(true);
        else if(session.Recording){session.ToggleReplay();Note(session.Replay?"Replay zusätzlich aktiv.":"Replay aus. Aufnahme läuft weiter.");}
        else await Finish();
    });
    async void SaveClick(object sender,RoutedEventArgs e)=>await Act(async ()=>{
        if(session?.Replay==true){Note("Sichere Replay …");Saved(await session.Clip(true));session.Acknowledge();}
    });
    async void Tick(object? sender,EventArgs e){
        if(!closing&&hud?.IsVisible==true){
            PositionHud(false);
            if(session==null){
                if(DateTime.UtcNow>=shotNotice)shotNotice=default;
                UpdatePreviewMeter();
                RenderHud();
            }
        }
        if(closing||session==null||session.Stopped)return;
        try{
            session.Tick();Refresh();
            if(!busy&&!closing)await SmartTick(session);
        }
        catch(Exception ex){
            if(busy)return;
            await Act(async ()=>{await Finish(true);RestoreWindow();Note(ex.Message+"  "+notice);});
        }
    }
    async void ClosingWindow(object? sender,System.ComponentModel.CancelEventArgs e){
        if(quit)return;
        if(areaWait!=null){e.Cancel=true;areaWait.Cancel();return;}
        if(closing||busy||takingShot){e.Cancel=true;Note("Bitte kurz warten, der Vorgang läuft noch.");return;}
        if(session==null)return;
        e.Cancel=true;
        if(MessageBox.Show(this,Ui.Pick("Aufnahme abschließen und Programm beenden? Ungesicherte Replay-Sekunden werden verworfen.","Finish recording and exit? Unsaved replay footage will be discarded."),"Game Capture",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        closing=true;busy=true;Refresh();
        try{await Finish();quit=true;_ = Dispatcher.InvokeAsync(Close);}
        catch(Exception ex){closing=busy=false;Refresh();Note("Puffer bleibt erhalten. "+ex.Message);}
    }
    async void HardwareClick(object sender,RoutedEventArgs e){
        await Detect();if(pc==null)return;
        MessageBox.Show(this,pc.SystemInfo+"\n\n"+string.Join("\n",pc.GPUs.Select(g=>$"{g.Name}  ·  {g.VideoRam/1073741824d:F1} GB eigener Grafikspeicher"))+"\n\n"+string.Join("\n",screens.Select(Machine.ScreenLabel))+"\n\n"+pc.Audio+"\n\n"+pc.Report+"\n\nVor dem Start wird auch die gewählte Auflösung geprüft.","Hardware und Encoder");
    }
    async void ToolsClick(object sender,RoutedEventArgs e){
        var pick=new Microsoft.Win32.OpenFolderDialog{Title="Ordner mit ffmpeg.exe und ffprobe.exe für diese Sitzung auswählen"};
        if(pick.ShowDialog(this)!=true)return;
        try{
            Media.Free(pick.FolderName);
            foreach(string exe in new[]{"ffmpeg.exe","ffprobe.exe"})if(!File.Exists(Path.Combine(pick.FolderName,exe)))throw new IOException(exe+" fehlt im ausgewählten Ordner.");
            if(MessageBox.Show(this,"Beide Programme aus diesem Ordner starten? Bitte nur vertrauenswürdige lokale Dateien verwenden.\n\n"+pick.FolderName,"Videowerkzeuge",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            Media.ToolFolder=pick.FolderName;
            await Detect();
        }catch(Exception ex){Note(ex.Message);}
    }
    async void CompareClick(object sender,RoutedEventArgs e)=>await Act(async ()=>{
        if(session!=null)return;
        var profile=Output(WaitWide?BorderSize.ThreeToOne(GetProfile()):GetProfile()) with{Camera=null,Split=false};
        bool compare=sender==CompareOnly;
        Note((compare?"Vergleich":"Auto-Test")+" läuft etwa 15 Sekunden. Nur Testbilder, ohne Bildschirm oder Ton.");
        EngineBench.Score result;
        try{result=await Task.Run(()=>EngineBench.Compare(profile,compare));}
        catch(Exception ex){
            if(!compare)Route.SelectedIndex=0;
            Note(compare?"Vergleich abgebrochen. Auswahl unverändert.":"Auto-Test abgebrochen. C# ist ausgewählt.");
            MessageBox.Show(this,notice+"\n\n"+ex.GetBaseException().Message,"Aufnahmeweg prüfen");return;
        }
        if(compare){
            Note($"Bewegungstest  •  {profile.Size}  •  {profile.Fps} FPS  •  {profile.Rate} Mbit/s  •  Auswahl unverändert");
            MessageBox.Show(this,notice+"\n\n"+result+"\n\n"+result.Difference+"\n\nBeide Wege verarbeiten dieselbe bewegte Testszene, jeweils zweimal. P95 misst die Übergabe an FFmpeg. Nur Rust wartet dabei bereits auf NVENC. Die CPU-Zeit umfasst App und FFmpeg. Die Spielleistung ist damit nicht gemessen.","Vergleich · C# und Rust");
            return;
        }
        Route.SelectedIndex=result.Recommend?1:0;
        Note($"Auto-Test für {profile.Width} × {profile.Height} bei {profile.Fps} FPS  •  {Route.SelectedItem} ausgewählt.");
        MessageBox.Show(this,notice+"\n\n"+result+"\n\nWeniger Verspätungen zählen zuerst. Bei Gleichstand entscheiden Bearbeitungszeit und CPU-Zeit. P95 ist die Zeit, in der 95 % der Testbilder verarbeitet wurden. Der Standardweg gibt Rohbilder an FFmpeg ab. GPU direkt wartet vorher auf NVENC. P95 misst daher verschiedene Arbeitsschritte. Die Datenmenge hängt vom Bildinhalt ab.\n\nNur Testmuster, keine Messung der Spiel-FPS. Die Auswahl gilt bis zur Änderung oder zum Beenden.","Auto-Test · Aufnahmeweg");
    });
    async void SpeedClick(object sender,RoutedEventArgs e)=>await Act(async ()=>{
        var profile=Output(GetProfile());
        Note("Leistungstest mit 360 künstlichen Bildern. Bildschirm und Mikrofon bleiben aus.");
        var speed=await Task.Run(()=>Media.Speed(profile));
        Note($"Testbild mit {profile.Width} × {profile.Height}  •  {speed:F1} Bilder/s  •  Ziel {profile.Fps} FPS  •  ohne Spiel und Bildschirmaufnahme");
        MessageBox.Show(this,notice+"\n\n"+(speed>=profile.Fps?"Das Testbild ließ sich schnell genug kodieren.":"Bitte Bildrate oder Aufnahmebereich reduzieren.")+"\n\nDie Messung umfasst Testbilderzeugung und Kodierung. Sie sagt nichts über die Bildrate des Spiels aus. Bildschirmkopie, Ton und Dateiausgabe kommen bei echten Aufnahmen hinzu.","Leistungstest");
    });
    void LinkClick(object sender,RoutedEventArgs e){
        try{
            var link=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"SaarOSS Game Capture 1.0.0 RC1.lnk");
            if(File.Exists(link))throw new IOException("Die Verknüpfung existiert bereits und bleibt unverändert.");
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true)!)!;
            dynamic shortcut=shell.CreateShortcut(link);
            shortcut.TargetPath=Environment.ProcessPath!;
            shortcut.WorkingDirectory=AppContext.BaseDirectory;shortcut.IconLocation=Environment.ProcessPath!+",0";
            shortcut.Save(); Note("Desktop-Verknüpfung erstellt. Bitte den Programmordner am aktuellen Ort lassen.");
        }catch(Exception ex){Note(ex.Message);}
    }
    void FolderClick(object sender,RoutedEventArgs e){
        var d=new Microsoft.Win32.OpenFolderDialog{Title="Lokalen Aufnahmeordner wählen"};
        if(d.ShowDialog(this)!=true)return;
        try{Media.Free(d.FolderName);folder=d.FolderName;Note("Ordner für diese Sitzung gewählt.");FindLatest();Refresh();}catch(Exception ex){Note(ex.Message);}
    }
    void Explorer(bool select,string? location=null){
        string destination=location??folder;
        try{
            Directory.CreateDirectory(destination);
            var psi=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")){UseShellExecute=false};
            if(select&&File.Exists(latest))psi.ArgumentList.Add("/select,");
            psi.ArgumentList.Add(select&&File.Exists(latest)?latest!:destination);Process.Start(psi)?.Dispose();
        }catch(Exception ex){Note(ex.Message);}
    }
    void OpenClick(object sender,RoutedEventArgs e)=>Explorer(false);
    void ShowClick(object sender,RoutedEventArgs e)=>Explorer(true);
    async void RecoverClick(object sender,RoutedEventArgs e)=>await Act(async ()=>{
        string root=Path.Combine(folder,"SaarOSS-Puffer");
        if(!Directory.Exists(root)||!Directory.EnumerateDirectories(root).Any()){Note("Keine Sitzung zur Wiederherstellung gefunden.");return;}
        var pick=new Microsoft.Win32.OpenFolderDialog{Title="Sitzung mit MKV-Abschnitten auswählen",InitialDirectory=root};
        if(pick.ShowDialog(this)!=true)return;
        if(!string.Equals(Path.GetDirectoryName(pick.FolderName),root,StringComparison.OrdinalIgnoreCase))throw new IOException("Bitte einen Sitzungsordner direkt im SaarOSS-Puffer auswählen.");
        var parts=Session.Parts(pick.FolderName).Where(x=>new FileInfo(x).Length>0).ToArray();
        if(!parts.Any(Session.MayHaveMedia)){Note("Dieser Puffer enthält keine Videobilder. Die Dateien bleiben erhalten.");return;}
        Note("Erstelle eine MP4-Kopie. Originalabschnitte bleiben erhalten.");
        try{Saved(await Session.Export(folder,parts,"Gerettet"));}
        catch when(parts.Length>1){Saved(await Session.Export(folder,parts[..^1],"Gerettet"));Note("Kopie ohne den letzten Abschnitt gesichert. Originale bleiben erhalten.");}
    });
    void AboutClick(object sender,RoutedEventArgs e)=>MessageBox.Show(this,Ui.English?Ui.Help:"SaarOSS Game Capture   •   1.0.0 RC1   •   Windows x64\nHersteller: SaarOSS.de - Michael Nicola\nProgrammiert von: ChatGPT (OpenAI)\nLizenz: GPL-3.0 Open Source\n\n„Highlights“ aktiviert auf Wunsch die lokale Erkennung von Abschusssymbolen in BF6 oder der deutschen Massaker-Anzeige in Diablo IV. Für den Replay-Modus das Spiel direkt auswählen. „Galerie & Schnitt“ öffnet lokale Videos, Szenensuche, Qualitätsprüfung und Leistungskurven. „Vorlagen“ bietet Aufnahmeprofile. „Webcam & Ton“ gilt für kommende Aufnahmen und Replays. Die Kamera bleibt beim Programmstart aus.\n\n„Smart“ wartet auf ein sichtbares Bild und prüft auch feine Randdetails. „Automatik …“ verknüpft ein Profil mit dem Spiel im Vordergrund für den Start per Tastenkürzel. Ein laufendes Replay behält sein Profil.\n\nÜber „Speichern …“ legst du ein lokales Spielprofil an. Wähle es in der Liste und klicke auf „Laden“. „Empfehlung“ prüft den Encoder mit Testbildern. „Overlay & Logo“ legt Position und Darstellung fest.\n\n„GPU direkt“ übergibt mit Rust die fertige DirectX-Textur an HEVC NVENC. „Vergleich“ testet beide Wege mit einer bewegten Szene und lässt die Auswahl unverändert. „Auto-Test“ vergleicht beide Wege mit Testbildern und wählt einen aus. Zurück über „C# · Standard“.\n\n„Replay-Bild“ öffnet die letzten bis zu 30 abgeschlossenen Sekunden des aktiven Replays oder eine vorhandene MP4. „Bilddiagnose“ zeigt die DirectX-Messwerte.\n\nScreenshot als PNG im Unterordner „Screenshots“. Standard F10. Über „Taste ändern“ neu belegen oder mit der Rücktaste deaktivieren. Die Taste gilt systemweit, auch ohne Video. Sichtbare Fenster werden mit erfasst.\n\nStrg + Alt + F8     Highlight setzen. Zeitmarken findest du unter „Bericht“ und „Replay-Bild“.\nStrg + Alt + F9     Aufnahme starten oder stoppen\nStrg + Alt + F10   Aktiviertes Replay sichern\nStrg + Alt + F11   Status-Overlay ein- oder ausblenden\n\nCPU, GPU und VRAM sind auch ohne Aufnahme sichtbar. Die Liste neben „Overlay“ verschiebt nur die Anzeige. Falls ein Spiel die Anzeige verdeckt, wähle den randlosen Fenstermodus oder einen zweiten Monitor.\n\n„3:1 · Auf Spielbereich warten“ wartet bei sehr breiten Monitoren bis zu 90 Sekunden auf passende Seitenränder. Der Videostart erfolgt erst danach.\n\nDie Automatik prüft beim Start auch die Ecken. Auf 32:9 bleibt bei einem schmalen Intro der ganze Bildschirm erhalten. Für einen Start ohne Intro „3:1 · Auf Spielbereich warten“ wählen. Bei Unsicherheit bleibt der volle Monitor im Bild. Die Größe bleibt bis zum Ende von Aufnahme und Replay fest.\n\nBei Verlust der DirectX-Bildquelle versucht das Programm bis zu sechs Sekunden lang, denselben Monitor wieder zu verbinden. Währenddessen kann das Bild kurz stehen bleiben.\n\nFPS zählt ausgegebene Bilder, neu/s die DirectX-Aktualisierungen. Wdh zählt Wiederholungen im Messintervall. CPU und GPU zeigen die Systemlast und die GPU-Auslastung, VRAM den belegten dedizierten Speicher. Ein Strich steht für fehlende Messwerte. GDI ist der Kompatibilitätsmodus. Systemton ist mit +4 dB voreingestellt. Der Regler ändert nur den Systemton in der Aufnahme. 0 dB stellt den Originalpegel wieder her. Jede neue Aufnahme enthält ein dezentes Wasserzeichen.\n\nIm Spiel den randlosen Fenstermodus verwenden. Erfasst wird der gesamte ausgewählte Bildschirmbereich. Systemton umfasst auch andere Anwendungen. Keine automatische Übertragung. Die Video-Dateien lassen sich in jedem kompatiblen Editor öffnen.\n\nDie Videowerkzeuge ffmpeg.exe und ffprobe.exe gehören in den Unterordner Werkzeuge. Weitere Hinweise in Liesmich.txt.",Ui.T("Info und Hilfe"));
}
