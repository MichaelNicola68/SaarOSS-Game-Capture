namespace Game;
static class ReleaseCheck{
    public static int Run(string msi){
        var lines=new List<string>();
        static void Must(bool state){if(!state)throw new IOException("unexpected test result");}
        static void Reject(Action a){try{a();}catch(Exception e)when(e is IOException or InvalidDataException or JsonException){return;}throw new Exception("accepted");}
        try{
            string hash=TrustedTools.Hash(msi);
            var current=ReleaseInfo.Inspect(msi,hash);
            Must(current==ReleaseInfo.Current);
            Reject(()=>ReleaseInfo.Inspect(msi,new string('0',64)));
            Reject(()=>ReleaseInfo.Inspect(msi,""));
            var rec=new ReleaseInfo(ReleaseInfo.Id,current.ToString(),hash);
            Must(ReleaseInfo.CheckVersion("1.0.1")>current&&ReleaseInfo.CheckVersion("0.9.6")<current);
            Must(ReleaseInfo.Parse(JsonSerializer.Serialize(rec))==rec);
            Reject(()=>ReleaseInfo.Parse(JsonSerializer.Serialize(rec with{Product="Other"})));
            Reject(()=>ReleaseInfo.Parse(JsonSerializer.Serialize(rec with{Sha256="a"})));
            Reject(()=>ReleaseInfo.Parse(JsonSerializer.Serialize(rec with{Version="1.0.1.1"})));
            Reject(()=>ReleaseInfo.Parse("{"));
            lines.Add("MSI 1.0.0, Hersteller, UpgradeCode, Produkt, SHA-256, Versionsvergleich und ungültige Kataloge OK");
            string dir=Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory,"Check-"+Guid.NewGuid().ToString("N"))).FullName;
            string cfg=Path.Combine(dir,"Einrichtung.json");
            var prefs=new LocalSetup(1,true,null);prefs.Save(cfg);Must(LocalSetup.Read(cfg)==prefs);
            Reject(()=>TrustedTools.Inspect(dir));
            foreach(string s in new[]{"ffmpeg.exe","ffprobe.exe"})File.WriteAllText(Path.Combine(dir,s),"Test");
            var other=new LocalSetup(1,false,TrustedTools.Inspect(dir));other.Save(cfg);
            Must(LocalSetup.Read(cfg)==other&&LocalSetup.Read(cfg+".bak")==prefs);
            File.AppendAllText(Path.Combine(dir,"ffmpeg.exe"),"2");Reject(()=>LocalSetup.Read(cfg));
            File.Copy(cfg+".bak",cfg,true);Must(LocalSetup.Read(cfg)==prefs);
            lines.Add("Einstellungen, Sprache, fehlende und veränderte Werkzeuge sowie Rücksicherung OK");
            Ui.English=true;Must(Ui.T("Einrichtung")=="Setup"&&Ui.T("Handbuch")=="Manual");
            Ui.English=false;Must(Ui.T("Einrichtung")=="Einrichtung");
            lines.Add("DE/EN OK");return 0;
        }catch(Exception e){lines.Add(e.ToString());return 1;}
        finally{File.WriteAllLines("RC-Pruefung.txt",lines);}
    }
}