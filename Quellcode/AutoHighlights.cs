using System.Windows;
using System.Windows.Controls;
namespace Game;
partial class Main {
    bool autoHighlights,saveDetected;
    GameVision visionMode;
    int preSeconds=15,postSeconds=5;
    CancellationTokenSource? cutting;
    readonly List<string> pendingClips=[];
    static readonly int[] windows=HighlightSettings.Seconds;
    void HighlightsClick(object sender,RoutedEventArgs e){
        if(cutting!=null){cutting.Cancel();return;}
        if(busy||session!=null)return;
        var body=new StackPanel();
        var enable=Option("Markierte Szenen nach der Sitzung exportieren",autoHighlights);
        body.Children.Add(LabelText("Lokale Bilderkennung   ·   Testfunktion"));
        var vision=Choices(["Aus","Battlefield 6   ·   Abschusssymbole","Diablo IV   ·   Massaker-Serie (DE)","Automatisch   ·   Start per Strg + Alt + F9"],(int)visionMode);
        body.Children.Add(vision);
        var replay=Option("Bei reinem Replay erkannte Szenen sichern",saveDetected);
        body.Children.Add(replay);
        body.Children.Add(LabelText("DirectX ohne Mauszeiger. „Automatisch“ prüft den EXE-Namen bei Strg + Alt + F9. Für Replay oder Start per Klick das Spiel direkt wählen. Die Erkennung setzt Marken in der Aufnahme. Bei reinem Replay wird auf Wunsch der ganze Puffer nach dem Ereignis als MP4 gesichert. Erkennungsfehler sind möglich.\n"));
        body.Children.Add(enable);
        body.Children.Add(LabelText(Ui.English?"Save detected and manually marked events (Ctrl + Alt + F8) as MP4 clips when the session ends. Stop replay as well. Original videos stay intact.\n\nLead-in":"Erkannte und mit Strg + Alt + F8 markierte Stellen aus Live-Aufnahmen automatisch als eigene MP4-Dateien speichern. Bei aktivem Replay wartet der Export bis zum Ende der Sitzung. Die Originale bleiben erhalten.\n\nVorlauf"));
        var labels=windows.Select(n=>n+" Sekunden").ToArray();
        var before=Choices(labels,Array.IndexOf(windows,preSeconds));
        var after=Choices(labels,Array.IndexOf(windows,postSeconds));
        body.Children.Add(before);body.Children.Add(LabelText("Nachlauf"));body.Children.Add(after);
        body.Children.Add(LabelText("Spiel, Export, Replay-Automatik und Zeiten bleiben nach einem Neustart gespeichert. Der Export beansprucht GPU und Speicherplatz. Die Clips liegen im Unterordner „Clips“. Mit Strg + Alt + F9 kannst du den Export abbrechen. Einzelne gespeicherte Replays lassen sich in der Galerie schneiden."));
        Dialog("Highlights",body,"Speichern",()=>{
            var selected=(GameVision)vision.SelectedIndex;
            var settings=new HighlightSettings(1,selected,enable.IsChecked==true,selected!=GameVision.Off&&replay.IsChecked==true,windows[before.SelectedIndex],windows[after.SelectedIndex]);
            if(!preview)settings.Save(HighlightPath);
            SetHighlightSettings(settings);configIssue=null;
            Refresh();Note((visionMode==GameVision.Off?"":EventInfo.Game(visionMode)+" aktiv. ")+(autoHighlights?$"Automatischer Export aktiviert   ·   {preSeconds} s davor, {postSeconds} s danach":"Automatischer Export aus."));
        });
    }
    void QueueHighlights(Film film){
        if(autoHighlights&&film.Report!=null&&Path.GetFileName(film.Path).StartsWith("Aufnahme-")&&ClipReport.Indices(film.Report,film.Frames).Length>0)
            pendingClips.Add(film.Path);
    }
    async Task FlushHighlights(){
        if(pendingClips.Count==0)return;
        var queue=pendingClips.ToArray();pendingClips.Clear();
        using var cts=new CancellationTokenSource();cutting=cts;Refresh();
        int done=0;
        try{
            foreach(string path in queue){
                var source=await Task.Run(()=>FrameFile.Open(path),cts.Token);
                string codec=ClipExport.Choose(pc!.Codecs,source.Width);
                if(codec=="")throw new IOException("Kein passender Export-Encoder.");
                int[] stars=ClipReport.Indices(ClipReport.Read(path)??throw new IOException("Bericht fehlt."),source.Count);
                foreach(int star in stars){
                    cts.Token.ThrowIfCancellationRequested();
                    var cut=Cut.Around(source,star,preSeconds,postSeconds);
                    Note($"Exportiere Highlight {done+1}   ·   {source.Position(star)}   ·   Abbruch mit Strg + Alt + F9");
                    await Task.Run(()=>ClipExport.Save(source,cut,Path.Combine(folder,"Clips"),codec,stars,true,cts.Token));
                    done++;
                }
            }
            Note($"Aufnahme gesichert   ·   {done} Highlights im Clip-Ordner.");
        }catch(OperationCanceledException){Note($"Export abgebrochen. {done} fertige Clips und Originalaufnahmen bleiben erhalten.");}
        catch(Exception ex){
            if(preview)throw;
            RestoreWindow();Note("Aufnahme gesichert. Highlight-Export unterbrochen. "+ex.Message);
            MessageBox.Show(this,notice+"\nErneut über „Galerie & Schnitt“ möglich.","Highlight-Export");
        }finally{cutting=null;Refresh();}
    }
}
