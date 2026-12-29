namespace Game;
static class SceneScan {
    public static async Task<Dictionary<int,Moment>> Find(FrameFile f,GameVision mode,CancellationToken cancel,Action<double>? progress=null){
        if(f.Width<320||f.Height<160||mode==GameVision.Off)throw new IOException("Format oder Spielauswahl prüfen.");
        var r=Region.For(mode,f.Width,f.Height);
        bool hardware=f.Codec is "hevc" or "h264" && Media.Tool("ffmpeg").EndsWith("ffmpeg_x64.exe",StringComparison.OrdinalIgnoreCase);
        var crop=$"crop={r.Width}:{r.Height}:{r.Left}:{r.Top},";
        List<string> args=["-v","error","-nostdin","-protocol_whitelist","file","-format_whitelist","mov,mp4,m4a,3gp,3g2,mj2","-threads","4"];
        if(hardware&&f.Width%2==0&&f.Height%2==0){
            args.AddRange(["-c:v",f.Codec+"_cuvid","-crop",$"{r.Top}x{f.Height-r.Top-r.Height}x{r.Left}x{f.Width-r.Left-r.Width}"]);
            crop="";
        }else if(hardware)args.AddRange(["-c:v",f.Codec+"_cuvid"]);
        args.AddRange(["-i",f.Path,"-an","-sn","-map","0:v:0","-vf",$"fps=4,{crop}scale={r.W}:{r.H}:flags=bilinear,format=gray","-threads","1","-f","rawvideo","pipe:1"]);
        using var p=Media.Build("ffmpeg",AppContext.BaseDirectory,args.ToArray());
        using var job=new EncoderJob();
        cancel.ThrowIfCancellationRequested();
        p.Start();job.Attach(p);p.StandardInput.Close();
        using var registration=cancel.Register(()=>{try{if(!p.HasExited)p.Kill();}catch{}});
        var errors=p.StandardError.ReadToEndAsync();
        var detector=new EventVision(mode,f.Fps);
        var events=new Dictionary<int,Moment>();
        byte[] buffer=new byte[r.W*r.H];
        int sample=0;
        var stream=p.StandardOutput.BaseStream;
        while(true){
            int n=await stream.ReadAsync(buffer,cancel);
            if(n==0)break;
            await stream.ReadExactlyAsync(buffer.AsMemory(n),cancel);
            int index=Math.Min(f.Count-1,(int)Math.Round(sample*f.Fps/4));
            if(detector.Read(buffer,index) is Moment m)events[m.Index]=m;
            if(++sample%16==0)progress?.Invoke((double)index/f.Count);
            if(events.Count>10000)throw new IOException("Zu viele Ereignisse.");
        }
        await p.WaitForExitAsync(cancel);
        var msg=await errors;
        cancel.ThrowIfCancellationRequested();
        if(p.ExitCode!=0||sample==0||sample+3<f.Count/f.Fps*4)throw new IOException("Analyse unvollständig. "+msg[..Math.Min(msg.Length,220)]);
        return events;
    }
}
