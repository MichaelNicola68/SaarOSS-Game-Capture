using System.Globalization;
namespace Game;
sealed record FrameFile(string Path,int Width,int Height,double Fps,int Count,string Codec) {
    public static async Task<FrameFile> Open(string path){
        if(!File.Exists(path)||!path.EndsWith(".mp4",StringComparison.OrdinalIgnoreCase))throw new IOException("Bitte eine lokale MP4 wählen.");
        Media.Free(path);
        string info=await Media.Run(Media.Build("ffprobe",AppContext.BaseDirectory,"-v","error","-protocol_whitelist","file","-format_whitelist","mov,mp4,m4a,3gp,3g2,mj2","-select_streams","v:0","-show_entries","stream=codec_name,width,height,r_frame_rate,avg_frame_rate,nb_frames","-of","json",path));
        using var doc=JsonDocument.Parse(info);
        var streams=doc.RootElement.GetProperty("streams");
        if(streams.GetArrayLength()==0)throw new IOException("Keine Videospur gefunden.");
        var video=streams[0];
        static double Rate(string? raw){
            var v=(raw??"").Split('/');
            if(v.Length!=2||!int.TryParse(v[0],out int n)||!int.TryParse(v[1],out int d)||d<=0)return 0;
            return (double)n/d;
        }
        double fps=Rate(video.GetProperty("r_frame_rate").GetString());
        int w=video.GetProperty("width").GetInt32(),h=video.GetProperty("height").GetInt32();
        if(w<1||h<1||w>8192||h>8192||(long)w*h>36000000||fps<1||fps>240||
           Math.Abs(Rate(video.GetProperty("avg_frame_rate").GetString())-fps)>0.001||
           !video.TryGetProperty("nb_frames",out var count)||!int.TryParse(count.GetString(),out var n)||n<1)
            throw new IOException("Bitte eine MP4 mit konstanter Bildrate aus Game Capture wählen.");
        return new(path,w,h,fps,n,video.GetProperty("codec_name").GetString()??"");
    }
    public string Position(int index)=>TimeSpan.FromSeconds(index/Fps).ToString(@"hh\:mm\:ss\.fff");
    public async Task<byte[]> Read(int index,bool small,CancellationToken cancel){
        if(index<0||index>=Count)throw new ArgumentOutOfRangeException(nameof(index));
        cancel.ThrowIfCancellationRequested();
        // Seek a fraction of a frame before the requested timestamp to avoid rounding up.
        string at=(Math.Max(0,index-0.1)/Fps).ToString("F8",CultureInfo.InvariantCulture);
        List<string> args=["-nostdin","-v","error","-protocol_whitelist","file","-format_whitelist","mov,mp4,m4a,3gp,3g2,mj2","-threads","3","-ss",at,"-i",Path,"-map","0:v:0","-an","-sn","-frames:v","1"];
        if(Codec is "hevc" or "h264" && Media.Tool("ffmpeg").EndsWith("ffmpeg_x64.exe",StringComparison.OrdinalIgnoreCase))
            args.InsertRange(args.IndexOf("-i"),["-c:v",Codec+"_cuvid"]);
        if(small)args.AddRange(["-vf","scale=w='min(1080,iw)':h='min(540,ih)':force_original_aspect_ratio=decrease:flags=fast_bilinear"]);
        args.AddRange(["-threads","2","-c:v","png","-compression_level","2","-f","image2pipe","pipe:1"]);
        using var p=Media.Build("ffmpeg",AppContext.BaseDirectory,args.ToArray());
        using var budget=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        budget.CancelAfter(15000);
        p.Start();
        using var registration=budget.Token.Register(()=>{try{if(!p.HasExited)p.Kill();}catch{}});
        p.StandardInput.Close();
        var error=p.StandardError.ReadToEndAsync();
        using var buffer=new MemoryStream();
        await p.StandardOutput.BaseStream.CopyToAsync(buffer,budget.Token);
        await p.WaitForExitAsync(budget.Token);
        var message=await error;
        if(p.ExitCode!=0||buffer.Length<32)throw new IOException("Einzelbild nicht lesbar. "+message[..Math.Min(message.Length,170)]);
        return buffer.ToArray();
    }
    public async Task<string> Save(string target,int index,CancellationToken cancel){
        if(Media.Free(target)<(long)Width*Height*4+32*1024*1024)throw new IOException("Zu wenig Speicherplatz für das Bild.");
        var pixels=await Read(index,false,cancel);
        string dir=Screenshots.DirectoryFor(target);
        Directory.CreateDirectory(dir);
        string dest=System.IO.Path.Combine(dir,$"Replay-Bild-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}-{index+1}-{Guid.NewGuid().ToString("N")[..8]}.png");
        string tmp=dest+".tmp";
        bool made=false;
        try{
            using(var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true)){
                made=true;await file.WriteAsync(pixels,cancel);
            }
            cancel.ThrowIfCancellationRequested();
            File.Move(tmp,dest);
            return dest;
        }finally{if(made&&File.Exists(tmp))File.Delete(tmp);}
    }
    public static void RemovePreview(string path){
        string dir=System.IO.Path.GetDirectoryName(path)!;
        if(!System.IO.Path.GetFileName(dir).StartsWith("Bildauswahl-")||!System.IO.Path.GetFileName(path).StartsWith("Auswahl-"))return;
        try{File.Delete(path);Directory.Delete(dir);}catch{}
    }
}
