using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace Game;
partial class Gallery {
    internal async Task VerifyView(){
        var waiting=Stopwatch.StartNew();
        async Task Until(Func<bool> cond,string stage){
            while(!cond()){
                if(waiting.Elapsed.TotalSeconds>55)throw new IOException(stage+" "+Message.Text);
                await Task.Delay(130);
            }
        }
        await Until(()=>Library.Items.Count>0,"Videoliste");
        var entry=Library.Items.OfType<ListBoxItem>().FirstOrDefault(i=>i.Tag is string path&&System.IO.Path.GetFileName(path).StartsWith("Aufnahme-")&&ClipReport.Read(path)?.Contains("\n~ ")==true)
            ??throw new IOException("Erst --creatortest creatortest ausführen.");
        Library.SelectedItem=entry;Library.ScrollIntoView(entry);
        await Until(()=>file!=null&&Picture.Source!=null&&series.Length>0&&marks.Count>0&&loading==null,"Bild und Messwerte");
        if(string.IsNullOrEmpty(encoder))throw new IOException("Kein Export-Encoder");
        Stars.SelectedIndex=1;
        if(Index!=marks.First())throw new IOException("Sprung zur Markierung");
        await Until(()=>still==null,"Markenvorschau");
        SetIn(this,new());Seek.Value+=30;SetOut(this,new());
        if(last-first!=30)throw new IOException("Schnittbereich");
        ToggleStar(this,new());
        if(marks.Count!=2)throw new IOException("Markieren");
        await Until(()=>still==null,"Schnittvorschau");
        ScanClick(this,new());
        await Until(()=>export==null,"Szenensuche");
        if(marks.Count!=2||mode!=GameVision.Battlefield||labels.Count!=0)throw new IOException("Fehler bei der Negativprobe");
        if(!Evaluate(movie!,series).Contains("Messsekunden"))throw new IOException("Qualitätsprüfung");
        var surface=(FrameworkElement)this;
        var bmp=new RenderTargetBitmap((int)surface.ActualWidth,(int)surface.ActualHeight,96,96,PixelFormats.Pbgra32);
        bmp.Render(surface);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
        using(var target=new FileStream("Galerie-"+Guid.NewGuid().ToString("N")[..8]+".png",FileMode.CreateNew))png.Save(target);
        ChartMode.SelectedIndex=1;ChartMode.SelectedIndex=0;
        sound=false;
        Seek.Value=0;
        TogglePlay(this,new());
        await Until(()=>Index>5,"Videowiedergabe");
        Stop();
        File.WriteAllText("Galerietest-"+Guid.NewGuid().ToString("N")[..8]+".txt","Liste und Vorschaubilder, Wiedergabe ohne Ton, Markierung, Sprung, Schnittgrenzen, Leistungskurve, Qualität und Szenensuche ohne Fehlmarkierung OK");
    }
}

partial class Main {
    async Task VerifyAutomaticExport(){
        var oldFolder=folder;
        var oldBusy=busy;
        try{
            folder=Path.GetFullPath("creatortest");
            string input=Directory.EnumerateFiles(folder,"Aufnahme-*.mp4").First();
            string[] Outputs()=>Directory.GetFiles(Path.Combine(folder,"Clips"),"Highlight-*.mp4");
            string[] old=Outputs();
            byte[] HashFile(){using var file=File.OpenRead(input);return System.Security.Cryptography.SHA256.HashData(file);}
            var initial=HashFile();
            var film=(await Media.Probe(input)) with{Report=ClipReport.Read(input)};
            QueueHighlights(film);
            if(pendingClips.Count!=0)throw new IOException("Standardoption für Highlights");
            autoHighlights=true;busy=true;
            QueueHighlights(film);await FlushHighlights();
            string clip=Outputs().Except(old).Single();
            var target=await Media.Probe(clip);
            if(target.AudioTracks!=2||target.Frames!=film.Frames||!initial.SequenceEqual(HashFile()))throw new IOException("Highlight oder Original");
            File.WriteAllText("Automatik-"+Guid.NewGuid().ToString("N")[..8]+".txt","Standard aus. Nach Aktivierung ein Clip, an die Grenzen der kurzen Testaufnahme angepasst. Beide Tonspuren vorhanden. SHA-256 des Originals unverändert.");
        }finally{autoHighlights=false;busy=oldBusy;folder=oldFolder;Refresh();}
    }
}
