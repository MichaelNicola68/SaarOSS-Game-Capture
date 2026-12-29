namespace Game;
sealed partial class Session : IDisposable {
    public Profile Settings{get;private set;}
    public string? HybridError{get;private set;}
    public readonly string Dir;
    readonly EncoderJob job=new();
    readonly Queue<string> log=[];
    Process? p;
    Sound? sound;
    CameraFeed? camera;
    Task? pump;
    FramePump? video;
    DesktopGpu? pending;
    public void SetGain(int db)=>sound?.SetGain(db);
    public int Peak=>sound?.Peak??0;
    bool heard;
    int lateAudio;
    public int LateAudio=>sound?.Late??lateAudio;
    public bool Heard=>sound?.Heard??heard;
    public string Mode=>video==null?"GDI":"DirectX";
    public ulong AdapterId=>video?.AdapterId??0;
    public bool Reconnecting=>video?.Reconnecting==true;
    public string Live=>Reconnecting?"Bildquelle wird neu verbunden …":video?.Live??"GDI";
    int highSeconds,lastMeter=-1;
    public string Advice=>video?.Overloaded!=true?(open>=10&&(Settings.SystemSound||Settings.Mic)&&!Heard?"Kein Tonpegel · Gerät prüfen":highSeconds>=5?"CPU/GPU ≥ 95 % · Reserven prüfen":""):Settings.Fps>60?"Aufnahme im Rückstand · 60 FPS testen":Settings.Scaled?"Aufnahme im Rückstand · Bildrate senken":"Aufnahme im Rückstand · 75 % testen";
    public int Updates=>video?.Rate??0;
    public string Summary=>video==null?"GDI":video.Frames>0?$"{(Settings.Hybrid?"GPU":"DX")} · Ø {video.Changes*(double)Settings.Fps/video.Frames:F1} neu/s · {video.Frames-video.Changes} wiederholt":"DX";
    internal int SimilarCount=>video?.Stats.Similar??-1;
    internal int ReusedCount=>video?.Stats.Reused??-1;
    public int Repeats=>video?.Repeats??0;
    public string Diagnostics=>Settings.Input+"\n"+(Settings.Hybrid?"Rust · GPU direkt\n":HybridError!=null?"C# als Ersatz · "+HybridError+"\n":Mode+"\n")+(video?.Report??"GDI · Keine DirectX-Messwerte verfügbar.")+(Fallback==null?"":"\n"+Fallback);
    public string? Fallback;
    int first,open;
    int? capture,hold;
    long saved;
    public bool Replay{get;private set;}
    public bool Recording=>capture.HasValue;
    public int Length=>open-(capture??open);
    public int Buffered=>Math.Min(Settings.Seconds,open-first);
    public bool Stopped{get;private set;}
    public bool Started=>open>0;
    public Session(Profile s,bool replay){
        Settings=s;Replay=replay;capture=replay?null:0;
        Dir=Path.Combine(s.Folder,"SaarOSS-Puffer",DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..10]+$"-{s.Fps}fps");
    }
    string Part(int i)=>Path.Combine(Dir,$"teil{i:D8}.mkv");
    static void MapSound(List<string> args,string input,bool separate){
        args.AddRange(["-map",input]);
        if(separate)args.AddRange(["-map",input,"-filter:a:0","pan=stereo|c0=c0|c1=c1","-filter:a:1","pan=stereo|c0=c2|c1=c3",
            "-metadata:s:a:0","title=Systemton","-metadata:s:a:1","title=Mikrofon","-disposition:a:0","default","-disposition:a:1","0"]);
    }
    public async Task Start(string? testTitle=null){
        var s=Settings;
        if(s.NativeAv1&&(!s.Hybrid||!s.CanHybrid||testTitle!=null))throw new IOException("AV1 direkt benötigt DirectX ohne Mauszeiger.");
        if(s.Hybrid&&(!s.CanHybrid||testTitle!=null))Settings=s=s with{Hybrid=false};
        if(Media.Free(s.Folder)<1024L*1024*1024+s.Rate*250000L*s.Seconds)throw new IOException("Zu wenig Speicherplatz. Bitte einen anderen Ordner wählen.");
        await Media.Check(s);
        Directory.CreateDirectory(Dir);
        bool direct=s.Direct&&!s.Pointer&&!s.Test&&testTitle==null&&s.Encoder!="libx264";
        if(direct){
            try{
                try{pending=await Task.Run(()=>new DesktopGpu(s));}
                catch(Exception e)when(s.Hybrid&&!s.NativeAv1){
                    HybridError=e.GetBaseException().Message;
                    Settings=s=s with{Hybrid=false};
                    pending=await Task.Run(()=>new DesktopGpu(s));
                }
                video=new(s,pending);
            }
            catch(Exception e)when(!s.Pattern&&!s.NativeAv1){Fallback=e.Message;direct=false;}
        }
        if(!direct&&s.Hybrid)Settings=s=s with{Hybrid=false};
        if(s.Pattern&&!direct)throw new IOException("Test ohne DirectX nicht möglich.");
        if(s.Camera!=null){
            if(!direct)throw new IOException("Die Webcam benötigt DirectX ohne Mauszeiger und einen Hardware-Encoder. "+Fallback);
            camera=new CameraFeed(s.Camera);
            await camera.Wait();
        }
        if(s.SystemSound||s.Mic||s.TestSound)sound=new Sound(s.SystemSound,s.Mic,s.TestSound,s.GainDb,s.StereoTracks,direct&&s.SyncAudio);
        List<string> a=["-hide_banner","-loglevel","warning","-nostats","-n","-thread_queue_size","4"];
        if(direct){
            a.AddRange(["-probesize","32","-analyzeduration","0","-f","avi","-i","pipe:0","-map","0:v:0"]);
            if(sound!=null)MapSound(a,"0:a:0",s.StereoTracks);
            if(!s.Hybrid)a.AddRange(["-pix_fmt","nv12","-colorspace","bt709","-color_primaries","bt709","-color_trc","bt709"]);
        }else{
            if(s.Test)a.AddRange(["-re","-f","lavfi","-i","testsrc2=s="+s.SourceWidth+"x"+s.SourceHeight+":r="+s.Fps]);
            else a.AddRange(["-f","gdigrab","-draw_mouse",s.Pointer?"1":"0","-framerate",s.Fps.ToString(),"-offset_x",s.X.ToString(),"-offset_y",s.Y.ToString(),"-video_size",$"{s.SourceWidth}x{s.SourceHeight}","-i",testTitle==null?"desktop":"title="+testTitle]);
            if(sound!=null)a.AddRange(["-thread_queue_size","256","-probesize","32","-analyzeduration","0","-f","s16le","-ar","48000","-ac",s.StereoTracks?"4":"2","-i","pipe:0"]);
            var logo=new Mark(s);
            await File.WriteAllBytesAsync(Path.Combine(Dir,"logo.bgra"),logo.Pixels);
            int index=sound==null?1:2;
            string scale=s.Scaled?$",scale={s.Width}:{s.Height}:flags=fast_bilinear,setsar=1":"";
            a.AddRange(["-f","rawvideo","-pixel_format","bgra","-video_size",$"{logo.Width}x{logo.Height}","-framerate","1","-i","logo.bgra","-filter_complex",$"[0:v]fps={s.Fps}:start_time=0{scale}[base];[base][{index}:v]overlay={logo.X}:{logo.Y}:repeatlast=1[marked]","-map","[marked]","-pix_fmt",Media.OtherGpu(s.Encoder)?"nv12":"yuv420p"]);
            if(sound!=null){MapSound(a,"1:a:0",s.StereoTracks);a.Add("-shortest");}
        }
        if(sound!=null)a.AddRange(["-c:a","aac","-b:a","192k"]);else a.Add("-an");
        if(s.Hybrid)a.AddRange(["-c:v","copy","-f","segment","-segment_time","1","-reset_timestamps","1","-segment_format","matroska","teil%08d.mkv"]);
        else a.AddRange([..Media.EncoderArgs(s.Encoder).Split(' '),"-b:v",s.Rate+"M","-maxrate",s.Rate+"M","-bufsize",s.Rate*2+"M","-bf","0","-g",s.Fps.ToString(),"-r",s.Fps.ToString(),"-force_key_frames","expr:gte(t,n_forced*1)","-f","segment","-segment_time","1","-reset_timestamps","1","-segment_format","matroska","teil%08d.mkv"]);
        p=Media.Build("ffmpeg",Dir,a.ToArray());
        p.ErrorDataReceived+=(_,e)=>{if(e.Data!=null)lock(log){if(log.Count==8)log.Dequeue();log.Enqueue(e.Data);}};
        p.Start();
        job.Attach(p);watch.Restart();elapsedMedia.Start();
        p.BeginErrorReadLine();
        if(video!=null){
            pump=Task.Factory.StartNew(()=>video.Run(p,sound,camera),CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
            pending=null;
        }else if(sound!=null)pump=Task.Run(()=>sound.Pump(p.StandardInput.BaseStream));
    }
    public string Problem(){
        if(sound?.Error is string error)return error;
        if(video?.Error is string msg)return "DirectX-Aufnahme unterbrochen. "+msg;
        lock(log)return "Aufnahme angehalten. "+(log.Count==0?"Bitte Encoder und Aufnahmebereich prüfen.":string.Join("\n",log));
    }
    readonly Stopwatch watch=Stopwatch.StartNew();
    long nextSpaceCheck;
    public long Available{get;private set;}
    public void Tick(){
        if(Stopped||p==null)return;
        if(p.HasExited||sound?.Error!=null||video?.Error!=null)throw new IOException(Problem());
        Scan();CollectEvents();
        if(video?.Meter is LoadMeter load&&lastMeter!=open){
            lastMeter=open;
            highSeconds=load.Cpu>=95||load.Gpu>=95?Math.Min(5,highSeconds+1):0;
        }
        if(watch.Elapsed.TotalSeconds>15)throw new IOException("Keine neuen Videobilder. "+Problem());
        long need=512L*1024*1024+Math.Max(saved,Settings.Seconds*Settings.Rate*150000L);
        long now=Environment.TickCount64;
        if(Available==0||now>=nextSpaceCheck){Available=Media.Free(Dir);nextSpaceCheck=now+1000;}
        if(Available<need)throw new IOException("Speicherreserve erreicht. Die Aufnahme wird gesichert.");
        int keep=Replay?Math.Max(0,open-Settings.Seconds-1):open;
        keep=Math.Min(keep,Math.Min(hold??open,capture??open));
        while(first<keep){File.Delete(Part(first));first++;}
        while(video!=null&&video.History.TryPeek(out var point)&&point.Second<first)video.History.TryDequeue(out _);
        if(detected.Count>0&&detected.First().Key<first*Settings.Fps)foreach(int key in detected.Keys.TakeWhile(n=>n<first*Settings.Fps).ToArray())detected.Remove(key);
        if(markers.Count>0&&markers[0]<first*Settings.Fps)markers.RemoveAll(n=>n<first*Settings.Fps);
    }
    void Scan(){
        while(File.Exists(Part(open+1))){
            saved+=new FileInfo(Part(open)).Length;
            open++;watch.Restart();
        }
        if(!Recording)saved=0;
    }
    public void EnableRecording(){
        Scan();Acknowledge();capture=open;
    }
    public void ToggleReplay()=>Replay=!Replay;
    // Pin only completed segments while copying. The ring may advance meanwhile.
    public async Task<string> SnapshotReplay(){
        if(!Replay||Stopped||hold!=null)throw new IOException("Kein aktives Replay verfügbar.");
        Scan();
        int from=Math.Max(first,open-Math.Min(Settings.Seconds,30));
        if(from>=open)throw new IOException("Noch kein vollständiger Abschnitt. Bitte kurz warten.");
        string temp=Path.Combine(Settings.Folder,"SaarOSS-Puffer","Bildauswahl-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        hold=from;
        try{
            var parts=Enumerable.Range(from,open-from).Select(Part).ToArray();
            return (await Export(temp,parts,"Auswahl",Settings)).Path;
        }catch{
            try{Directory.Delete(temp);}catch{}
            throw;
        }finally{hold=null;}
    }
    public async Task<Film> Clip(bool replay){
        if(!replay&&!Recording)throw new InvalidOperationException();
        Scan();
        int mark=open;
        if(!Stopped){
            var timer=Stopwatch.StartNew();
            while(open==mark&&!Stopped&&timer.ElapsedMilliseconds<4000){await Task.Delay(60);Scan();}
            if(open==mark)throw new IOException("Warte auf den nächsten vollständigen Abschnitt und versuche es erneut.");
        }
        int end=Stopped&&File.Exists(Part(open))?open+1:open;
        int from=replay?Math.Max(first,end-Settings.Seconds):capture!.Value;
        if(end<=from)throw new IOException("Noch kein Abschnitt verfügbar.");
        CollectEvents();
        hold=from;
        try{
            var film=await Export(Settings.Folder,Enumerable.Range(from,end-from).Select(Part).ToArray(),replay?"Replay":"Aufnahme",Settings);
            film=ClipReport.Save(film,this,from);
            if(!replay){capture=null;saved=0;}
            return film;
        }finally{hold=null;}
    }
    public static async Task<Film> Export(string target,string[] parts,string name,Profile? s=null){
        if(parts.Length==0)throw new IOException("Keine lesbaren Abschnitte.");
        if(Media.Free(target)<parts.Sum(x=>new FileInfo(x).Length)+64*1024*1024)throw new IOException("Nicht genug Platz zum Zusammenfügen. Die Abschnitte bleiben erhalten.");
        string final=Path.Combine(target,$"{name}-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}-{Guid.NewGuid().ToString("N")[..6]}.mp4");
        string tmp=final+".partial";
        var dir=Path.GetDirectoryName(parts[0])!;
        string list=Path.Combine(dir,Guid.NewGuid().ToString("N")+".ffconcat");
        try{
            await File.WriteAllLinesAsync(list,parts.Select(part=>"file "+Path.GetFileName(part)+"\ninpoint 0\nduration 1"));
            // The first MKV can be shifted by AAC priming. With CFR and no B frames,
            // rebuild the two packet clocks exactly, without re-encoding either track.
            int fps=s?.Fps??(new[]{30,40,60,90,120}.FirstOrDefault(f=>dir.EndsWith($"-{f}fps",StringComparison.OrdinalIgnoreCase)));
            List<string> timing=[];
            if(s?.StereoTracks==true)timing.AddRange(["-metadata:s:a:0","handler_name=Systemton","-metadata:s:a:1","handler_name=Mikrofon","-disposition:a:0","default","-disposition:a:1","0"]);
            if(fps>0){
                int scale=fps==90?90000:60000;
                int step=scale/fps;
                string a=Path.GetFileName(parts[0])=="teil00000000.mkv"?"(N-1)*1024":"N*1024";
                timing.AddRange(["-video_track_timescale",scale.ToString(),"-bsf:v",$"setts=pts=N*{step}:dts=N*{step}:duration={step}:time_base=1/{scale}","-bsf:a",$"setts=pts={a}:dts={a}:duration=1024:time_base=1/48000"]);
            }
            await Media.Run(Media.Build("ffmpeg",dir,["-hide_banner","-loglevel","error","-n","-protocol_whitelist","file","-f","concat","-safe","1","-i",list,"-map","0:v:0","-map","0:a?","-c","copy",..timing,"-movflags","+faststart","-f","mp4",tmp]),1800000);
            var film=await Media.Probe(tmp);
            if(s!=null&&(s.Width!=film.Width||s.Height!=film.Height||s.StereoTracks&&film.AudioTracks!=2||film.Sound!=(s.SystemSound||s.Mic||s.TestSound)||film.Duration<parts.Length-1.6))
                throw new IOException("Die Prüfung von Bild, Ton oder Dauer ist fehlgeschlagen.");
            File.Move(tmp,final);
            return film with{Path=final};
        } finally{
            if(File.Exists(list))File.Delete(list);
            if(File.Exists(tmp))File.Delete(tmp);
        }
    }
    public async Task Stop(){
        if(Stopped)return;
        Stopped=true;
        if(p==null)return;
        if(!p.HasExited){
            try{if(video!=null){video.End=true;}else if(sound==null){await p.StandardInput.WriteLineAsync("q");await p.StandardInput.FlushAsync();}else{sound.End();if(pump!=null)await Task.WhenAny(pump,Task.Delay(900));p.StandardInput.BaseStream.Close();}}catch(IOException){}
            await Task.WhenAny(p.WaitForExitAsync(),Task.Delay(6500));if(!p.HasExited){p.Kill();await p.WaitForExitAsync();}
        }
        if(pump!=null)await pump;
        CollectEvents();
        camera?.Dispose();camera=null;
        heard=Heard;lateAudio=LateAudio;sound?.Dispose();sound=null;
        Scan();
        if(video is {Frames:0}){
            string reason=video.Error??"Aufnahme vor dem ersten Bild beendet.";
            throw new NoVideoException(reason+"\n\nEs wurde kein Videobild empfangen. Aus diesem Startversuch lässt sich kein Clip retten.");
        }
        if(p.ExitCode!=0)throw new IOException(Problem());
    }
    public void Clean(){
        if(!Stopped||Recording||!Directory.Exists(Dir))return;
        File.Delete(Path.Combine(Dir,"logo.bgra"));
        foreach(string part in Parts(Dir))File.Delete(part);
        if(!Directory.EnumerateFileSystemEntries(Dir).Any())Directory.Delete(Dir);
    }
    // A header-only Matroska file cannot contain a frame. Never suppress the
    // recovery option for a readable Cluster, a larger file or an uncertain result.
    public static bool MayHaveMedia(string path){
        try{
            using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            if(f.Length>1024)return true;
            Span<byte> data=stackalloc byte[(int)f.Length];
            f.ReadExactly(data);
            return data.IndexOf((ReadOnlySpan<byte>)[0x1f,0x43,0xb6,0x75])>=0;
        }catch{return true;}
    }
    public static string[] Parts(string path)=>Directory.GetFiles(path,"teil????????.mkv").Where(x=>System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(x),@"^teil[0-9]{8}\.mkv$")).Order().ToArray();
    public void Dispose(){
        if(video!=null)video.End=true;
        camera?.Dispose();pending?.Dispose();job.Dispose();
        try{if(p!=null&&!p.HasExited)p.Kill();}catch{}
        sound?.Dispose();
        p?.Dispose();
    }
}

sealed class NoVideoException(string reason):IOException(reason);
