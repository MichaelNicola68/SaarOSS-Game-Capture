using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Screen=System.Windows.Forms.Screen;

namespace Game;

partial class Main {
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint h,out HudRect bounds);
    [StructLayout(LayoutKind.Sequential)] struct HudRect { public int Left,Top,Right,Bottom; }
    const int TopmostStyle=0x8,NoActivateStyle=0x08000000,TransparentStyle=0x20;
    const uint KeepSizeAndFocus=0x0001|0x0010|0x0200;
    nint hudForeground;
    long nextHudReview;
    bool repositionAfterSwitch,positionWarning;
    LoadMeter? previewMeter;

    // A selected output belongs only to the status window. Never change the
    // capture adapter, monitor selection, source rectangle or recording profile.
    string? SelectedHudDevice=>(HudDisplay.SelectedItem as ComboBoxItem)?.Tag as string;
    void FillHudDisplays(string? selected){
        var items=new List<ComboBoxItem>{
            new(){Content=Ui.T("Spielmonitor"),ToolTip="Folgt dem gewählten Aufnahmebildschirm"}
        };
        for(int i=0;i<screens.Length;i++){
            var s=screens[i];
            items.Add(new ComboBoxItem{Content=$"Monitor {i+1}",Tag=s.DeviceName,
                ToolTip=Machine.ScreenLabel(s)});
        }
        HudDisplay.ItemsSource=items;
        HudDisplay.SelectedIndex=Math.Max(0,items.FindIndex(it=>it.Tag as string==selected));
        HudDisplay.IsEnabled=screens.Length>1;
        PositionHud(true);
    }
    void HudDisplayChanged(object sender,SelectionChangedEventArgs e){
        if(HudDisplay.SelectedIndex>=0)PositionHud(true);
    }
    Screen? HudTarget(){
        var available=Screen.AllScreens;
        var name=SelectedHudDevice;
        var source=Displays.SelectedIndex>=0&&Displays.SelectedIndex<screens.Length
            ?screens[Displays.SelectedIndex].DeviceName:null;
        return available.FirstOrDefault(s=>s.DeviceName==name)
            ??available.FirstOrDefault(s=>s.DeviceName==source)
            ??available.FirstOrDefault(s=>s.Primary)??available.FirstOrDefault();
    }
    void StopPreviewMeter(){
        previewMeter?.Dispose();
        previewMeter=null;
    }
    void UpdatePreviewMeter(){
        if(session!=null||hud?.IsVisible!=true||areaWait!=null||closing||quit){
            StopPreviewMeter();
            return;
        }
        if(previewMeter==null&&pc!=null&&Displays.SelectedIndex>=0)
            previewMeter=new LoadMeter(pc.Attached(screens[Displays.SelectedIndex].DeviceName)?.Luid??0);
    }
    void PositionHud(bool force){
        if(hud?.IsVisible!=true||closing||quit)return;
        var handle=new WindowInteropHelper(hud).Handle;
        if(handle==0)return;
        var front=GetForegroundWindow();
        bool changed=front!=hudForeground;
        long now=Environment.TickCount64;
        if(!force&&!changed&&now<nextHudReview)return;
        hudForeground=front;
        bool repeat=repositionAfterSwitch;
        repositionAfterSwitch=changed;
        nextHudReview=now+(changed?650:2000);
        var target=HudTarget();
        if(target==null)return;
        bool measured=GetWindowRect(handle,out var pos);
        int width=measured?pos.Right-pos.Left:0,height=measured?pos.Bottom-pos.Top:0;
        var (x,y)=Anchor(target.Bounds,width,height,hudCorner,hudInset,hudX,hudY);
        bool inPlace=measured&&pos.Left==x&&pos.Top==y;
        bool top=(GetWindowLong(handle,-20)&TopmostStyle)!=0;
        // Allow fullscreen transitions time to settle. Avoid reordering the
        // window on every timer tick and never activate or focus it.
        bool competing=front!=0&&front!=handle&&(GetWindowLong(front,-20)&TopmostStyle)!=0
            &&GetWindowRect(front,out var other)&&other.Left<=x&&other.Top<=y
            &&other.Right>x&&other.Bottom>y;
        if(!force&&!changed&&!repeat&&inPlace&&top&&!competing)return;
        bool ok=SetWindowPos(handle,new IntPtr(-1),x,y,0,0,KeepSizeAndFocus);
        if(!ok&&!positionWarning)Note("Overlay konnte nicht platziert werden. Anderen Monitor oder randlosen Fenstermodus wählen.");
        positionWarning=!ok;
    }

    // Exercised by --vorschau with the actual WPF window, no screen capture.
    async Task CheckHudPreview(){
        var original=GetProfile();
        var handle=new WindowInteropHelper(hud!).Handle;
        var lines=new List<string>();
        void Require(bool ok,string text){
            lines.Add((ok?"OK  ":"Fehler  ")+text);
            if(!ok)throw new IOException(text);
        }
        try{
            await Task.Delay(1500);
            RenderHud();
            Require(hudText.Text.Contains("RAM ")&&hudText.Text.Contains("GiB"),"RAM im Overlay");
            hudMetrics=8;hudOpacity=45;ApplyHudStyle();
            Require(hudText.Text.Contains("RAM ")&&!hudText.Text.Contains("GPU ")&&hud?.Content is Border { Background: System.Windows.Media.SolidColorBrush {Color.A:115}},"Auswahl und Deckkraft");
            hudMetrics=63;hudOpacity=90;ApplyHudStyle();
            Require(hudText.Text.Contains("CPU ")&&hudText.Text.Contains("GPU ")&&hudText.Text.Contains("VRAM ")&&!hudText.Text.Contains("CPU …"),"Live-Werte ohne Aufnahme");
            int required=TopmostStyle|NoActivateStyle|TransparentStyle;
            Require((GetWindowLong(handle,-20)&required)==required,"Vordergrund, Klickdurchleitung und Fokus");
            for(int i=screens.Length;i>=0;i--){
                HudDisplay.SelectedIndex=i;
                await Task.Delay(180);
                var monitor=screens[i==0?Displays.SelectedIndex:i-1];
                var b=monitor.Bounds;
                Require(GetWindowRect(handle,out var p)&&p.Left==b.Left+22&&p.Top==b.Top+22,"Position "+(i==0?"Spielmonitor":$"Monitor {i}"));
                Require(GetProfile()==original,"Unveränderte Aufnahmequelle");
            }
            var before=GetForegroundWindow();
            SetWindowPos(handle,new IntPtr(-2),120,160,0,0,KeepSizeAndFocus);
            nextHudReview=0;
            PositionHud(false);
            await Task.Delay(130);
            var expected=screens[Displays.SelectedIndex].Bounds;
            Require((GetWindowLong(handle,-20)&TopmostStyle)!=0&&GetWindowRect(handle,out var r)
                &&r.Left==expected.Left+22&&r.Top==expected.Top+22,"Wiederherstellung nach Positions- und Rangverlust");
            Require(GetForegroundWindow()!=handle||before==handle,"Kein Fokuswechsel zum Overlay");
        }finally{
            File.WriteAllLines("Overlaytest-"+Guid.NewGuid().ToString("N")[..8]+".txt",lines);
        }
    }
}
