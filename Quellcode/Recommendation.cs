using System.Windows;
using System.Windows.Controls;
namespace Game;
partial class Main {
    internal static int SuggestedFps(double speed,int hz,int requested){
        int limit=hz>1?Math.Min(hz+1,requested):requested;
        return FrameRates.LastOrDefault(f=>f<=limit&&f*1.20<=speed);
    }
    internal static int SuggestedRate(int width,int height,int fps,string key){
        double need=(double)width*height*fps*(key.StartsWith("h264")||key=="libx264"?.125:.09)/1e6;
        return new[]{8,15,25,40,60,90}.FirstOrDefault(n=>n>=need,90);
    }
    async void SuggestClick(object sender,RoutedEventArgs e)=>await Act(Recommend);
    async Task Recommend(){
        if(session!=null||pc==null)return;
        var monitor=screens[Displays.SelectedIndex];
        int hz=Machine.Hz(monitor.DeviceName);
        var source=WaitWide?BorderSize.ThreeToOne(GetProfile()):GetProfile();
        var gpu=pc.Attached(monitor.DeviceName);
        var failures=new List<string>();
        bool alreadySmall=Reduce.IsChecked==true;
        foreach(bool small in alreadySmall?new[]{true}:new[]{false,true}){
            var area=small?source.Reduced():source;
            foreach(var codec in pc.Ranked(monitor.DeviceName,area.Width,area.Width>=2560)){
                int goal=FrameRates.LastOrDefault(f=>f<=area.Fps&&(hz<=1||f<=hz+1),30);
                if(codec.Key=="av1_direct"&&(!area.Direct||area.Pointer))continue;
                var p=area with{Camera=null,Encoder=codec.Key,Fps=goal,Hybrid=false,Rate=SuggestedRate(area.Width,area.Height,goal,codec.Key)};
                Note($"Prüfe {codec.Label}  ·  {p.Size} mit Testbildern. Bildschirm und Mikrofon bleiben aus.");
                double speed;
                try{speed=await Task.Run(()=>Media.Speed(p,240));}
                catch(Exception ex){failures.Add(codec.Label+"  ·  "+ex.Message.Split('\n')[0]);continue;}
                int fps=SuggestedFps(speed,hz,goal);
                if(fps==0){failures.Add($"{codec.Label}  ·  {p.Size}  ·  {speed:F1} Bilder/s");continue;}
                p=p with{Fps=fps,Rate=SuggestedRate(p.Width,p.Height,fps,p.Encoder)};
                try{await Task.Run(()=>Media.Check(p));}
                catch(Exception ex){failures.Add(codec.Label+"  ·  "+ex.Message.Split('\n')[0]);continue;}
                bool hybrid=false;
                string route="C# · Standard";
                if(p.NativeAv1){hybrid=true;route="Rust · AV1 direkt";}
                else if(p.CanHybrid&&gpu?.Vendor==0x10de){
                    Note("Vergleiche Rust und C# mit bewegten Testbildern …");
                    try{
                        var score=await Task.Run(()=>EngineBench.Compare(p,true));
                        hybrid=score.Recommend;
                        route=(hybrid?"Rust · GPU direkt":"C# · Standard")+$"   •   Verspätet  ·  C# {score.Standard.Late} / Rust {score.Gpu.Late}";
                    }catch{route="C# · Standard   •   Vergleich nicht verfügbar";}
                }
                CheckMonitor();
                var body=new StackPanel();
                body.Children.Add(LabelText((gpu?.Name??"Monitoradapter nicht eindeutig")+(hz>1?$"   •   {hz} Hz":"")));
                body.Children.Add(new TextBlock{Text=$"{p.Width} × {p.Height}   ·   {fps} FPS   ·   {p.Rate} Mbit/s",FontSize=19,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,14,0,8)});
                body.Children.Add(LabelText(codec.Label+"\n"+route+"\n"+(small?"75 % Auflösung":"Volle Auflösung")+"   •   Bildbereich bleibt erhalten"));
                body.Children.Add(LabelText($"\nDer Encoder verarbeitete {speed:F1} Testbilder/s. Für die Empfehlung rechnen wir mit 20 % Reserve und höchstens der gewählten Bildrate. Das Spiel kann zusätzliche Leistung benötigen."));
                if(!p.Direct||p.Pointer||p.Encoder=="libx264")body.Children.Add(LabelText("\nGDI ist aktiv. Die zusätzliche Bildschirmkopie ist im Test nicht enthalten."));
                if(Automatic)body.Children.Add(LabelText("\nDie tatsächliche Bildbreite wird erst beim Start ermittelt."));
                Note("Test beendet. Bisherige Einstellungen bleiben bis zur Übernahme erhalten.");
                Dialog("Empfehlung für diesen Bildschirm",body,"Übernehmen",()=>{
                    Encoders.SelectedItem=codec;Fps.SelectedIndex=Array.IndexOf(FrameRates,fps);
                    Rate.SelectedIndex=Array.IndexOf(rates,p.Rate);Reduce.IsChecked=small;
                    Route.SelectedIndex=hybrid?1:0;Refresh();
                    Note($"Empfehlung übernommen  ·  {codec.Label}  ·  {fps} FPS  ·  {p.Rate} Mbit/s");
                });
                return;
            }
        }
        Note("Keine Empfehlung mit ausreichender Reserve. Einstellungen unverändert.");
        if(!preview)MessageBox.Show(this,notice+"\n\n"+string.Join("\n",failures.Take(8)),"Leistungstest");
    }
}

