namespace Game;
static class SceneTests {
    public static void Draw(int[] pixels,Profile s){
        // Synthetic contrast targets at two score positions, no game data.
        var r=Region.For(GameVision.Battlefield,s.Width,s.Height);
        for(int j=0;j<r.Height;j++)for(int i=0;i<r.Width;i++){
            double y=(j+.5)*48/r.Height-22;
            double x=(i+.5)*768/r.Width;
            if(x>195)x-=24;
            x-=183;
            bool hole=Math.Abs(Math.Abs(x)-4)<2.2&&y>-.8&&y<2.1;
            if(Math.Abs(x)<8&&y>=-11&&y<7&&!hole)
                pixels[(r.Top+j)*s.Width+r.Left+i]=unchecked((int)0xffdfdfdf);
        }
    }
    public static async Task<int> Sample(string input,GameVision mode){
        var path="Szenenprobe-"+Guid.NewGuid().ToString("N")[..8]+".txt";
        try{
            var f=await FrameFile.Open(input);
            var events=await SceneScan.Find(f,mode,CancellationToken.None);
            File.WriteAllLines(path,new[]{EventInfo.Game(mode)+"  "+f.Count+" Bilder"}.Concat(events.Values.Select(m=>f.Position(m.Index)+"  "+m.Name)));
            return 0;
        }catch(Exception e){File.WriteAllText(path,e.Message);return 1;}
    }
    public static async Task<int> Run(string dir){
        Directory.CreateDirectory(dir);
        string log=Path.Combine(dir,"Szenentest-"+Guid.NewGuid().ToString("N")[..8]+".txt");
        void Log(string text)=>File.AppendAllText(log,text+Environment.NewLine);
        try{
            if(EventInfo.Resolve(GameVision.Foreground,"BF6.exe")!=GameVision.Battlefield||
               EventInfo.Resolve(GameVision.Foreground,"Diablo IV.exe")!=GameVision.Diablo||
               EventInfo.Resolve(GameVision.Foreground,"Other-BF6.exe")!=GameVision.Off||
               EventInfo.Resolve(GameVision.Off,"BF6.exe")!=GameVision.Off)throw new IOException("Spielauswahl");
            Log("Zuordnung per EXE-Name, Teiltreffer ausgeschlossen, Erkennung aus OK");
            PolishTests.Run(dir,Log);
            foreach(var (w,h,direct) in new[]{(5120,1440,true),(1920,1080,false)}){
                var p=new Profile(dir,0,0,w,h,60,15,"hevc_nvenc",40,false,false,false,Pattern:true,TestSound:true,Hybrid:direct,Vision:GameVision.Battlefield){ProbeIcons=true};
                using var session=new Session(p,true);
                await session.Start();
                if(session.Settings.Hybrid!=direct)throw new IOException("Ersatzweg");
                var watch=Stopwatch.StartNew();
                while(!session.Due(2)&&watch.Elapsed.TotalSeconds<6){await Task.Delay(150);session.Tick();}
                if(!session.Due(2))throw new IOException("Replay nicht ausgelöst "+w);
                var film=await session.Clip(true);session.Acknowledge();
                await session.Stop();
                var items=EventInfo.Parse(film.Report!,film.Frames);
                if(items.Count!=1||items.Values.Single().Count!=2||session.PendingReplay)throw new IOException("Live-Erkennung");
                Log($"{w} × {h}, {(direct?"Rust":"Standard")} · Replay mit Doppelmarke, kein Duplikat");
                var source=await FrameFile.Open(film.Path);
                var found=await SceneScan.Find(source,GameVision.Battlefield,default);
                if(found.Count!=1||found.Values.Single().Count!=2)throw new IOException("MP4-Erkennung "+w);
                var negative=await SceneScan.Find(source,GameVision.Diablo,default);
                if(negative.Count!=0)throw new IOException("Falsche Erkennung");
                var clip=await ClipExport.Save(source,new Cut(0,89),Path.Combine(dir,"Clips"),"hevc_nvenc",items.Keys.ToArray(),true,default);
                if(EventInfo.Parse(clip.Report!,90).Values.Single().Count!=2)throw new IOException("Export");
                var rescue=await Session.Export(dir,Session.Parts(session.Dir),"Rettung",p);
                if(rescue.Frames<90||!rescue.Sound)throw new IOException("Rettung");
                session.Clean();
                Log("MP4-Suche, Gegenprobe, Export, Ereignisbericht und Rettung mit Ton OK");
            }
            Log("OK");return 0;
        }catch(Exception e){Log(e.ToString());return 1;}
    }
}
