using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Game;
partial class Main {
    CameraConfig? webcam;
    bool splitTracks;
    bool syncAudio=true;
    static CheckBox Option(string label,bool value)=>new(){Content=label,IsChecked=value,Foreground=Brushes.White,Margin=new Thickness(0,6,0,9)};
    static ComboBox Choices(string[] names,int index=0)=>new(){ItemsSource=names.Select(Ui.T).ToArray(),SelectedIndex=index,Margin=new Thickness(0,5,0,12)};
    async void CreatorClick(object sender,RoutedEventArgs e)=>await Act(async ()=>{
        var body=new StackPanel();
        var split=Option("Systemton und Mikrofon als eigene Spuren speichern",splitTracks);
        body.Children.Add(split);
        body.Children.Add(LabelText("Dafür beide Quellen im Hauptfenster aktivieren. Spur 1 enthält den Systemton, Spur 2 das Mikrofon. Übliche Player spielen eine Spur ab. Ohne Haken bleibt der bisherige Mix."));
        var align=Option("Ton am Bildtakt ausrichten (DirectX)",syncAudio);
        body.Children.Add(align);
        body.Children.Add(LabelText("Ordnet Systemton und Mikrofon nach dem Aufnahmezeitpunkt ein. Bei Problemen für einen Vergleich ausschalten. Gilt bis zum Programmende."));
        body.Children.Add(LabelText("\nWebcam   ·   DirectX ohne Mauszeiger"));
        string[] names=[];
        try{if(!preview)names=await Task.Run(CameraFeed.Devices);}catch{}
        var input=Choices(["Aus",..names],Array.IndexOf(names,webcam?.Name??"")+1);
        body.Children.Add(input);
        body.Children.Add(LabelText(names.Length==0?"Keine Webcam gefunden. Anschluss und DirectShow-Unterstützung prüfen.":"Eine gewählte Kamera erscheint bei der nächsten Aufnahme und im Replay, auch beim Start per Taste. Sie bleibt bis zum Ausschalten oder Programmende ausgewählt."));
        var canvas=new Canvas{Background=Field(),Height=130,Margin=new Thickness(0,12,0,10),ClipToBounds=true};
        var badge=new Border{Background=(Brush)FindResource("mint"),CornerRadius=new CornerRadius(4),
            Child=new TextBlock{Text="CAM",Foreground=Field(),FontWeight=FontWeights.Bold,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center}};
        canvas.Children.Add(badge);body.Children.Add(canvas);
        Slider Scale(string title,int val,int max){
            title=Ui.T(title);var txt=LabelText(title+"   ·   "+val+" %");
            var slider=new Slider{Minimum=10,Maximum=max,TickFrequency=1,IsSnapToTickEnabled=true,Value=val,Margin=new Thickness(0,4,0,10)};
            slider.ValueChanged+=(_,_)=>txt.Text=title+"   ·   "+(int)slider.Value+" %";
            body.Children.Add(txt);body.Children.Add(slider);
            return slider;
        }
        int x=webcam?.X??2,y=webcam?.Y??96;
        var size=Scale("Breite",webcam?.Size??18,45);
        var alpha=Scale("Deckkraft",webcam?.Alpha??95,100);
        var source=Output(GetProfile());
        var message=LabelText("");
        body.Children.Add(message);
        void Draw(){
            if(canvas.ActualWidth<=1)return;
            var cfg=new CameraConfig("Vorschau",x,y,(int)size.Value,(int)alpha.Value);
            var (cx,cy,w,h)=cfg.Box(source);
            badge.Width=canvas.ActualWidth*w/source.Width;badge.Height=canvas.Height*h/source.Height;
            badge.Opacity=cfg.Alpha/100d;
            Canvas.SetLeft(badge,canvas.ActualWidth*cx/source.Width);Canvas.SetTop(badge,canvas.Height*cy/source.Height);
            message.Text=Ui.English?$"Drag camera   ·   X {x} %   Y {y} %   ·   up to {w} × {h} px\nThe camera starts with capture. The watermark stays in front.":$"CAM verschieben   ·   X {x} %   Y {y} %   ·   bis {w} × {h} px\nDie Vorschau zeigt die Position. Die Kamera startet erst mit der Aufnahme. Das Wasserzeichen bleibt im Vordergrund.";
        }
        void Drag(System.Windows.Input.MouseEventArgs m){
            var pt=m.GetPosition(canvas);
            x=(int)Math.Clamp(100*(pt.X-badge.Width/2)/Math.Max(1,canvas.ActualWidth-badge.Width),0,100);
            y=(int)Math.Clamp(100*(pt.Y-badge.Height/2)/Math.Max(1,canvas.Height-badge.Height),0,100);
            Draw();
        }
        canvas.SizeChanged+=(_,_)=>Draw();
        canvas.MouseLeftButtonDown+=(_,m)=>{canvas.CaptureMouse();Drag(m);};
        canvas.MouseMove+=(_,m)=>{if(canvas.IsMouseCaptured)Drag(m);};
        canvas.MouseLeftButtonUp+=(_,_)=>canvas.ReleaseMouseCapture();
        size.ValueChanged+=(_,_)=>Draw();alpha.ValueChanged+=(_,_)=>Draw();
        Dialog("Webcam & Ton",body,"Übernehmen",()=>{
            webcam=input.SelectedIndex>0?new(names[input.SelectedIndex-1],x,y,(int)size.Value,(int)alpha.Value):null;
            splitTracks=split.IsChecked==true;syncAudio=align.IsChecked==true;
            Note(webcam==null?"Webcam aus. Toneinstellungen übernommen.":"Webcam für Aufnahme und Replay aktiviert. "+webcam.Name);
        });
    });
    internal static (int Fps,int Rate,bool Reduce) Preset(int index,int width)=>index switch{
        0=>(60,width>3200?40:25,false),
        1=>(60,width>3200?60:40,false),
        2=>(30,width>3200?25:15,true),
        _=>throw new ArgumentOutOfRangeException(nameof(index))
    };
    void PresetClick(object sender,RoutedEventArgs e){
        var body=new StackPanel();
        var type=Choices(["Gaming   ·   Ausgewogen","YouTube   ·   Hohe Bildqualität","Streaming   ·   Lokale Begleitaufnahme"]);
        var summary=LabelText("");
        var source=GetProfile();
        void RefreshPlan(){
            var (fps,rate,reduce)=Preset(type.SelectedIndex,source.Width);
            var p=reduce?source.Reduced():source;
            summary.Text=$"{fps} FPS   ·   {rate} Mbit/s   ·   {(reduce?"75 %":"100 %")}\n{Ui.Pick("Bis","Up to")} {p.Width} × {p.Height} px\n\n"+Ui.T(type.SelectedIndex switch{
                0=>"Für flüssige Spielszenen und moderaten Speicherbedarf.",
                1=>"Mehr Daten für feine Strukturen und schnelle Bewegungen beim späteren Schnitt.",
                _=>"Entlastet die Aufnahme während eines externen Livestreams. Speichert lokal, startet keinen Stream."});
        }
        type.SelectionChanged+=(_,_)=>RefreshPlan();RefreshPlan();
        body.Children.Add(type);body.Children.Add(summary);
        body.Children.Add(LabelText("\nBildbereich, Encoder, Kamera und Ton bleiben erhalten. Zur dauerhaften Nutzung anschließend als Spielprofil speichern."));
        Dialog("Aufnahmevorlagen",body,"Übernehmen",()=>{
            var (fps,rate,reduce)=Preset(type.SelectedIndex,source.Width);
            Fps.SelectedIndex=Array.IndexOf(FrameRates,fps);Rate.SelectedIndex=Array.IndexOf(rates,rate);
            Reduce.IsChecked=reduce;Refresh();Note("Vorlage übernommen   ·   "+type.SelectedItem);
        });
    }
}
