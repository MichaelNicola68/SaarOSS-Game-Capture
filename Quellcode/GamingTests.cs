using System.Drawing;
namespace Game;
partial class Main {
    public static async Task<int> TestGaming(string dir){
        Directory.CreateDirectory(dir);
        var log=Path.Combine(dir,"Gaming-"+Guid.NewGuid().ToString("N")[..8]+".txt");
        void Log(string s)=>File.AppendAllText(log,s+Environment.NewLine);
        void Must(bool ok,string s){if(!ok)throw new IOException(s);}
        try{
            GameArea.Verify();
            using(var bmp=new Bitmap(5120,1440)){
                using(var g=Graphics.FromImage(bmp)){g.Clear(Color.Black);g.FillRectangle(Brushes.Teal,400,0,4320,1440);}
                Must(GameArea.Visible(bmp)&&GameArea.FromBitmap(bmp,true)==new BorderSize(400,0),"Smart 3:1");
                bmp.SetPixel(391,415,Color.FromArgb(1,0,0));
                var edge=GameArea.FromBitmap(bmp,true);
                Must(edge==new BorderSize(391,0),"Schwaches HUD-Detail");
                var b=new BorderSize(400,0);
                Must(GameArea.SafeRange([b,edge,b,b,b],5120).Side==378,"Äußere Kante");
                Must(GameArea.SafeRange([b,default,b,b,b],5120)==default,"Vollbildwechsel");
                bmp.SetPixel(15,400,Color.Yellow);
                Must(GameArea.FromBitmap(bmp,true)==default,"Eckschutz");
                using(var g=Graphics.FromImage(bmp)){g.Clear(Color.Black);g.FillRectangle(Brushes.Teal,2100,500,700,400);}
                Must(!GameArea.Visible(bmp),"Ladelogo");
            }
            Log("Smart, Randdetails, wechselnde Breite und Ladelogo OK");
            var profile=new SavedGame(1,"Probe","Display",8,60,"hevc_nvenc",40,30,true,false,false,true,true,true,false,4,null,2,16,24,1);
            var legacy=JsonSerializer.SerializeToNode(profile)!.AsObject();
            legacy.Remove("Opacity");legacy.Remove("Metrics");legacy["Crop"]=4;
            Must(legacy.Deserialize<SavedGame>()==profile with{Crop=4},"0.7-Profil");
            var links=new[]{new GameLink(GameLink.Key("Diablo IV"),profile.Name),new GameLink("bf6.exe",profile.Name)};
            string path=Path.Combine(dir,Guid.NewGuid()+".json");
            GameLink.Write(path,links);
            Must(GameLink.Match(GameLink.Read(path),[profile],"BF6.EXE")==profile&&GameLink.Match(links,[profile],"bf6helper.exe")==null,"EXE-Zuordnung");
            try{GameLink.Write(path,[links[0],links[0]]);throw new InvalidOperationException("Doppelbelegung");}catch(IOException){}
            Must(GameLink.Read(path).SequenceEqual(links),"Zuordnung nach Fehler");
            Log("0.7-Format, Profilzuordnung, Teiltreffer, Schutz bei fehlerhafter Änderung OK");
            var adapter=Machine.Graphics().FirstOrDefault(g=>g.Vendor==0x10de);
            using(var meter=new LoadMeter(adapter?.Luid??0)){
                await Task.Delay(3200);
                Log(meter.Text);
                Must(meter.Values.Select(0)==""&&meter.Values.Select(8).Contains("GiB")&&!meter.Values.Select(1).Contains("GPU"),"Messwerte");
            }
            Must(ClipReport.Relative([1,59,60,61,119,120],60,60).SequenceEqual(new[]{0,1,59}),"Zeitfenster");
            Log("Messwertauswahl und Highlight-Zeitfenster OK");
            var p=new Profile(dir,0,0,4344,1440,60,3,"hevc_nvenc",40,false,false,false,TestSound:true,Pattern:true,Motion:true,Hybrid:true,MarkCorner:1);
            using var session=new Session(p,true);
            Log("4344 × 1440 mit Schutzabstand, 60 FPS, 40 Mbit/s");
            await session.Start();
            Must(session.Settings.Hybrid,session.HybridError??"Rust");
            await Task.Delay(2400);session.Tick();session.EnableRecording();
            await Task.Delay(850);session.Tick();
            var n=session.MarkNow()??throw new IOException("Marke fehlt");
            await Task.Delay(580);session.Tick();
            var replay=await session.Clip(true);
            var movie=await session.Clip(false);
            await session.Stop();
            foreach(var film in new[]{replay,movie}){
                Must(film.ReportError==null&&film.Report!=null&&ClipReport.Read(film.Path)==film.Report,"Bericht fehlt");
                var view=await FrameFile.Open(film.Path);
                int ix=ClipReport.Indices(film.Report!,view.Count).Single();
                if(film==movie)Must(ix==n,"Startversatz der Aufnahme");
                Must(film.Frames==view.Count&&film.Sound&&film.VideoSeconds>0&&film.AudioSeconds>0,"MP4-Metadaten");
                Must((await view.Read(ix,true,default)).Length>200,"Highlight-Vorschau");
                Log($"{(film==movie?"Aufnahme":"Replay")}  {view.Count} Bilder, Marke bei {view.Position(ix)}, Differenz {1000*Math.Abs(film.VideoSeconds-film.AudioSeconds):F1} ms");
                await Media.Run(Media.Build("ffmpeg",dir,"-nostdin","-v","error","-xerror","-i",film.Path,"-f","null","-"),60000);
                Must(ClipReport.Save(film,session,0).ReportError!=null&&ClipReport.Read(film.Path)==film.Report,"Bericht überschrieben");
            }
            var parts=Session.Parts(session.Dir);
            var recovered=await Session.Export(dir,parts,"Rettung");
            Must(recovered.Sound&&recovered.Frames>0&&parts.All(File.Exists),"Pufferrettung");
            session.Clean();
            Log("Rust / HEVC, Replay parallel, MP4-Dekodierung, Markensprung, Berichtsschutz und Wiederherstellung OK");
            return 0;
        }catch(Exception e){Log(e.ToString());return 1;}
    }
}
