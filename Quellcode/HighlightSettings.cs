namespace Game;
sealed record HighlightSettings(int Schema,GameVision Game,bool Export,bool Replay,int Before,int After){
    public static readonly int[] Seconds=[2,5,10,15,20,30,45,60,90,120];
    void Check(){
        if(Schema!=1||!Enum.IsDefined(Game)||!Seconds.Contains(Before)||!Seconds.Contains(After)||
            Replay&&Game==GameVision.Off)throw new IOException("Ungültige Highlight-Einstellungen.");
    }
    public static HighlightSettings? Read(string path){
        if(!File.Exists(path))return null;
        var info=new FileInfo(path);
        if(info.Length>4096||info.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException("Einstellungsdatei prüfen.");
        var value=JsonSerializer.Deserialize<HighlightSettings>(File.ReadAllText(path))??throw new IOException("Einstellungsdatei leer.");
        value.Check();return value;
    }
    public void Save(string path){
        Check();Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                JsonSerializer.Serialize(output,this);output.Flush(true);
            }
            if(Read(tmp)!=this)throw new IOException("Einstellungen konnten nicht geprüft werden.");
            if(File.Exists(path)){
                if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw new IOException("Einstellungsdatei ist eine Verknüpfung.");
                File.Replace(tmp,path,path+".bak");
            }else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
partial class Main {
    static string HighlightPath=>Path.Combine(Path.GetDirectoryName(shotConfig)!,"Highlights.json");
    string? configIssue;
    void SetHighlightSettings(HighlightSettings s){
        visionMode=s.Game;autoHighlights=s.Export;saveDetected=s.Replay;preSeconds=s.Before;postSeconds=s.After;
    }
    void ReadHighlightSettings(){
        try{
            if(HighlightSettings.Read(HighlightPath) is {} saved)SetHighlightSettings(saved);
        }catch{configIssue="Einstellungen nicht lesbar. Erkennung und Export aus. Bitte „Highlights“ prüfen.";}
    }
    string DetectionStatus(bool compact){
        if(configIssue!=null)return compact?"★ Erkennung aus":configIssue;
        var active=session?.Settings.Vision??visionMode;
        string mode=visionMode==GameVision.Off?"aus":
            active==GameVision.Off?"aus · Spiel unbekannt":
            session?.Mode=="GDI"?"aus · GDI":
            session==null&&(Direct.IsChecked!=true||Pointer.IsChecked==true||Encoders.SelectedItem is Codec {Key:"libx264"})?"DirectX ohne Mauszeiger nötig":
            active==GameVision.Foreground?"Auto · Start per Strg + Alt + F9":EventInfo.Game(active)+(session==null?" bereit":" aktiv");
        string clip=autoHighlights?$"an · {preSeconds} s davor / {postSeconds} s danach":"aus";
        bool canReplay=saveDetected&&active is GameVision.Battlefield or GameVision.Diablo&&session?.Mode!="GDI";
        if(compact){
            string suffix=session is {Replay:true,Recording:false}?(canReplay?"Replay automatisch":"Replay manuell"):(autoHighlights?"Clip-Export an":"Clip-Export aus");
            return $"★ {mode}  ·  {suffix}";
        }
        return $"Erkennung   {mode}     •     Clip-Export   {clip}     •     Replay-Automatik   {(canReplay?(session?.Recording==true?"pausiert":"an"):"aus")}";
    }
}
