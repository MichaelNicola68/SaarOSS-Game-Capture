using System.Text;
namespace Game;
static class EventInfo {
    internal static string Game(GameVision g)=>g switch{GameVision.Battlefield=>"BF6",GameVision.Diablo=>"Diablo IV",GameVision.Foreground=>"Auto F9",_=>""};
    internal static GameVision Resolve(GameVision choice,string? file)=>choice!=GameVision.Foreground?choice:file?.ToLowerInvariant() switch{
        "bf6.exe" or "battlefield6.exe"=>GameVision.Battlefield,
        "diablo iv.exe" or "diabloiv.exe"=>GameVision.Diablo,
        _=>GameVision.Off
    };
    internal static GameVision Mode(string report)=>report.Contains("\nSpielerkennung   BF6")?GameVision.Battlefield:
        report.Contains("\nSpielerkennung   Diablo IV")?GameVision.Diablo:GameVision.Off;
    internal static void Append(StringBuilder b,GameVision g,IEnumerable<Moment> moments){
        if(g==GameVision.Off)return;
        b.AppendLine("Spielerkennung   "+Game(g));
        foreach(var m in moments)b.AppendLine($"+ {m.Index} | {m.Count} | {m.Name}");
    }
    internal static Dictionary<int,Moment> Parse(string report,int count){
        Dictionary<int,Moment> result=[];
        foreach(var line in report.Split('\n')){
            if(!line.StartsWith("+ "))continue;
            var a=line[2..].Split('|');
            if(a.Length==3&&int.TryParse(a[0],out int n)&&n>=0&&n<count&&int.TryParse(a[1],out int k)&&k is >=0 and <=32)
                result[n]=new(n,k,k>0&&a[2].Contains("Kopf",StringComparison.Ordinal));
            if(result.Count>=10000)break;
        }
        return result;
    }
}
sealed partial class Session {
    readonly SortedDictionary<int,Moment> detected=[];
    internal Moment? Recent;
    int due=-1;
    public bool PendingReplay=>due>=0;
    internal bool Due(int delay)=>due>=0&&open>=due+Math.Min(delay,Math.Max(1,Settings.Seconds-4));
    internal void Acknowledge()=>due=-1;
    internal void OnEvent(Moment m){
        if(m.Index<first*Settings.Fps||detected.Count>=10000)return;
        bool added=!detected.ContainsKey(m.Index);
        detected[m.Index]=m;Recent=m;
        if(added&&Replay&&!Recording&&due<0)due=m.Index/Settings.Fps;
    }
    void CollectEvents(){
        if(video==null)return;
        while(video.Events.TryDequeue(out var m))OnEvent(m);
    }
    internal IEnumerable<Moment> Moments(int from,int count){
        foreach(var m in detected.Values){
            int n=m.Index-from*Settings.Fps;
            if(n>=0&&n<count)yield return m with{Index=n};
        }
    }
}
partial class Main {
    async Task SmartTick(Session active){
        if(active.Recent is Moment m){
            active.Recent=null;
            starText="★ "+m.Name+" erkannt   ·   "+EventInfo.Game(active.Settings.Vision);
            starUntil=DateTime.UtcNow.AddSeconds(3);Note(starText);RenderHud();
        }
        if(!active.Replay||active.Recording||!saveDetected){active.Acknowledge();return;}
        if(!active.Due(postSeconds))return;
        active.Acknowledge();
        await Act(async ()=>{
            try{Saved(await active.Clip(true));}
            catch{saveDetected=false;throw;}
        });
    }
}
