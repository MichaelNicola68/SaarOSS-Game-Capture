using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Game;

sealed record GameLink(string Exe,string Profile){
    public override string ToString()=>Exe+"   →   "+Profile;
    public static string Key(string value){
        var s=value.Trim();
        if(s.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))s=s[..^4];
        if(s.Length is 0 or >180||s.IndexOfAny(Path.GetInvalidFileNameChars())>=0||s is "." or ".."||s!=s.Trim())
            throw new IOException("Bitte nur den Dateinamen der Spiel-EXE angeben.");
        return s+".exe";
    }
    public static GameLink[] Read(string path){
        if(!File.Exists(path))return [];
        if(new FileInfo(path).Length>131072)throw new IOException("Zuordnungen zu groß.");
        var list=JsonSerializer.Deserialize<GameLink[]>(File.ReadAllBytes(path))??throw new IOException("Leere Zuordnung.");
        if(list.Length>256||list.Any(x=>x==null||Key(x.Exe)!=x.Exe||string.IsNullOrWhiteSpace(x.Profile)||x.Profile.Length>48)||
            list.DistinctBy(x=>x.Exe,StringComparer.OrdinalIgnoreCase).Count()!=list.Length)
            throw new IOException("Ungültige Spielzuordnung.");
        return list;
    }
    public static void Write(string path,GameLink[] list){
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp=path+"."+Guid.NewGuid().ToString("N");
        try{
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write)){JsonSerializer.Serialize(f,list);f.Flush(true);}
            if(!Read(tmp).SequenceEqual(list))throw new IOException("Spielzuordnung nicht lesbar.");
            File.Move(tmp,path,true);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public static SavedGame? Match(GameLink[] links,IEnumerable<SavedGame> games,string exe){
        var link=links.SingleOrDefault(x=>string.Equals(x.Exe,exe,StringComparison.OrdinalIgnoreCase));
        if(link==null)return null;
        var found=games.Where(g=>g.Name==link.Profile).Take(2).ToArray();
        if(found.Length!=1)throw new IOException("Zugeordnetes Spielprofil fehlt oder ist doppelt. Bitte die Automatik prüfen.");
        return found[0];
    }
}
partial class Main {
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window,out uint process);
    static string LinkPath=>Path.Combine(Path.GetDirectoryName(shotConfig)!,"Spielautomatik.json");
    GameLink[] links=[];
    string? linkError,autoName;
    SavedGame? beforeAuto;
    void ReadLinks(){
        try{links=GameLink.Read(LinkPath);}
        catch(Exception ex){linkError=ex.Message;}
    }
    void AutoClick(object sender,RoutedEventArgs e){
        if(busy||session!=null)return;
        if(linkError!=null){MessageBox.Show(this,linkError+"\n"+LinkPath,"Spielautomatik deaktiviert");return;}
        var body=new StackPanel();
        var select=new ComboBox{ItemsSource=Games.Items.OfType<SavedGame>().ToArray(),Margin=new Thickness(0,6,0,14)};
        select.SelectedItem=Games.SelectedItem as SavedGame;
        if(select.SelectedIndex<0&&select.Items.Count>0)select.SelectedIndex=0;
        var box=new TextBox{MaxLength=184,Background=Field(),Foreground=Brushes.White,Padding=new Thickness(9,7,9,7),BorderBrush=Brushes.SlateGray,
            ToolTip="Spiel-EXE wählen oder Dateinamen eingeben",VerticalContentAlignment=VerticalAlignment.Center};
        var pick=new Button{Content="EXE wählen …",Margin=new Thickness(8,0,0,0)};
        pick.Click+=(_,_)=>{
            var dialog=new Microsoft.Win32.OpenFileDialog{Title="Spiel auswählen",Filter="Spielprogramm|*.exe",CheckFileExists=true};
            if(dialog.ShowDialog(Window.GetWindow(body))==true)box.Text=dialog.SafeFileName;
        };
        var line=new DockPanel{Margin=new Thickness(0,6,0,12)};
        DockPanel.SetDock(pick,Dock.Right);line.Children.Add(pick);line.Children.Add(box);
        var list=new ComboBox{ItemsSource=links,Margin=new Thickness(0,6,0,8)};
        var remove=new CheckBox{Content="Ausgewählte Zuordnung entfernen",Foreground=Brushes.White,IsEnabled=links.Length>0,Margin=new Thickness(0,4,0,12)};
        if(links.Length>0)list.SelectedIndex=0;
        remove.Checked+=(_,_)=>line.IsEnabled=select.IsEnabled=false;
        remove.Unchecked+=(_,_)=>line.IsEnabled=select.IsEnabled=true;
        body.Children.Add(LabelText("Zuerst ein Spielprofil speichern. Die Zuordnung gilt beim Start mit Strg + Alt + F9, wenn das Spiel im Vordergrund ist. Ein laufendes Replay behält sein Profil."));
        body.Children.Add(LabelText("\nSpielprogramm   ·   z. B. Diablo IV.exe oder bf6.exe"));
        body.Children.Add(line);body.Children.Add(LabelText("Profil für dieses Spiel"));body.Children.Add(select);
        body.Children.Add(LabelText("Vorhandene Zuordnungen"));body.Children.Add(list);body.Children.Add(remove);
        body.Children.Add(LabelText("Nur der EXE-Name zählt. Die App startet kein Spiel. Gleichnamige Programme verwenden dasselbe Profil. Ein ausgeschaltetes Mikrofon bleibt aus. Nach Sitzungsende kehrt deine Auswahl zurück."));
        Dialog("Spielautomatik",body,"Übernehmen",()=>{
            GameLink[] next;
            if(remove.IsChecked==true&&list.SelectedItem is GameLink old)next=links.Where(x=>x!=old).ToArray();
            else{
                if(select.SelectedItem is not SavedGame game)throw new IOException("Bitte zuerst ein Profil speichern und auswählen.");
                string key=GameLink.Key(box.Text);
                var existing=links.FirstOrDefault(x=>x.Exe.Equals(key,StringComparison.OrdinalIgnoreCase));
                if(existing!=null&&existing.Profile!=game.Name&&MessageBox.Show(Window.GetWindow(body),existing+"\nDurch „"+game.Name+"“ ersetzen?",
                    "Zuordnung ändern",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                next=[..links.Where(x=>x!=existing),new(key,game.Name)];
            }
            GameLink.Write(LinkPath,next);links=next;Refresh();Note("Spielautomatik gespeichert.");
        });
    }
    string? ForegroundExe(){
        if(links.Length==0&&visionMode!=GameVision.Foreground)return null;
        try{
            GetWindowThreadProcessId(GetForegroundWindow(),out var pid);
            if(pid==0||pid==Environment.ProcessId)return null;
            using var p=Process.GetProcessById((int)pid);
            return p.ProcessName+".exe";
        }catch{return null;}
    }
    void UseGame(string? exe){
        if(exe==null||GameLink.Match(links,Games.Items.OfType<SavedGame>(),exe) is not SavedGame game)return;
        beforeAuto=SnapshotGame("Vorher");
        var safe=game with{Microphone=game.Microphone&&Mic.IsChecked==true};
        LoadGame(safe);
        autoName=game.Name+(game.Microphone&&!safe.Microphone?"  ·  Mikrofon bleibt aus":"");
        Refresh();
    }
    void RestoreGame(){
        if(beforeAuto==null)return;
        var previous=beforeAuto;
        beforeAuto=null;autoName=null;
        LoadGame(previous);
    }
    void AutoStateText(){
        AutoState.Text=autoName!=null?"Aktiv   ·   "+autoName:linkError!=null?"Zuordnungen nicht lesbar":links.Length==0?"Über „Automatik …“ ein Spiel zuordnen":links.Length==1?links[0].ToString():$"{links.Length} Zuordnungen   ·   Start im Spiel mit Strg + Alt + F9";
        AutoState.ToolTip=linkError??(links.Length>0?string.Join("\n",links.Select(x=>x.ToString())):AutoState.Text);
    }
}
