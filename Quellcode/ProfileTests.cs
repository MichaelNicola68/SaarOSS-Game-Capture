namespace Game;
partial class Main {
    void VerifyProfileUI(){
        var original=SnapshotGame("Vorher");
        var test=original with{Name="Spiel · Test",Fps=120,Rate=60,Seconds=60,Gain=7,
            Opacity=63,Metrics=21,HudSize=17,HudCorner=6,HudX=640,HudY=420,Inset=12,Mark=1,Reduce=true,Microphone=false};
        LoadGame(test);
        if(SnapshotGame(test.Name)!=test)throw new IOException("Spielprofil nicht vollständig geladen.");
        try{LoadGame(test with{Encoder="unbekannt"});throw new InvalidOperationException("Falscher Encoder angenommen.");}
        catch(IOException){}
        if(SnapshotGame(test.Name)!=test)throw new IOException("Profil bei Fehler verändert.");
        LoadGame(original);
        if(SnapshotGame(original.Name)!=original)throw new IOException("Profil nicht wiederhergestellt.");
        var entries=Games.ItemsSource;
        Games.ItemsSource=new object[]{"Test",test with{Microphone=true,Crop=8}};
        links=[new GameLink("test.exe",test.Name)];
        UseGame("TEST.EXE");
        if(Crop.SelectedIndex!=8||!SmartArea||Mic.IsChecked==true||hudOpacity!=63||hudMetrics!=21)throw new IOException("Automatisches Profil");
        RestoreGame();
        if(SnapshotGame("Vorher")!=original)throw new IOException("Automatik nicht zurückgesetzt");
        AutoClick(this,new());
        links=[];Games.ItemsSource=entries;Games.SelectedIndex=0;
        LookClick(this,new());
        StoreClick(this,new());
    }
    public static async Task<int> TestWide(string dir){
        Directory.CreateDirectory(dir);
        string file=Path.Combine(dir,"Breitbild-"+Guid.NewGuid().ToString("N")[..8]+".txt");
        void Log(string value)=>File.AppendAllText(file,value+Environment.NewLine);
        bool failed=false;
        foreach(int fps in new[]{60,90,120}){
            try{
                var test=new Profile(dir,0,0,5120,1440,fps,2,"hevc_nvenc",SuggestedRate(5120,1440,fps,"hevc_nvenc"),
                    false,false,false,TestSound:true,Pattern:true,Motion:true,Hybrid:true,MarkCorner:1);
                using var session=new Session(test,false);
                await session.Start();
                if(!session.Settings.Hybrid)throw new IOException(session.HybridError??"Rust nicht verfügbar.");
                var time=Stopwatch.StartNew();
                while(time.ElapsedMilliseconds<5100){await Task.Delay(140);session.Tick();}
                await session.Stop();
                var film=await session.Clip(false);
                var view=await FrameFile.Open(film.Path);
                Log(session.Diagnostics);
                Log($"MP4 · {view.Count} Bilder · {film.Duration:F3} s · {test.Rate} Mbit/s");
                if(view.Fps!=fps||view.Width!=test.Width||view.Height!=test.Height||!film.Sound||view.Count<fps*3)
                    throw new IOException("Format oder Dauer der Testaufnahme.");
                await Media.Run(Media.Build("ffmpeg",dir,"-nostdin","-v","error","-xerror","-i",film.Path,"-f","null","-"),60000);
                session.Clean();Log("Dekodierung OK");
            }catch(Exception e){failed=true;Log($"{fps} FPS · "+e.Message);}
        }
        return failed?1:0;
    }
    public static async Task<int> TestProfiles(string dir){
        Directory.CreateDirectory(dir);
        string file=Path.Combine(dir,"Profile-"+Guid.NewGuid().ToString("N")[..8]+".txt");
        void Log(string value)=>File.AppendAllText(file,value+Environment.NewLine);
        void Must(bool ok,string field){if(!ok)throw new IOException(field);}
        try{
            var saved=new SavedGame(1,"Test / Name äöü","Probe",4,90,"hevc_nvenc",40,30,true,false,false,true,true,true,false,4,null,2,16,24,1);
            var path=saved.WriteNew(dir);
            Must(SavedGame.Read(path)==saved&&Path.GetDirectoryName(path)==dir,"Spielprofil speichern");
            try{(saved with{Fps=0}).Validate();throw new InvalidOperationException("Ungültiges Profil erlaubt");}catch(IOException){}
            Log("Lokales Profil, Sonderzeichen, Validierung und erneutes Lesen OK");
            var amd=new Adapter("AMD",0x1002,0,1){Displays=["A"]};
            var intel=new Adapter("Intel",0x8086,0,2){Displays=["I"]};
            var machine=new Machine([amd,intel],"","",[new("h264_amf",""),new("hevc_qsv",""),new("hevc_amf",""),new("h264_qsv","")],"");
            Must(machine.Ranked("I",1920).First().Key=="h264_qsv"&&machine.Ranked("A",5120).First().Key=="hevc_amf","Adapterzuordnung");
            Must(SuggestedFps(160,240,120)==120&&SuggestedFps(110,240,120)==90&&SuggestedFps(150,60,120)==60&&SuggestedFps(28,60,60)==0,"Bildratenreserve");
            Log("Simulierte AMD- und Intel-Monitorzuordnung und Leistungsreserve OK");
            var p=new Profile(dir,0,0,1920,1080,60,2,"hevc_nvenc",25,false,false,false,TestSound:true,Pattern:true,Hybrid:true);
            foreach(int corner in Enumerable.Range(0,6)){
                var ink=new Mark(p with{MarkCorner=corner});
                Must(ink.X>=0&&ink.Y>=0&&ink.X+ink.Width<=p.Width&&ink.Y+ink.Height<=p.Height,"Wasserzeichen");
                var (x,y)=Anchor(new(-5120,-1440,5120,1440),960,85,corner,22);
                Must(x>=-5120&&x+960<=0&&y>=-1440&&y+85<=0,"Overlay");
            }
            Must(Anchor(new(-5120,0,5120,1440),960,80,6,0,500,500)==(-3040,680),"Frei verschieben");
            Log("Sechs Positionen, freie Platzierung und negative Bildschirmkoordinaten OK");
            foreach(int fps in FrameRates){
                using var sound=new Sound(false,false,true,4);
                var mux=new LiveMux(Stream.Null,p with{Fps=fps},sound);
                var packet=new byte[8192];
                for(int i=0;i<fps*10;i++)mux.WritePacket(packet,17);
                Must(mux.SamplePairs==480000&&mux.Writes==fps*10,"PCM-Takt "+fps);
            }
            Log("Alle fünf Bildraten, je 480000 Stereo-Samplepaare in 10 s und ein Schreibaufruf pro Bild OK");
            foreach(var (rate,rust,corner) in new[]{(90,true,1),(120,true,3),(90,false,4),(120,false,2)}){
                var test=p with{Fps=rate,MarkCorner=corner,Hybrid=rust};
                using var session=new Session(test,true);
                await session.Start();
                Must(session.Settings.Hybrid==rust,session.HybridError??"Aufnahmeweg");
                var watch=Stopwatch.StartNew();
                while(watch.ElapsedMilliseconds<3350){await Task.Delay(110);session.Tick();}
                var replay=await session.Clip(true);
                var view=await FrameFile.Open(replay.Path);
                Must(view.Fps==rate&&view.Count==rate*2&&replay.Sound,"Replay "+view);
                await session.Stop();
                var film=await Session.Export(dir,Session.Parts(session.Dir),"Test-"+rate+"-"+(rust?"Rust":"Standard"));
                var frame=await FrameFile.Open(film.Path);
                Log($"{rate} FPS · {(rust?"Rust":"Standard")} · Replay {view.Count} Bilder · Rettung {frame.Count} Bilder · {film.Duration:F3} s · {Places[corner]}");
                Must(frame.Count>rate*2&&frame.Fps==rate&&film.Sound&&film.Codec=="hevc","Pufferrettung "+frame);
                await Media.Run(Media.Build("ffmpeg",dir,"-nostdin","-v","error","-xerror","-i",film.Path,"-f","null","-"),30000);
                session.Clean();
            }
            Log("OK");return 0;
        }catch(Exception e){Log(e.ToString());return 1;}
    }
}

