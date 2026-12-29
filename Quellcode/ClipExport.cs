using System.Globalization;
using System.Text;
namespace Game;
readonly record struct Cut(int First,int Last){
    public int Count=>Last-First+1;
    public static Cut Around(FrameFile file,int at,int before,int after)=>new(
        Math.Max(0,at-(int)Math.Round(file.Fps*before)),
        Math.Min(file.Count-1,at+Math.Max(0,(int)Math.Round(file.Fps*after)-1)));
}
static class ClipExport {
    internal static string Choose(IEnumerable<Codec> codecs,int width)=>codecs
        .Where(c=>c.Key!="av1_direct"&&(width<=4096||!c.Key.StartsWith("h264_")))
        .OrderBy(c=>c.Key.StartsWith("hevc")?0:c.Key.StartsWith("h264")?1:c.Key=="libx264"?3:2)
        .FirstOrDefault()?.Key??"";
    internal static string Seconds(double seconds)=>seconds.ToString("F8",CultureInfo.InvariantCulture);
    public static async Task<Film> Save(FrameFile source,Cut cut,string target,string encoder,int[] stars,
        bool highlight,CancellationToken cancel,Action<double>? progress=null,GameVision mode=GameVision.Off,Moment[]? detected=null){
        if(cut.First<0||cut.Last>=source.Count||cut.Count<=0)throw new IOException("Bitte Start und Ende prüfen.");
        double span=cut.Count/source.Fps;
        int rate=Main.SuggestedRate(source.Width,source.Height,(int)Math.Round(source.Fps),encoder);
        if(Media.Free(target)<span*rate*180000+64*1024*1024)throw new IOException("Zu wenig Speicherplatz für diesen Clip.");
        cancel.ThrowIfCancellationRequested();
        var input=await Media.Probe(source.Path);
        Directory.CreateDirectory(target);
        string name=(highlight?"Highlight":"Clip")+"-"+DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss")+"-"+Guid.NewGuid().ToString("N")[..8];
        string final=Path.Combine(target,name+".mp4"),tmp=final+".partial";
        try{
            List<string> args=["-v","error","-nostdin","-n","-progress","pipe:1","-nostats","-protocol_whitelist","file","-format_whitelist","mov,mp4,m4a,3gp,3g2,mj2",
                "-ss",Seconds(cut.First/source.Fps),"-i",source.Path,"-t",Seconds(span),"-map","0:v:0","-map","0:a?","-map_metadata","-1","-map_chapters","-1",
                ..Media.EncoderArgs(encoder).Split(' '),"-pix_fmt",Media.OtherGpu(encoder)?"nv12":"yuv420p","-b:v",rate+"M","-maxrate",rate+"M","-bufsize",rate*2+"M",
                "-g",((int)Math.Round(source.Fps)).ToString(),"-bf","0","-c:a","aac","-b:a","192k"];
            if(source.Codec is "h264" or "hevc" && Media.Tool("ffmpeg").EndsWith("_x64.exe",StringComparison.OrdinalIgnoreCase))
                args.InsertRange(args.IndexOf("-i"),["-c:v",source.Codec+"_cuvid"]);
            if(input.AudioTracks==2)args.AddRange(["-metadata:s:a:0","handler_name=Systemton","-metadata:s:a:1","handler_name=Mikrofon","-disposition:a:0","default","-disposition:a:1","0"]);
            args.AddRange(["-movflags","+faststart","-f","mp4",tmp]);
            using(var p=Media.Build("ffmpeg",target,args.ToArray())){
                using var job=new EncoderJob();
                p.Start();job.Attach(p);p.StandardInput.Close();
                using var reg=cancel.Register(()=>{try{if(!p.HasExited)p.Kill();}catch{}});
                var errors=p.StandardError.ReadToEndAsync();
                while(await p.StandardOutput.ReadLineAsync() is string line)
                    if(line.StartsWith("frame=")&&int.TryParse(line[6..],out int frame))progress?.Invoke(Math.Clamp(frame/(double)cut.Count,0,1));
                await p.WaitForExitAsync();
                string msg=await errors;
                cancel.ThrowIfCancellationRequested();
                if(p.ExitCode!=0)throw new IOException("Clip-Export fehlgeschlagen. "+msg[..Math.Min(350,msg.Length)]);
            }
            var film=await Media.Probe(tmp);
            if(film.Frames!=cut.Count||film.Width!=source.Width||film.Height!=source.Height||film.AudioTracks!=input.AudioTracks||
               film.Sound&&Math.Abs(film.AudioSeconds-span)>.15)
                throw new IOException($"Clip-Prüfung fehlgeschlagen. {film.Frames} von {cut.Count} Bildern, {film.AudioTracks} Tonspuren. Original bleibt erhalten.");
            cancel.ThrowIfCancellationRequested();
            File.Move(tmp,final);
            film=film with{Path=final};
            var b=new StringBuilder(ClipReport.Describe(film,null,0));
            b.AppendLine($"\nAusschnitt   {source.Position(cut.First)} bis {source.Position(cut.Last)}");
            foreach(int n in ClipReport.Relative(stars,cut.First,cut.Count))b.AppendLine($"★ {ClipReport.At(n,source.Fps)} | {n}");
            if(detected==null){
                string report=ClipReport.Read(source.Path)??"";
                mode=EventInfo.Mode(report);detected=EventInfo.Parse(report,source.Count).Values.ToArray();
            }
            EventInfo.Append(b,mode,detected.Where(m=>m.Index>=cut.First&&m.Index<=cut.Last&&stars.Contains(m.Index)).Select(m=>m with{Index=m.Index-cut.First}));
            try{
                using var stream=new FileStream(ClipReport.PathFor(final),FileMode.CreateNew,FileAccess.Write);
                using var writer=new StreamWriter(stream);writer.Write(b.ToString());
            }catch(Exception e){return film with{ReportError=e.Message};}
            return film with{Report=b.ToString()};
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
