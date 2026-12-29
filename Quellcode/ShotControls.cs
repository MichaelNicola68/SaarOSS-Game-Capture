using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
namespace Game;
partial class Main {
    static readonly string shotConfig=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SaarOSS","Game Capture","Screenshot-Taste.txt");
    ShotKey shotKey;
    int shotId;
    bool bindingShot,takingShot;
    DateTime shotNotice;
    string shotHud="";
    void ShotStatus(string message,bool error=false){
        ShotInfo.Text=message;
        ShotInfo.ToolTip=message;
        ShotInfo.Foreground=error?Brushes.LightSalmon:(Brush)FindResource("dim");
    }
    void InitShot(){
        try{
            var key=preview?ShotKey.Default:ShotKey.Load(shotConfig);
            if(preview){ShotLabel.Text=key.Label;return;}
            BindShot(key,false);
        }catch(Exception e){ShotStatus(e.Message,true);}
    }
    int RegisterShot(int id,ShotKey key){
        if(RegisterHotKey(hwnd,id,0x4000|key.Mod,key.Vk))return 0;
        int code=Marshal.GetLastWin32Error();
        return code==0?-1:code;
    }
    void BindShot(ShotKey key,bool persist,Func<int,ShotKey,int>? register=null,Action<int>? release=null){
        register??=RegisterShot;
        release??=id=>UnregisterHotKey(hwnd,id);
        if(!key.Valid){ShotStatus("Taste reserviert. Bitte eine andere wählen.",true);return;}
        bool change=key!=shotKey;
        bool freeStar=change&&shotKey==new ShotKey(3,0x77);
        int next=shotId==273?274:273;
        if(change&&!key.Off){
            int code=register(next,key);
            if(code!=0){
                ShotStatus(code switch{
                    1409=>key.Label+" ist belegt. Bitte eine andere Taste wählen.",
                    5=>"Windows verweigert den Zugriff auf "+key.Label+".",
                    _=>key.Label+" nicht verfügbar. Windows-Fehler "+code+"."
                },true);
                return;
            }
        }
        try{
            if(persist)key.Save(shotConfig);
        }catch(Exception e){
            if(change&&!key.Off)release(next);
            ShotStatus("Taste konnte nicht gespeichert werden. "+e.Message,true);return;
        }
        if(change){
            if(shotId!=0)release(shotId);
            shotId=key.Off?0:next;
            shotKey=key;
            if(freeStar&&!preview)HighlightBtn.Content=RegisterHotKey(hwnd,276,0x4003,0x77)?"★  Highlight   ·   Strg + Alt + F8":"★  Highlight   ·   Taste belegt";
        }
        ShotLabel.Text=key.Label;
        ShotStatus(key.Off?"Tastenkürzel deaktiviert":"PNG  ·  Originalauflösung");
    }
    void EndBinding(){
        if(!bindingShot)return;
        bindingShot=false;
        BindButton.Content="Taste ändern";
        ShotStatus(shotKey.Off?"Tastenkürzel deaktiviert":"PNG  ·  Originalauflösung");
    }
    void ChangeShot(object sender,RoutedEventArgs e){
        if(bindingShot){EndBinding();return;}
        BindButton.Focus();
        bindingShot=true;
        BindButton.Content="Abbrechen";
        ShotStatus("Taste drücken  ·  Esc zurück  ·  Rücktaste aus");
    }
    void ShotKeyDown(object sender,KeyEventArgs e){
        if(!bindingShot)return;
        e.Handled=true;
        if(e.IsRepeat)return;
        var k=e.Key==Key.System?e.SystemKey:e.Key;
        if(k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)return;
        EndBinding();
        if(k==Key.Escape)return;
        if(k==Key.Back||k==Key.Delete){BindShot(default,true);return;}
        var key=new ShotKey((uint)Keyboard.Modifiers,(uint)KeyInterop.VirtualKeyFromKey(k));
        if(key==new ShotKey(3,0x77)){ShotStatus("Strg + Alt + F8 ist für Highlights reserviert.",true);return;}
        if(!key.Valid||key.Off){
            ShotStatus("Bitte freie F-Taste oder z. B. Strg + Umschalt + S wählen.",true);return;
        }
        BindShot(key,true);
    }
    async void TakeShot(){
        if(takingShot||closing||quit||Displays.SelectedIndex<0||bindingShot)return;
        takingShot=true;
        try{
            CheckMonitor();
            var screen=screens[Displays.SelectedIndex];
            var area=Screenshots.Area(screen.Bounds,Crop.SelectedIndex);
            var target=folder;
            bool auto=Automatic,smart=SmartArea;
            var saved=await Task.Run(()=>Screenshots.Capture(target,area,auto,smart));
            shotHud="  ✓ PNG";
            ShotStatus($"PNG gespeichert  ·  {saved.Size.Width} × {saved.Size.Height}");
            ShotInfo.ToolTip=saved.Path;
        }catch(Exception ex){
            shotHud="  PNG fehlgeschlagen";
            ShotStatus("Screenshot fehlgeschlagen. "+ex.Message,true);
        }finally{
            takingShot=false;
            shotNotice=DateTime.UtcNow.AddSeconds(2);
            if(hud?.IsVisible==true)Refresh();
        }
    }
    void OpenShots(object sender,RoutedEventArgs e)=>Explorer(false,Screenshots.DirectoryFor(folder));
}
