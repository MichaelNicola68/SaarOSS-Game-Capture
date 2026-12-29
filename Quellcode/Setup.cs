using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Security.Cryptography;
using static Game.Ui;
namespace Game;

sealed record TrustedTools(string Folder,string Encoder,string Probe){
    internal static string Hash(string path){
        using var f=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(f));
    }
    static string PathOf(string folder,string name){
        if(!Path.IsPathFullyQualified(folder)||folder.StartsWith(@"\\")||
           new DriveInfo(Path.GetPathRoot(folder)!).DriveType!=DriveType.Fixed||
           name is not ("ffmpeg" or "ffprobe"))throw new IOException(Pick("Bitte einen lokalen Ordner auswählen.","Choose a local folder."));
        string path=Path.Combine(folder,name+".exe");
        if(!File.Exists(path)||File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException(name+".exe "+Pick("fehlt oder ist eine Verknüpfung.","is missing or is a link."));
        return path;
    }
    internal static TrustedTools Inspect(string folder)=>new(folder,Hash(PathOf(folder,"ffmpeg")),Hash(PathOf(folder,"ffprobe")));
    public string Checked(string name){
        var path=PathOf(Folder,name);
        if(Hash(path)!=(name=="ffmpeg"?Encoder:Probe))throw new IOException(Pick("Werkzeuge geändert. In der Einrichtung erneut prüfen.","Tools changed. Review them in Setup."));
        return path;
    }
    internal async Task Verify(){
        foreach(string name in new[]{"ffmpeg","ffprobe"}){
            string path=Checked(name);
            var p=new Process{StartInfo=new(path){WorkingDirectory=Folder,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true}};
            p.StartInfo.ArgumentList.Add("-version");
            string output=await Media.Run(p,6000);
            if(!output.StartsWith(name+" version ",StringComparison.OrdinalIgnoreCase))throw new IOException(name+" · "+Pick("Versionsprüfung fehlgeschlagen.","Version check failed."));
        }
    }
}
sealed record LocalSetup(int Schema,bool En,TrustedTools? Tools){
    public static bool Saved;
    public static string? Warning;
    static string FileName=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SaarOSS","Game Capture","Einrichtung.json");
    internal static LocalSetup Read(string path){
        var f=new FileInfo(path);
        if(f.Length>16384||f.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new InvalidDataException();
        var value=JsonSerializer.Deserialize<LocalSetup>(File.ReadAllText(path));
        if(value is not {Schema:1})throw new InvalidDataException();
        if(value.Tools!=null&&TrustedTools.Inspect(value.Tools.Folder)!=value.Tools)throw new InvalidDataException();
        return value;
    }
    internal void Save(string? target=null){
        string path=target??FileName;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){JsonSerializer.Serialize(f,this);f.Flush(true);}
            if(Read(tmp)!=this)throw new InvalidDataException();
            if(File.Exists(path)){
                if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw new InvalidDataException();
                File.Replace(tmp,path,path+".bak");
            }else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public static void Load(){
        if(!File.Exists(FileName))return;
        try{
            var s=Read(FileName);English=s.En;Saved=true;
            Media.Remembered=s.Tools;Media.ToolFolder=s.Tools?.Folder;
        }catch{
            Media.BlockDefault=true;
            Warning="Einstellungen oder Videowerkzeuge haben sich geändert. Bitte erneut prüfen. / Please review setup and tools.";
        }
    }
}
partial class Main {
    void ManualClick(object sender,RoutedEventArgs e){
        try{
            string path=Path.Combine(AppContext.BaseDirectory,English?"Game-Capture-EN.pdf":"Game-Capture-DE.pdf");
            if(!File.Exists(path))throw new FileNotFoundException(Path.GetFileName(path));
            Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
        }catch(Exception ex){MessageBox.Show(this,ex.Message,T("Handbuch"));}
    }
    void SetupClick(object sender,RoutedEventArgs e)=>Configure();
    void Configure(){
        if(busy||session!=null||takingShot)return;
        var body=new StackPanel();
        void Head(string s)=>body.Children.Add(new TextBlock{Text=s,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,Margin=new Thickness(0,12,0,6)});
        var language=Choices(["Deutsch","English"],English?1:0);
        Head("01    "+Pick("Sprache ab dem nächsten Start","Language after restart"));
        body.Children.Add(language);
        Head("02    "+Pick("Bildschirm und Encoder","Display and encoder"));
        string display=Displays.SelectedItem?.ToString()??"–";
        var check=LabelText(display+"\n"+(pc?.Codecs.Count>0?string.Join("    ·    ",pc.Codecs.Select(c=>c.Label)):Pick("Kein Encoder verfügbar. Bitte Videowerkzeuge prüfen.","No encoder available. Check the video tools.")));
        body.Children.Add(check);
        Head("03    FFmpeg + FFprobe");
        var selected=Media.Remembered;
        string current;
        try{current=Path.GetDirectoryName(Media.Tool("ffmpeg"))!;}catch{current=Pick("Kein Werkzeugordner erkannt","No tools folder found");}
        var info=LabelText(LocalSetup.Warning??current);
        body.Children.Add(info);
        body.Children.Add(LabelText(Pick("Verwende nur vertrauenswürdige lokale Programme. Beide EXE-Dateien werden zur Prüfung gestartet.","Use trusted local software only. Both executables will run for verification.")));
        var row=new WrapPanel{Margin=new Thickness(0,9,0,0)};
        Button Add(string text){
            var b=new Button{Content=text,Margin=new Thickness(0,0,7,6),Padding=new Thickness(10,6,10,6)};
            row.Children.Add(b);return b;
        }
        var pick=Add(Pick("Ordner prüfen …","Check folder …"));
        var reset=Add(Pick("Standard","Default"));
        var site=Add("ffmpeg.org ↗");
        body.Children.Add(row);
        bool testing=false,changed=false;
        site.Click+=(_,_)=>{
            try{Process.Start(new ProcessStartInfo("https://ffmpeg.org/download.html"){UseShellExecute=true});}
            catch(Exception ex){info.Text=ex.Message;}
        };
        reset.Click+=(_,_)=>{selected=null;changed=true;info.Text=Pick("Standarderkennung nach dem Speichern.","Use default detection after saving.");};
        pick.Click+=async (_,_)=>{
            var owner=Window.GetWindow(body);
            var chooser=new Microsoft.Win32.OpenFolderDialog{Title="ffmpeg.exe + ffprobe.exe"};
            if(chooser.ShowDialog(owner)!=true)return;
            var folder=chooser.FolderName;
            if(MessageBox.Show(owner,Pick("Beide Programme aus diesem Ordner starten und prüfen?","Run and check both programs from this folder?")+"\n\n"+folder,"FFmpeg + FFprobe",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            testing=true;pick.IsEnabled=reset.IsEnabled=false;info.Text=Pick("Prüfe beide Dateien …","Checking both files …");
            try{
                var candidate=await Task.Run(()=>TrustedTools.Inspect(folder));
                await candidate.Verify();selected=candidate;changed=true;
                info.Text="✓  "+folder+"\n"+Pick("Beide Versionen geprüft. Speichern merkt sich Pfad und Prüfsummen.","Versions checked. Save to remember this folder and both hashes.");
            }catch(Exception ex){info.Text=ex.Message+"\n"+Pick("Bisherige Auswahl bleibt erhalten.","Previous selection retained.");}
            finally{testing=false;pick.IsEnabled=reset.IsEnabled=true;}
        };
        Head("04    "+Pick("Vor der ersten Aufnahme","Before recording"));
        body.Children.Add(LabelText(Pick("Strg + Alt + F9 startet und stoppt die Aufnahme. Alle sichtbaren Fenster im gewählten Bereich und bei aktivem Systemton auch andere Programme werden erfasst. Mikrofon und Kamera separat einschalten.","Ctrl + Alt + F9 starts and stops recording. All visible windows in the selected area are captured. System audio includes other apps. Turn on the mic and camera separately.")));
        var corner=Option(Pick("BF6 · Wasserzeichen für diese Sitzung oben links","BF6 · Watermark at top left for this session"),false);
        body.Children.Add(corner);
        body.Children.Add(LabelText(Pick("Für dauerhafte Einstellungen anschließend ein Spielprofil speichern. „★ Highlights“ speichert seine Auswahl separat.","Save a game profile afterwards to keep the position. Highlights preferences are saved separately.")));
        bool reload=false;
        var dialog=BuildDialog(Pick("Einrichtung   ·   Setup","Setup   ·   Einrichtung"),body,Pick("Speichern","Save"),()=>{
            if(testing)throw new IOException(Pick("Bitte die Prüfung abwarten.","Wait for the check to finish."));
            bool en=language.SelectedIndex==1;
            new LocalSetup(1,en,selected).Save();LocalSetup.Saved=true;
            if(changed||Media.BlockDefault){
                Media.BlockDefault=false;Media.Remembered=selected;Media.ToolFolder=selected?.Folder;reload=true;
            }
            LocalSetup.Warning=null;
            if(corner.IsChecked==true)markCorner=1;
            if(en!=English)MessageBox.Show(Window.GetWindow(body),en?"Restart the app to use English.":"Für Deutsch das Programm neu starten.","SaarOSS Game Capture");
        });
        dialog.Width=555;
        dialog.Closing+=(_,args)=>{if(testing)args.Cancel=true;};
        if(dialog.ShowDialog()==true){
            if(reload)_=Detect();
            else Note(Pick("Einrichtung gespeichert.","Setup saved."));
        }
    }
}
