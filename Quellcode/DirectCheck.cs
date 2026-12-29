namespace Game;
static class DirectCheck {
    public static async Task<int> Fallback(string dir){
        Directory.CreateDirectory(dir);
        string file=Path.Combine(dir,"Ersatz-"+Guid.NewGuid().ToString("N")[..8]+".txt");
        try{
            var p=new Profile(dir,0,0,1280,720,30,3,"hevc_nvenc",8,false,false,false,Pattern:true,Hybrid:true);
            using var session=new Session(p,false);
            await session.Start();
            if(session.Settings.Hybrid||session.HybridError==null)throw new IOException("Dieser Test benötigt eine separate Kopie ohne passende DLL.");
            await Task.Delay(2500);session.Tick();await session.Stop();
            var film=await session.Clip(false);
            if(film.Duration<1||film.Codec!="hevc")throw new IOException("Ersatzaufnahme ungültig");
            File.WriteAllText(file,"OK\n"+film+"\n"+session.Diagnostics);session.Clean();return 0;
        }catch(Exception e){File.AppendAllText(file,e.ToString());return 1;}
    }
    public static int Bench(string dir){
        Directory.CreateDirectory(dir);
        string file=Path.Combine(dir,"Vergleich-"+Guid.NewGuid().ToString("N")[..8]+".txt");
        try{
            foreach(int w in new[]{4320,5120}){
                var p=new Profile(dir,0,0,w,1440,60,30,"hevc_nvenc",40,false,false,false);
                var r=EngineBench.Compare(p,true);
                File.AppendAllText(file,p.Input+"\n"+r+"\n"+r.Difference+"\n\n");
                if(r.Standard.Bytes!=w*1440*1.5||r.Gpu.Bytes<=0||r.Gpu.Bytes>=r.Standard.Bytes)throw new IOException("Übertragungsmenge");
            }
            return 0;
        }catch(Exception e){File.AppendAllText(file,e.ToString());return 1;}
    }
    public static async Task<int> Run(string dir){
        Directory.CreateDirectory(dir);
        void Log(object value)=>File.AppendAllText(Path.Combine(dir,"GPU.txt"),value+"\r\n");
        try{
            var repeatProfile=new Profile(dir,0,0,640,360,60,3,"hevc_nvenc",8,false,false,false,Pattern:true,Hybrid:true);
            using(var g=new DesktopGpu(repeatProfile)){
                var stats=new FrameStats();
                g.Pattern(0);g.ConvertFrame();g.Write(null,stats);
                g.Write(null,stats,false);
                g.Pattern(1);g.ConvertFrame();g.Write(null,stats);
                if(stats.Total!=3||stats.Reused!=1||stats.Similar!=0)throw new IOException("GPU-Wiederholung");
                Log("GPU-Wiederholung und Folgebild OK");
            }
            foreach(int w in new[]{4320,5120,3240,1920}){
                bool sound=w!=5120;
                var profile=new Profile(dir,0,0,w==3240?4320:w,w==1920?1080:1440,w==1920?30:w==3240?40:60,3,"hevc_nvenc",40,false,false,false,TestSound:sound,Pattern:true,Hybrid:true);
                if(w==3240)profile=profile.Reduced();
                using var session=new Session(profile,true);
                await session.Start();
                if(!session.Settings.Hybrid)throw new IOException(session.HybridError??"Kein Rust");
                try{
                    var t=Stopwatch.StartNew();
                    while(t.ElapsedMilliseconds<4400){await Task.Delay(150);session.Tick();}
                    if(w==4320){
                        var replay=await session.Clip(true);
                        Log(replay);
                        var view=await FrameFile.Open(replay.Path);
                        if(view.Count!=180)throw new IOException("Replaydauer");
                        await view.Save(dir,30,CancellationToken.None);
                        session.EnableRecording();
                        await Task.Delay(2200);session.Tick();
                    }
                    await session.Stop();
                    var film=await session.Clip(w!=4320);
                    Log(film);Log(session.Diagnostics);
                    var frames=await FrameFile.Open(film.Path);
                    if(frames.Fps!=profile.Fps||frames.Count<profile.Fps||film.Codec!="hevc"||session.SimilarCount!=0)throw new IOException("Bildprüfung");
                    await Media.Run(Media.Build("ffmpeg",dir,"-nostdin","-v","error","-xerror","-i",film.Path,"-f","null","-"),30000);
                    if(w==4320)Log(await Session.Export(dir,Session.Parts(session.Dir),"Rettung"));
                    session.Clean();
                }catch{Log(session.Problem());throw;}
            }
            Log("OK");return 0;
        }catch(Exception e){Log(e);return 1;}
    }
}
