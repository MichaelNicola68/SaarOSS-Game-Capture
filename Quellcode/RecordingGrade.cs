using System.Windows;
using System.Windows.Media;
namespace Game;
static class RecordingGrade {
    public const string Prefix="Aufnahmecheck   ·   ";
    public static string Summary(Film f,PerformancePoint[] data,bool quiet=false,int lateAudio=0){
        double fps=f.VideoSeconds>0?f.Frames/f.VideoSeconds:0;
        var text=new List<string>();
        bool check=quiet||lateAudio>0;
        bool measured=data.Length>0&&fps>0;
        if(measured){
            double rate=data.Sum(p=>(long)p.Late)*100d/(data.Length*fps);
            int slow=data.Count(p=>p.Late>fps*.1);
            check|=rate>=2||slow*20>=data.Length;
            text.Add($"{rate:F2} % verspätet");
            if(slow>0)text.Add($"{slow} s auffällig");
        }
        if(!f.Sound)text.Add("ohne Ton");
        else if(quiet)text.Add("kein Tonpegel");
        else if(f.VideoSeconds>0&&f.AudioSeconds>0){
            double delta=Math.Abs(f.VideoSeconds-f.AudioSeconds)*1000;
            check|=delta>100;
            text.Add($"Spurdifferenz {delta:F0} ms");
        }else text.Add("Tondauer fehlt");
        if(lateAudio>0)text.Add($"{lateAudio} späte Tonpakete");
        return Prefix+(check?"Prüfen":!measured?"Keine Bildmessung":slowOrLate()?"Gut mit Hinweisen":"Unauffällig")+"   ·   "+string.Join("   ·   ",text);
        bool slowOrLate()=>data.Any(p=>p.Late>fps*.1)||data.Sum(p=>(long)p.Late)>=.005*data.Length*fps;
    }
}
partial class Main {
    void ShowGrade(string? report){
        var line=report?.Split('\n',15).FirstOrDefault(s=>s.StartsWith(RecordingGrade.Prefix,StringComparison.Ordinal))?.Trim();
        if(line is not {Length:>0 and <260}){RatingLine.Visibility=Visibility.Collapsed;return;}
        RatingLine.Text=Ui.English?line.Replace("Aufnahmecheck","Capture check").Replace("Prüfen","Review").Replace("Keine Bildmessung","No frame timing").Replace("Unauffällig","No issues detected").Replace("Gut mit Hinweisen","Good with notes").Replace("verspätet","late").Replace("auffällig","flagged").Replace("Spurdifferenz","Track length difference").Replace("ohne Ton","no audio").Replace("kein Tonpegel","no signal").Replace("späte Tonpakete","late audio packets"):line;RatingLine.Visibility=Visibility.Visible;
        RatingLine.Foreground=line.Contains("Prüfen")?Brushes.LightSalmon:line.Contains("Keine Bildmessung")?Brushes.LightSteelBlue:Brushes.Aquamarine;
    }
}
