namespace Game;
static class PolishTests {
    public static void Run(string dir,Action<string> log){
        static void Check(bool value,string label){if(!value)throw new IOException(label);}
        var tmp=Path.Combine(dir,Guid.NewGuid().ToString("N"),"Highlights.json");
        var pref=new HighlightSettings(1,GameVision.Battlefield,true,true,15,5);
        var off=pref with{Game=GameVision.Off,Export=false,Replay=false};
        pref.Save(tmp);Check(HighlightSettings.Read(tmp)==pref,"Laden");
        off.Save(tmp);Check(HighlightSettings.Read(tmp)==off&&HighlightSettings.Read(tmp+".bak")==pref,"Sicherung");
        try{(pref with{Before=-1}).Save(tmp);throw new Exception("Wertebereich");}catch(IOException){}
        Check(HighlightSettings.Read(tmp)==off,"Fehlversuch");
        File.WriteAllText(tmp,"{");try{HighlightSettings.Read(tmp);throw new Exception("JSON");}catch(JsonException){}
        File.Copy(tmp+".bak",tmp,true);Check(HighlightSettings.Read(tmp)==pref,"Rückkehr");
        log("Highlights speichern, Neustart simulieren, ungültige Werte, defektes JSON und Rücksicherung OK");

        var img=new byte[768*48];
        void Symbol(int center,bool split){
            for(int y=-11;y<=6;y++)for(int x=-7;x<=7;x++){
                bool hole=(Math.Abs(x) is >=3 and <=5&&y==0)||(split&&y<=-7&&Math.Abs(x)<=1);
                img[768*(22+y)+center+x]=hole?(byte)0:(byte)(split?100:195);
            }
        }
        var vision=new EventVision(GameVision.Battlefield,60);
        Symbol(183,false);Symbol(207,true);Symbol(231,false);
        Check(vision.Read(img,0)==null,"Einzelbild");
        var triple=vision.Read(img,15);
        Check(triple is {Count:3,Headshot:true}&&vision.Read(img,30)==null,"Dreifachtreffer");
        var b=new System.Text.StringBuilder();EventInfo.Append(b,GameVision.Battlefield,[triple!.Value]);
        Check(EventInfo.Parse(b.ToString(),90).Values.Single()==triple.Value,"Kopf-Marke");
        log("Dreifachtreffer mit Kopfschuss, Bestätigung und Bericht OK");

        foreach(int batch in new[]{2,4,8,10}){
            var clock=new AudioClock();var block=new byte[480*4];
            for(int t=0;t<215;t++){
                if(t>0&&t<=200&&t%batch==0){
                    var pack=new byte[batch*block.Length];
                    for(int i=0;i<batch;i++)Array.Fill(pack,(byte)(t-batch+i+1),i*block.Length,block.Length);
                    clock.Add(pack,480L*t+(t==batch?0:(t/batch%3)*240));
                }
                if(t>=15){clock.Read(block);Check(block.All(a=>a==t-14),"Tonfolge "+batch+" "+t);}
            }
            Check(clock.Late==0,"Lieferzeit");
        }
        var gaps=new AudioClock();var sample=new byte[480*4];Array.Fill(sample,(byte)42);
        gaps.Add(sample,480);gaps.Add(sample,2400);gaps.Read(sample);
        Check(sample.All(x=>x==42),"Erstes Paket");
        for(int i=0;i<3;i++){gaps.Read(sample);Check(sample.All(x=>x==0),"Stille");}
        gaps.Read(sample);Check(sample.All(x=>x==42),"Nach Pause");
        gaps.Read(sample);gaps.Read(sample);gaps.Add(sample,2880);Check(gaps.Late==1,"Spätes Paket");
        foreach(int fps in new[]{30,40,60,90,120}){
            using var sound=new Sound(false,false,true,0,true,true);
            var mux=new LiveMux(Stream.Null,new Profile(dir,0,0,1280,720,fps,15,"hevc_nvenc",40,false,false,false,Split:true),sound);
            var packet=new byte[20000];
            for(int i=0;i<fps*10;i++)mux.WritePacket(packet,17);
            Check(mux.SamplePairs<480000,"Vorlauf");
            mux.Complete();mux.Complete();Check(mux.SamplePairs==480000,"Auslauf "+fps);
        }
        log("Simulierte Tonpakete 20/40/80/100 ms mit bis zu 10 ms Jitter, Lücken, Ringumlauf und verspätete Daten OK");
        log("10 s mit zwei Tonspuren bei 30/40/60/90/120 FPS jeweils 480000 Abtastzeitpunkte OK");
        var f=new Film("test",10,1280,720,true,"hevc"){AudioTracks=1,VideoSeconds=10,AudioSeconds=10,Frames=600};
        var data=Enumerable.Range(0,10).Select(n=>new PerformancePoint(n,60,0,30,40)).ToArray();
        Check(RecordingGrade.Summary(f,data).Contains("Unauffällig")&&RecordingGrade.Summary(f,[]).Contains("Keine Bildmessung"),"Bewertung");
        Check(RecordingGrade.Summary(f,data,true).Contains("Prüfen")&&RecordingGrade.Summary(f with{AudioSeconds=9.8},data).Contains("Prüfen"),"Tonwarnung");
        data[4]=data[4] with{Late=4};Check(RecordingGrade.Summary(f,data).Contains("Hinweisen"),"Hinweis");
        data[4]=data[4] with{Late=20};Check(RecordingGrade.Summary(f,data).Contains("Prüfen"),"Bildwarnung");
        log("Bewertung mit und ohne Messwerte, Hinweisen, Bild- und Tonwarnungen OK");
    }
}
