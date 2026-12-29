using System.Text.RegularExpressions;
namespace Game;
sealed record CameraConfig(string Name,int X,int Y,int Size,int Alpha,bool Pattern=false){
    public (int X,int Y,int W,int H) Box(Profile s){
        if(X is <0 or >100||Y is <0 or >100||Size is <10 or >45||Alpha is <10 or >100||
            string.IsNullOrWhiteSpace(Name)||Name.Length>256||Name.Any(char.IsControl))throw new IOException("Ungültige Kameraeinstellung.");
        int w=Math.Min(s.Width*Size/100,s.Height*4/3)&~1,h=(w*9/16)&~1;
        return ((s.Width-w)*X/100,(s.Height-h)*Y/100,w,h);
    }
}
sealed class CameraFeed : IDisposable {
    public const int Width=640,Height=360;
    readonly object gate=new();
    readonly byte[] pixels=new byte[Width*Height*4];
    readonly Process process;
    readonly EncoderJob job=new();
    readonly TaskCompletionSource ready=new(TaskCreationOptions.RunContinuationsAsynchronously);
    int sequence;
    volatile bool closing;
    long last;
    public volatile string? Error;
    public static async Task<string[]> Devices(){
        using var p=Media.Build("ffmpeg",AppContext.BaseDirectory,"-nostdin","-hide_banner","-list_devices","true","-f","dshow","-i","dummy");
        p.Start();p.StandardInput.Close();
        var err=p.StandardError.ReadToEndAsync();
        var output=p.StandardOutput.ReadToEndAsync();
        using var timeout=new CancellationTokenSource(5500);
        try{await p.WaitForExitAsync(timeout.Token);}catch{if(!p.HasExited)p.Kill();throw new IOException("Zeitlimit bei Kamerasuche.");}
        await output;
        bool video=false;
        List<string> devices=[];
        foreach(var line in (await err).Split('\n')){
            if(line.Contains("DirectShow video devices"))video=true;
            if(line.Contains("DirectShow audio devices"))video=false;
            if(line.Contains("Alternative name")||(!video&&!line.Contains("(video)")))continue;
            var m=Regex.Match(line,"\"([^\"]+)\"");
            if(m.Success&&!m.Groups[1].Value.Contains(':'))devices.Add(m.Groups[1].Value);
        }
        return devices.Distinct().ToArray();
    }
    public CameraFeed(CameraConfig cfg){
        List<string> args=["-nostdin","-hide_banner","-loglevel","error"];
        if(cfg.Pattern)args.AddRange(["-re","-f","lavfi","-i","testsrc2=s=640x360:r=30"]);
        else args.AddRange(["-f","dshow","-rtbufsize","32M","-i","video="+cfg.Name]);
        args.AddRange(["-an","-vf","fps=30,scale=640:360:force_original_aspect_ratio=decrease,pad=640:360:(ow-iw)/2:(oh-ih)/2","-threads","1","-pix_fmt","bgra","-f","rawvideo","pipe:1"]);
        process=Media.Build("ffmpeg",AppContext.BaseDirectory,args.ToArray());
        try{
            process.Start();job.Attach(process);process.StandardInput.Close();
            process.ErrorDataReceived+=(_,_)=>{};process.BeginErrorReadLine();
            _=Task.Run(Read);
        }catch{Dispose();throw;}
    }
    async Task Read(){
        byte[] buffer=new byte[pixels.Length];
        try{
            while(!closing){
                await process.StandardOutput.BaseStream.ReadExactlyAsync(buffer);
                lock(gate){buffer.CopyTo(pixels,0);sequence++;last=Environment.TickCount64;}
                ready.TrySetResult();
            }
        }catch{
            if(!closing){
                Error="Webcam nicht verfügbar oder getrennt. Gerät, Windows-Kamerafreigabe und andere Kamera-Apps prüfen.";
                ready.TrySetException(new IOException(Error));
            }
        }
    }
    public async Task Wait(){
        try{await ready.Task.WaitAsync(TimeSpan.FromSeconds(9));}
        catch(TimeoutException){throw new IOException("Webcam liefert kein Bild. Aufnahme nicht gestartet.");}
    }
    public bool Copy(byte[] target,ref int previous){
        lock(gate){
            if(Error!=null||Environment.TickCount64-last>4500)throw new IOException(Error??"Webcam liefert keine neuen Bilder.");
            if(sequence==previous)return false;
            previous=sequence;pixels.CopyTo(target,0);return true;
        }
    }
    public void Dispose(){
        closing=true;
        try{if(!process.HasExited)process.Kill();}catch{}
        job.Dispose();process.Dispose();
    }
}
sealed unsafe partial class DesktopGpu {
    nint camTexture,camView;
    int cameraSeq;
    byte[]? cameraData;
    public bool CameraUpdate(CameraFeed? feed){
        if(feed==null||cameraData==null||!feed.Copy(cameraData,ref cameraSeq))return false;
        fixed(byte* ptr=cameraData)
            ((delegate* unmanaged<nint,nint,int,nint,int*,int,int,void>)At(ctx,48))(ctx,camTexture,0,0,(int*)ptr,CameraFeed.Width*4,0);
        return true;
    }
    string WithCamera(string code){
        if(s.Camera==null)return code;
        var (x,y,w,h)=s.Camera.Box(s);
        cameraData=new byte[CameraFeed.Width*CameraFeed.Height*4];
        camTexture=Texture(CameraFeed.Width,CameraFeed.Height,null);camView=View(camTexture,7);
        string layer=$$"""
          if(p.x>={{x}} && p.y>={{y}} && p.x<{{x+w}} && p.y<{{y+h}}){
              float2 uv=(float2(p-int2({{x}},{{y}}))+0.5)/float2({{w}},{{h}});
              c=lerp(c,cam.SampleLevel(linearSampler,uv,0).rgb,{{s.Camera.Alpha}}/100.);
          }
          """;
        return "Texture2D<float4> cam:register(t2);\n"+code.Replace("if(p.x>=X0",layer+"\nif(p.x>=X0");
    }
}
