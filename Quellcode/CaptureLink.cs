namespace Game;

// A lost duplication invalidates the desktop source, not the encoder or its last surface.
// Never sleep here during capture. The existing output clock keeps audio and video in step.
sealed class CaptureLink(Func<int,bool> read,Action release,Action reopen) {
    internal const int Lost=unchecked((int)0x887A0026),Timeout=unchecked((int)0x887A0027);
    internal const int Unavailable=unchecked((int)0x887A0022),Unsupported=unchecked((int)0x887A0004);
    const int LimitMs=6000;
    bool detached;
    long since,next;
    public volatile bool Recovering;
    public volatile int Restored,Attempts;
    public volatile string Reason="";
    public bool Read(int wait,long now){
        if(Recovering){
            if(now-since>=LimitMs)
                throw new IOException("Die Bildschirmquelle blieb 6 Sekunden unterbrochen. "+Reason+
                    " Bitte das Spiel im randlosen Fenster öffnen, die Monitorauflösung prüfen und die Aufnahme im Spiel starten.");
            if(now<next)return false;
            if(detached){
                Attempts++;
                try{reopen();detached=false;}
                catch(Exception e)when(e.HResult is Lost or Unavailable or Unsupported or unchecked((int)0x887A0002)){
                    next=now+250;return false;
                }
            }
        }
        try{
            bool fresh=read(wait);
            if(fresh&&Recovering){
                Restored++;
                Recovering=false;
            }
            return fresh;
        }catch(Exception e)when(e.HResult==Lost||e.HResult==Timeout){
            if(!Recovering){since=now;Recovering=true;}
            if(e.HResult==Lost){
                Reason="DirectX hat den Bildzugriff verloren (0x887A0026).";
                release();detached=true;next=now+120;
            }else{
                Reason="DirectX liefert noch kein erstes Bild.";
                next=now+30;
            }
            return false;
        }
    }
    public string Report=>$"Bildquelle   {Restored}× wiederhergestellt · {Attempts} Verbindungsversuche"+
        (Recovering?"\n"+Reason:"");

    internal static CaptureLink Simulation(){
        int index=0;
        return new CaptureLink(_=>{
            if(++index is 1 or 24)Marshal.ThrowExceptionForHR(Lost,new IntPtr(-1));
            return true;
        },()=>{},()=>{});
    }
    public static async Task<int> TestVideo(string folder){
        Directory.CreateDirectory(folder);
        string file=Path.Combine(folder,"Videowechsel-"+Guid.NewGuid().ToString("N")[..8]+".txt");
        void Log(string text)=>File.AppendAllText(file,text+"\n");
        try{
            foreach(bool rust in new[]{false,true}){
                var p=new Profile(folder,0,0,640,360,30,3,"hevc_nvenc",8,false,false,false,
                    TestSound:true,Pattern:true,Hybrid:rust,SimulateLoss:true);
                using var session=new Session(p,false);
                await session.Start();
                if(session.Settings.Hybrid!=rust)throw new IOException("Aufnahmeweg nicht verfügbar.");
                for(int i=0;i<32;i++){await Task.Delay(100);session.Tick();}
                await session.Stop();
                var film=await session.Clip(false);
                var view=await FrameFile.Open(film.Path);
                Log(session.Diagnostics);
                if(!session.Diagnostics.Contains("2× wiederhergestellt")||!film.Sound||view.Count<65||
                    view.Fps!=30||session.ReusedCount<1||view.Count-session.ReusedCount<50)
                    throw new IOException("Unterbrechung oder Tonspur fehlerhaft");
                await Media.Run(Media.Build("ffmpeg",folder,"-v","error","-xerror","-i",film.Path,"-f","null","-"),30000);
                var copy=await Session.Export(folder,Session.Parts(session.Dir),"Rettung",p);
                if((await FrameFile.Open(copy.Path)).Count!=view.Count)throw new IOException("Rettung unvollständig");
                Log((rust?"Rust":"C#")+$"  {view.Count} Bilder, Ton und Rettung OK");
                session.Clean();
            }
            return 0;
        }catch(Exception e){Log(e.ToString());return 1;}
    }
    internal static int Test(string folder){
        Directory.CreateDirectory(folder);
        string file=Path.Combine(folder,"Wechsel-"+Guid.NewGuid().ToString("N")[..8]+".txt");
        void Check(bool ok,string label){
            if(!ok)throw new IOException(label);
            File.AppendAllText(file,label+" OK\n");
        }
        try{
            var simulated=Simulation();
            Check(!simulated.Read(0,0)&&simulated.Read(0,150)&&simulated.Restored==1,"HRESULT 0x887A0026");
            int disconnects=0,opens=0,reads=0;
            var link=new CaptureLink(_=>++reads switch{
                1 or 4=>throw new COMException("ACCESS_LOST",Lost),
                2=>false, 5=>throw new COMException("TIMEOUT",Timeout), _=>true
            },()=>disconnects++,()=>{if(++opens==1)throw new COMException("BUSY",Unavailable);});
            Check(!link.Read(0,0)&&link.Recovering&&disconnects==1,"Verlust vor dem ersten Bild");
            Check(!link.Read(0,119)&&reads==1&&opens==0,"Kein Zugriff auf die verlorene Quelle");
            Check(!link.Read(0,120)&&!link.Read(0,369)&&opens==1,"Begrenzte Neuversuche");
            Check(!link.Read(0,370)&&link.Recovering&&link.Read(0,387)&&!link.Recovering&&link.Restored==1,"Erst nach frischem Bild verbunden");
            Check(!link.Read(0,1500)&&!link.Read(0,1620)&&link.Read(0,1650)&&link.Restored==2&&disconnects==2,"Erneuter Verlust im Betrieb");
            var stuck=new CaptureLink(_=>throw new COMException("ACCESS_LOST",Lost),()=>{},()=>{});
            for(int t=0;t<6000;t+=100)stuck.Read(0,t);
            bool ended=false;
            try{stuck.Read(0,6000);}catch(IOException e){ended=e.Message.Contains("0x887A0026");}
            Check(ended,"Zeitlimit auch bei wiederholtem Verlust");
            var fail=new CaptureLink(_=>throw new COMException("DEVICE_REMOVED",unchecked((int)0x887A0005)),()=>{},()=>{});
            bool other=false;
            try{fail.Read(0,0);}catch(COMException e){other=e.HResult==unchecked((int)0x887A0005);}
            Check(other,"Andere Treiberfehler werden weitergegeben");
            var original=new DisplayIdentity(42,"A",0,0,5120,1440);
            Check(original.Matches(original)&&!original.Matches(original with{Adapter=2})&&
                !original.Matches(original with{Name="B"})&&!original.Matches(original with{Right=1920})&&
                !original.Matches(original with{Left=400}),"Monitor, Adapter und Bereich gesichert");
            return 0;
        }catch(Exception e){File.AppendAllText(file,e.ToString());return 1;}
    }
}

readonly record struct DisplayIdentity(ulong Adapter,string Name,int Left,int Top,int Right,int Bottom){
    public bool Matches(DisplayIdentity other)=>Adapter!=0&&Name.Length>0&&this==other;
}
