using System.Windows;
using System.Windows.Controls;
using System.Net.Http;
using System.Text;
using static Game.Ui;
namespace Game;
sealed record ReleaseInfo(string Product,string Version,string Sha256){
    public const string Id="SaarOSS.GameCapture.win-x64";
    public const string Upgrade="{2411EAE8-1ACE-4CA4-97A6-A159A51B1B64}";
    public const string Endpoint="https://saaross.de/updates/game-capture/windows-x64.json";
    public static readonly System.Version Current=new(1,0,0);
    public static System.Version CheckVersion(string value){
        if(!System.Version.TryParse(value,out var v)||v.Build<0||v.Revision!=-1||v.Major>255||v.Minor>255||v.Build>65535||value!=v.ToString())throw new InvalidDataException("MSI version");
        return v;
    }
    public static string Digest(string text){
        text=text.Trim();
        if(text.Length!=64||!text.All(Uri.IsHexDigit))throw new InvalidDataException(Pick("64 Zeichen für SHA-256 erforderlich.","Enter the 64-character SHA-256 digest."));
        return text.ToUpperInvariant();
    }
    public static ReleaseInfo Parse(string data){
        var m=JsonSerializer.Deserialize<ReleaseInfo>(data);
        if(m==null||m.Product!=Id||m.Sha256==null)throw new InvalidDataException("Product");
        CheckVersion(m.Version);Digest(m.Sha256);return m;
    }
    public static async Task<ReleaseInfo> Online(){
        using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromSeconds(10),MaxResponseContentBufferSize=4096};
        return Parse(await http.GetStringAsync(Endpoint));
    }
    [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern uint MsiOpenDatabaseW(string file,IntPtr mode,out uint db);
    [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern uint MsiDatabaseOpenViewW(uint db,string query,out uint view);
    [DllImport("msi.dll")] static extern uint MsiViewExecute(uint view,uint param);
    [DllImport("msi.dll")] static extern uint MsiViewFetch(uint view,out uint record);
    [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern uint MsiRecordGetStringW(uint rec,uint field,StringBuilder buffer,ref uint size);
    [DllImport("msi.dll")] static extern uint MsiCloseHandle(uint handle);
    static void Ok(uint rc){if(rc!=0)throw new InvalidDataException("MSI "+rc);}
    static string Read(uint db,string key){
        Ok(MsiDatabaseOpenViewW(db,"SELECT "+(char)96+"Value"+(char)96+" FROM "+(char)96+"Property"+(char)96+" WHERE "+(char)96+"Property"+(char)96+"='"+key+"'",out uint view));
        try{
            Ok(MsiViewExecute(view,0));Ok(MsiViewFetch(view,out uint row));
            try{var s=new StringBuilder(512);uint n=512;Ok(MsiRecordGetStringW(row,1,s,ref n));return s.ToString();}
            finally{MsiCloseHandle(row);}
        }finally{MsiCloseHandle(view);}
    }
    internal static System.Version Inspect(string file,string expected){
        if(!Path.IsPathFullyQualified(file)||!file.EndsWith(".msi",StringComparison.OrdinalIgnoreCase)||file.StartsWith(@"\\")||
           new DriveInfo(Path.GetPathRoot(file)!).DriveType!=DriveType.Fixed||File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException(Pick("Lokales MSI erforderlich.","Select a local MSI."));
        if(Digest(expected)!=TrustedTools.Hash(file))throw new InvalidDataException(Pick("SHA-256 stimmt nicht überein.","SHA-256 mismatch."));
        Ok(MsiOpenDatabaseW(file,IntPtr.Zero,out uint db));
        try{
            if(!Read(db,"UpgradeCode").Equals(Upgrade,StringComparison.OrdinalIgnoreCase)||Read(db,"SAAROSS_PRODUCT")!=Id||
                Read(db,"Manufacturer")!="SaarOSS.de - Michael Nicola")throw new InvalidDataException(Pick("Anderes Produkt.","Different product."));
            return CheckVersion(Read(db,"ProductVersion"));
        }finally{MsiCloseHandle(db);}
    }
}
partial class Main {
    void UpdatesClick(object sender,RoutedEventArgs e){
        if(busy||session!=null||takingShot)return;
        var body=new StackPanel();
        body.Children.Add(LabelText(Pick("Installiert oder portabel   ·   1.0.0 RC1\nNur auf Klick fragt die App saaross.de nach der Version und der MSI-Prüfsumme. Es werden keine Aufnahmen, Profile oder Geräteinformationen übertragen.","Installed or portable   ·   1.0.0 RC1\nOnly on request, the app checks saaross.de for the version and MSI hash. It sends no recordings, profiles or device information.")));
        var online=new Button{Content=Pick("Online nach Updates suchen","Check online"),Margin=new Thickness(0,12,0,8)};
        body.Children.Add(online);
        var status=LabelText(ReleaseInfo.Endpoint);
        body.Children.Add(status);
        var website=new Button{Content="SaarOSS.de ↗",Margin=new Thickness(0,8,0,16)};
        body.Children.Add(website);
        body.Children.Add(LabelText(Pick("Lokales Update   ·   Nur die entpackte MSI aus vertrauenswürdiger Quelle verwenden. SHA-256 der MSI vom Herausgeber eintragen oder online abrufen. Die Prüfsumme der ZIP ist eine andere.","Local update   ·   Use a trusted, extracted MSI. Enter the publisher’s MSI SHA-256 or retrieve it online. The ZIP has a different hash.")));
        var hash=new TextBox{Background=Field(),Foreground=System.Windows.Media.Brushes.White,CaretBrush=System.Windows.Media.Brushes.White,BorderBrush=System.Windows.Media.Brushes.SlateGray,MinHeight=42,FontFamily=new System.Windows.Media.FontFamily("Consolas"),FontSize=12,MaxLength=128,Margin=new Thickness(0,8,0,10),Padding=new Thickness(6),TextWrapping=TextWrapping.Wrap};
        body.Children.Add(hash);
        body.Children.Add(LabelText(Pick("Die Installation aktualisiert die MSI-Version. Eine portable Kopie bleibt separat bestehen. Erst nach Bestätigung wird Game Capture geschlossen und Windows Installer gestartet.","Installation updates the installed version. A portable copy remains separate. Only after confirmation will Game Capture close and Windows Installer start.")));
        bool searching=false;
        website.Click+=(_,_)=>{try{Process.Start(new ProcessStartInfo("https://saaross.de/"){UseShellExecute=true});}catch(Exception ex){status.Text=ex.Message;}};
        online.Click+=async (_,_)=>{
            searching=true;online.IsEnabled=hash.IsEnabled=false;status.Text=Pick("Suche …","Checking …");
            try{
                var result=await ReleaseInfo.Online();
                if(ReleaseInfo.CheckVersion(result.Version)>ReleaseInfo.Current){
                    hash.Text=result.Sha256;
                    status.Text=Pick("Neue Version auf saaross.de erhältlich   ·   ","New version on saaross.de   ·   ")+result.Version;
                }else status.Text=Pick("Keine neuere Version gemeldet.","No newer version listed.");
            }catch{status.Text=Pick("Update-Liste noch nicht veröffentlicht oder nicht erreichbar. Lokale Prüfung ist möglich.","Update list not published or unavailable. You can still check a local MSI.");}
            finally{searching=false;online.IsEnabled=hash.IsEnabled=true;}
        };
        bool launch=false;
        var dialog=BuildDialog("Updates",body,Pick("MSI wählen und prüfen …","Select and check MSI …"),()=>{
            if(searching)throw new IOException(Pick("Bitte die Suche abwarten.","Wait for the check to finish."));
            string digest=ReleaseInfo.Digest(hash.Text);
            var pick=new Microsoft.Win32.OpenFileDialog{Filter="Windows Installer|*.msi",CheckFileExists=true};
            if(pick.ShowDialog(Window.GetWindow(body))!=true)throw new OperationCanceledException(Pick("Auswahl abgebrochen.","Selection cancelled."));
            using var guard=new FileStream(pick.FileName,FileMode.Open,FileAccess.Read,FileShare.Read);
            var v=ReleaseInfo.Inspect(pick.FileName,digest);
            if(v<=ReleaseInfo.Current)throw new IOException(Pick("Keine neuere Version. Installation gestoppt.","No newer version. Installation stopped."));
            if(MessageBox.Show(Window.GetWindow(body),Pick("Geprüft. Game Capture schließen und Installation starten?","Verified. Close Game Capture and start installation?")+"\n\n"+v+"\n"+pick.FileName,"SaarOSS Game Capture",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            var psi=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"msiexec.exe")){UseShellExecute=false};
            psi.ArgumentList.Add("/i");psi.ArgumentList.Add(pick.FileName);
            using var p=Process.Start(psi)??throw new IOException("Windows Installer");
            launch=true;
        });
        dialog.Width=550;dialog.ShowDialog();
        if(launch)Close();
    }
}
