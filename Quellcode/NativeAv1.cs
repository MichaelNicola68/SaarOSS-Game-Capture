namespace Game;
static class NativeAv1 {
    public static async Task<double> Test(Profile profile,int count){
        var s=profile with{Camera=null,Pattern=true,Motion=true,Hybrid=true,Split=false,SystemSound=false,Mic=false,TestSound=false};
        string path=Path.Combine(Path.GetTempPath(),"SaarOSS-AV1-"+Guid.NewGuid().ToString("N"));
        var timer=new Stopwatch();
        try{
            await Task.Run(()=>{
                using var gpu=new DesktopGpu(s);
                using var sink=new FileStream(path+".avi",FileMode.CreateNew,FileAccess.Write);
                var mux=new LiveMux(sink,s,null);
                timer.Start();
                for(int n=0;n<count;n++){gpu.Pattern(n);gpu.ConvertFrame();gpu.Write(mux);}
                timer.Stop();
            });
            await Media.Run(Media.Build("ffmpeg",AppContext.BaseDirectory,"-v","error","-nostdin","-n","-i",path+".avi","-c","copy",path+".mp4"));
            var f=await Media.Probe(path+".mp4");
            if(f.Width!=s.Width||f.Height!=s.Height||f.Codec!="av1"||f.Frames!=count)throw new IOException("AV1-Ausgabe hat ein unerwartetes Format.");
            await Media.Run(Media.Build("ffmpeg",AppContext.BaseDirectory,"-v","error","-xerror","-i",path+".mp4","-frames:v","1","-f","null","-"));
            return count/timer.Elapsed.TotalSeconds;
        }finally{File.Delete(path+".avi");File.Delete(path+".mp4");}
    }
    public static async Task<int> Verify(string dir){
        Directory.CreateDirectory(dir);
        var file=Path.Combine(dir,"AV1-"+Guid.NewGuid().ToString("N")[..8]+".txt");
        void Log(string t)=>File.AppendAllText(file,t+Environment.NewLine);
        try{
            foreach(int width in new[]{1280,5120}){
                var p=new Profile(dir,0,0,width,width==1280?720:1440,60,2,"av1_direct",40,false,false,false,TestSound:true,Pattern:true,Motion:true,Hybrid:true);
                using var session=new Session(p,true);
                await session.Start();
                Log("MP4-Probe "+p.Size+" OK");
                var watch=Stopwatch.StartNew();
                while(watch.ElapsedMilliseconds<3350){await Task.Delay(150);session.Tick();}
                var replay=await session.Clip(true);
                await session.Stop();
                var f=await Session.Export(dir,Session.Parts(session.Dir),"Rettung",p);
                foreach(var clip in new[]{replay,f}){
                    Log($"{clip.Width} × {clip.Height}  {clip.Codec}  {clip.Frames} Bilder  {clip.VideoSeconds:F3} s  Ton {clip.AudioSeconds:F3} s");
                    if(clip.Codec!="av1"||clip.AudioTracks!=1||clip.Frames<120||clip==replay&&clip.Frames!=120)throw new IOException("AV1-Clip ungültig");
                    await Media.Run(Media.Build("ffmpeg",dir,"-nostdin","-v","error","-xerror","-i",clip.Path,"-f","null","-"),90000);
                }
                session.Clean();
            }
            Log("OK");return 0;
        }catch(Exception e){Log(e.ToString());return 1;}
    }
}
