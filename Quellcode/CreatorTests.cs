namespace Game;
static class CreatorTests {
    public static async Task<int> Run(string dir){
        Directory.CreateDirectory(dir);
        var log=Path.Combine(dir,"Creator-"+Guid.NewGuid().ToString("N")[..8]+".txt");
        void Log(string value)=>File.AppendAllText(log,value+"\n");
        void Must(bool ok,string name){if(!ok)throw new IOException(name);}
        try{
            Must(Main.Preset(0,5120)==(60,40,false)&&Main.Preset(1,5120)==(60,60,false)&&Main.Preset(2,5120)==(30,25,true),"Vorlagen");
            foreach(var (codec,direct) in new[]{("hevc_nvenc",true),("av1_direct",true),("h264_nvenc",false),("h264_nvenc",true)}){
                Log(direct?"DirectX mit Kamera-Testbild":"FFmpeg-Eingang mit synthetischem Bild und PCM");
                var p=new Profile(dir,0,0,1280,720,60,2,codec,15,false,false,false,Test:!direct,TestSound:true,Pattern:direct,Hybrid:codec is "av1_direct" or "hevc_nvenc",Split:true,
                    Camera:direct?new CameraConfig("Test",0,0,30,85,true):null);
                using var session=new Session(p,false);
                await session.Start();
                Must(session.Settings.Hybrid==p.Hybrid,"Ersatzweg");
                bool marked=false;
                var watch=Stopwatch.StartNew();
                while(watch.ElapsedMilliseconds<3400){
                    await Task.Delay(140);session.Tick();
                    if(!marked&&watch.ElapsedMilliseconds>=1300)marked=session.MarkNow()!=null;
                }
                await session.Stop();
                var f=await session.Clip(false);
                Log($"{codec}   {f.Width} × {f.Height}   {f.Frames} Bilder   {f.AudioTracks} Tonspuren   {f.Duration:F3} s");
                Must(f.AudioTracks==2&&f.Frames>=100,"Spuren");
                var points=PerformancePoint.Parse(f.Report!).ToArray();
                if(direct)Must(points.Length>=2&&points[0].Updates==60,"Leistungskurve");
                Must(ClipReport.Indices(f.Report!,f.Frames).Length>0,"Zeitmarke");
                string[] decoder=f.Codec=="h264"&&Media.Tool("ffmpeg").EndsWith("_x64.exe",StringComparison.OrdinalIgnoreCase)?["-c:v","h264_cuvid"]:[];
                await Media.Run(Media.Build("ffmpeg",dir,["-nostdin","-v","error","-xerror",..decoder,"-i",f.Path,"-map","0","-f","null","-"]),30000);
                var copy=await Session.Export(dir,Session.Parts(session.Dir),"Rettung");
                Must(copy.AudioTracks==2,"Rettung der Tonspuren");
                Log($"Vollständig dekodiert, {points.Length} Messpunkte, Rettung beider Tonspuren OK");
                var source=await FrameFile.Open(f.Path);
                int[] marks=ClipReport.Indices(f.Report!,f.Frames);
                var cut=new Cut(29,124);
                var clip=await ClipExport.Save(source,cut,Path.Combine(dir,"Clips"),"hevc_nvenc",marks,false,default);
                Must(clip.Frames==96&&clip.AudioTracks==2&&ClipReport.Indices(clip.Report!,clip.Frames).Single()==marks[0]-29,"Clip und Zeitmarke");
                var hl=Cut.Around(source,marks[0],1,1);
                var auto=await ClipExport.Save(source,hl,Path.Combine(dir,"Clips"),"h264_nvenc",marks,true,default);
                Must(auto.Frames==hl.Count&&auto.AudioTracks==2&&File.Exists(f.Path),"Highlights");
                Must(Cut.Around(source,1,5,5)==new Cut(0,f.Frames-1),"Clipgrenzen");
                Log($"Clip {clip.Frames} Bilder / Highlight {auto.Frames} Bilder, beide Tonspuren und verschobene Zeitmarke OK");
                session.Clean();
            }
            Log("OK");return 0;
        }catch(Exception e){Log(e.ToString());return 1;}
    }
}
