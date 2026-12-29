namespace Game;
static class Check {
    public static async Task Run(string root){
        Directory.CreateDirectory(root);
        void Report(object a)=>File.AppendAllText(Path.Combine(root,"Test.txt"),a+"\r\n");
        FrameStats.Verify();Report("Bildtakt, Zeitbudget und Wiederholungen OK");
        GameArea.Verify();Report("Automatik, Ränder, 3:1, negative Koordinaten und Ladebild OK");
        SystemGain.Verify();Report("Systemton 0/+4/+12 dB, Stereo, Mikrofon und Pegelwechsel OK");
        var machine=await Machine.Detect(root);Report(machine.SystemInfo);Report(machine.Report);foreach(var g in machine.GPUs)Report(g);
        using(var meter=new LoadMeter(machine.GPUs.FirstOrDefault()?.Luid??0)){
            await Task.Delay(3200);Report(meter.Text);
            if(!meter.Text.Contains("CPU ")||meter.Text.Contains("…"))throw new IOException("Lastanzeige");
        }
        var profile=new Profile(root,0,0,640,360,30,3,"h264_nvenc",4,false,false,false,true,true);
        using var session=new Session(profile.Reduced(),true);
        try{
            await session.Start();
            async Task Wait(int ms){
                var clock=Stopwatch.StartNew();
                while(clock.ElapsedMilliseconds<ms){await Task.Delay(120);session.Tick();}
            }
            await Wait(5600);
            Report($"Puffer {session.Buffered}, Dateien {Session.Parts(session.Dir).Length}");
            if(session.Buffered!=3||Session.Parts(session.Dir).Length>5)throw new Exception("Ringpuffer");
            var frozen=await session.SnapshotReplay();
            try{
                var frames=await FrameFile.Open(frozen);
                if(frames.Count!=90||frames.Fps!=30||frames.Width!=480)throw new IOException("Replay-Index");
                var first=await frames.Read(0,true,CancellationToken.None);
                var last=await frames.Read(89,true,CancellationToken.None);
                if(first.SequenceEqual(last))throw new IOException("Unterschiedliche Replay-Bilder erwartet");
                var shot=await frames.Save(root,45,CancellationToken.None);
                using var png=new System.Drawing.Bitmap(shot);
                if(png.Width!=480||png.Height!=270)throw new IOException("Bildgröße");
            }finally{FrameFile.RemovePreview(frozen);}
            if(File.Exists(frozen))throw new IOException("Temporäre Datei");
            Report("Aktives Replay, Vorschau, PNG und Aufräumen OK");
            session.EnableRecording();
            await Wait(1300);
            var replay=await session.Clip(true);
            Report(replay);
            if(Math.Abs(replay.Duration-3)>.2)throw new Exception("Replaydauer");
            await Wait(1300);
            var film=await session.Clip(false);
            Report(film);
            if(film.Duration<3||!session.Replay||session.Recording)throw new Exception("Gleichzeitige Aufnahme");
            await session.Stop();
            Report(await Session.Export(root,Session.Parts(session.Dir),"Rettung"));
            session.Clean();
            if(Directory.Exists(session.Dir))throw new Exception("Bereinigung");
            using var second=new Session(profile with{Test=false,Pattern=true,TestSound=true,GainDb=0,Encoder="hevc_nvenc",Fps=60,Width=4320,Height=1440,Rate=45},false);
            Report("Testbild/s: "+await Media.Speed(second.Settings));
            await second.Start();
            for(int i=0;i<60;i++){await Task.Delay(250);second.Tick();}
            second.Tick();
            await second.Stop();
            var wide=await second.Clip(false);Report(wide);Report(second.Diagnostics);
            if(second.SimilarCount!=0||second.ReusedCount!=0)throw new IOException("Musterbewegung");
            var view=await FrameFile.Open(wide.Path);
            await view.Read(1,true,CancellationToken.None);
            await view.Save(root,60,CancellationToken.None);
            second.Clean();
            var small=second.Settings.Reduced();
            if(small.Size!="3240x1080"||small.SourceWidth!=4320)throw new IOException("Skalierung");
            using(var scaled=new Session(small,false)){
                await scaled.Start();
                await Task.Delay(4200);
                scaled.Tick();await scaled.Stop();
                Report(await scaled.Clip(false));scaled.Clean();
            }
            using var longRun=new Session(profile with{Test=false,Pattern=true,Fps=40,Seconds=30, Rate=3},true);
            await longRun.Start();
            var clock=Stopwatch.StartNew();
            while(clock.Elapsed.TotalSeconds<34){await Task.Delay(250);longRun.Tick();}
            var fullReplay=await longRun.Clip(true);
            Report(fullReplay);
            if(Math.Abs(fullReplay.Duration-30)>.2||Session.Parts(longRun.Dir).Length>33)throw new Exception("30 Sekunden Replay");
            await longRun.Stop();longRun.Clean();
            using var silent=new Session(profile with{Test=false,Pattern=true,TestSound=false,Fps=60},false);
            await silent.Start();await Task.Delay(2300);silent.Tick();await silent.Stop();
            var muted=await silent.Clip(false);Report(muted);silent.Clean();
            if(muted.Sound)throw new IOException("Unerwartete Tonspur.");
            Report("OK");
        }catch(Exception e){Report(e);Report(session.Problem());throw;}
    }
}
