using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Interop;
namespace Game;
partial class Main {
    // All images are generated here. No desktop or keyboard input is read.
    public static int ShotTests(string folder){
        Directory.CreateDirectory(folder);
        string log=Path.Combine(folder,"Bildtest-"+Guid.NewGuid().ToString("N")+".txt");
        void Report(string message)=>File.AppendAllText(log,message+Environment.NewLine);
        void Require(bool ok,string test){if(!ok)throw new IOException(test);}
        try{
            GameArea.Verify();
            Report("Randprüfung, Intro, Vollbild, Ecken, Warteprofil und Skalierung OK");
            var screen=new Rectangle(-5120,-20,5120,1440);
            Require(Screenshots.Area(screen,0)==screen&&Screenshots.Area(screen,4)==screen,"Vollbild");
            Require(Screenshots.Area(screen,5)==new Rectangle(-4720,-20,4320,1440),"3:1");
            Require(Screenshots.Area(screen,1)==new Rectangle(-3840,-20,2560,1440),"16:9");
            Require(Screenshots.Area(screen,2).X==-5120 && Screenshots.Area(screen,3).Right==0,"Links/Rechts");
            Report("Bildbereiche und negative Bildschirmkoordinaten OK");
            using(var frame=new Bitmap(5120,1440,PixelFormat.Format32bppRgb)){
                using(var g=Graphics.FromImage(frame)){
                    g.Clear(Color.Black);
                    g.FillRectangle(Brushes.Teal,400,0,4320,1440);
                    g.FillRectangle(Brushes.DarkOrange,400,0,20,20);
                }
                var full=Screenshots.Save(folder,frame,false);
                var cut=Screenshots.Save(folder,frame,true);
                using var a=new Bitmap(full.Path);
                using var b=new Bitmap(cut.Path);
                Require(a.Size==screen.Size && a.GetPixel(0,0).ToArgb()==Color.Black.ToArgb(),"Vollbild-PNG");
                Require(b.Size==new Size(4320,1440)&&b.GetPixel(0,0).ToArgb()==Color.DarkOrange.ToArgb()
                    &&b.GetPixel(4319,1439).ToArgb()==Color.Teal.ToArgb(),"Zuschnitt oder Transparenz");
                Require(a.RawFormat.Guid==ImageFormat.Png.Guid&&b.RawFormat.Guid==ImageFormat.Png.Guid,"PNG");
                Require(!Directory.EnumerateFiles(Screenshots.DirectoryFor(folder),"*.tmp").Any(),"Temporäre Datei");
                Report($"PNG erneut geöffnet, Pixel geprüft. {a.Width} × {a.Height} und {b.Width} × {b.Height} OK");
            }
            var keyFile=Path.Combine(folder,Guid.NewGuid().ToString("N")+".txt");
            Require(ShotKey.Load(keyFile).Label=="F10"&&ShotKey.Default.Valid,"F10");
            foreach(uint key in new uint[]{0x78,0x79,0x7A})Require(!new ShotKey(3,key).Valid,"Reservierte Taste");
            Require(!new ShotKey(0,0x41).Valid&&!new ShotKey(0,0x7B).Valid&&!new ShotKey(4,0x57).Valid,"Sperrliste");
            foreach(var key in new ShotKey[]{new(6,0x53),default,ShotKey.Default}){
                key.Save(keyFile);
                Require(ShotKey.Load(keyFile)==key,"Einstellungen");
            }
            Report("F10, Kombinationen, reservierte Tasten, Speichern und Deaktivieren OK");
            var test=new Main(true);
            _=new WindowInteropHelper(test).EnsureHandle();
            try{
                var first=new ShotKey(6,0x86);
                var second=new ShotKey(6,0x87);
                var held=new Dictionary<int,ShotKey>();
                int SimRegister(int id,ShotKey key){
                    if(held.ContainsValue(key))return 1409;
                    held.Add(id,key);return 0;
                }
                void SimRelease(int id)=>held.Remove(id);
                test.BindShot(first,false,SimRegister,SimRelease);
                held[275]=second;
                test.BindShot(second,false,SimRegister,SimRelease);
                Require(test.shotKey==first && test.ShotInfo.Text.Contains("belegt")&&held.ContainsValue(first),"Konflikt");
                held.Remove(275);
                test.BindShot(second,false,SimRegister,SimRelease);
                Require(test.shotKey==second&&held.Count==1&&!held.ContainsValue(first),"Wechsel");
                test.BindShot(default,false,SimRegister,SimRelease);
                Require(test.shotId==0 && held.Count==0,"Freigabe");
                Report("Simulierte Doppelbelegung, Wechsel und Freigabe OK");
                int probe=test.RegisterShot(275,second);
                if(probe==0){
                    test.BindShot(first,false);
                    Require(test.shotKey==first,"Testtaste Strg + Umschalt + F23 nicht verfügbar");
                    test.BindShot(second,false);
                    Require(test.shotKey==first,"Windows-Konflikt");
                    UnregisterHotKey(test.hwnd,275);
                    test.BindShot(second,false);
                    Require(test.shotKey==second,"Windows-Wechsel");
                    test.BindShot(default,false);
                    Require(test.shotId==0&&test.RegisterShot(275,second)==0,"Windows-Freigabe");
                    Report("Windows-Hotkeys OK");
                }else Report("Windows-Hotkeytest übersprungen. Fehler "+probe);
            }finally{
                UnregisterHotKey(test.hwnd,275);
                test.quit=true;test.Close();
            }
            Report("OK");return 0;
        }catch(Exception e){Report(e.ToString());return 1;}
    }
}
