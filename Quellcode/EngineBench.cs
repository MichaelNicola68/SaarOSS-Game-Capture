namespace Game;
// Use only a generated texture. Both routes run in the same process, in ABBA order.
static class EngineBench {
    public record Result(bool Direct,int Late,int Frames,double P95,double HostCpu,double FfmpegCpu,double Bytes);
    public record Score(Result Standard,Result Gpu){
        public bool Recommend=>Gpu.Late<Standard.Late || Gpu.Late==Standard.Late &&
            (Gpu.P95<Standard.P95*.95 || Gpu.P95<=Standard.P95*1.05 && (Gpu.HostCpu+Gpu.FfmpegCpu)<(Standard.HostCpu+Standard.FfmpegCpu)*.90);
        static string Size(double n)=>n>=1e6?$"{n/1e6:F2} MB":$"{n/1e3:F2} kB";
        static string Row(string name,Result r)=>$"{name}\n{r.Late} von {r.Frames} Bildern verspätet   ·   P95 {r.P95:F2} ms\nCPU pro Bild   App {r.HostCpu:F2} ms   ·   FFmpeg {r.FfmpegCpu:F2} ms\nVideodaten an FFmpeg   {Size(r.Bytes)} pro Bild";
        public string Difference{
            get{
                double a=Standard.HostCpu+Standard.FfmpegCpu,b=Gpu.HostCpu+Gpu.FfmpegCpu;
                return $"CPU je Bild insgesamt   C# {a:F2} ms   ·   Rust {b:F2} ms"+
                    (a<=0?"":$"\nRust benötigt in diesem Test {Math.Abs(100*(b-a)/a):F1} % {(b<a?"weniger":"mehr")} CPU-Zeit.");
            }
        }
        public override string ToString()=>Row("C#  ·  Standard",Standard)+"\n\n"+Row("Rust  ·  GPU direkt",Gpu);
    }
    sealed class Sample(bool direct){
        public readonly List<double> Times=[];
        public int Late;
        public double Cpu,Ffmpeg;
        public long Bytes;
        public Result End(){
            Times.Sort();
            return new(direct,Late,Times.Count,Times[(int)Math.Ceiling(.95*Times.Count)-1],Cpu/Times.Count,Ffmpeg/Times.Count,(double)Bytes/Times.Count);
        }
    }
    public static Score Compare(Profile profile,bool motion=false){
        if(!profile.CanHybrid)throw new IOException("HEVC NVENC und DirectX ohne Mauszeiger wählen.");
        var normal=new Sample(false);var gpu=new Sample(true);
        foreach(bool direct in new[]{false,true,true,false})
            Run(profile with{Hybrid=direct,Pattern=true,Motion=motion,SystemSound=false,Mic=false,TestSound=false},direct?gpu:normal);
        return new(normal.End(),gpu.End());
    }
    static void Run(Profile s,Sample sample){
        using var gpu=new DesktopGpu(s);
        using var host=Process.GetCurrentProcess();
        using var job=new EncoderJob();
        List<string> args=["-hide_banner","-loglevel","error","-nostats","-xerror","-thread_queue_size","4","-probesize","32","-analyzeduration","0","-f","avi","-i","pipe:0","-map","0:v:0","-an"];
        if(s.Hybrid)args.AddRange(["-c:v","copy"]);
        else args.AddRange(["-pix_fmt","nv12","-colorspace","bt709","-color_primaries","bt709","-color_trc","bt709",..Media.EncoderArgs(s.Encoder).Split(' '),"-b:v",s.Rate+"M","-maxrate",s.Rate+"M","-bufsize",s.Rate*2+"M","-bf","0","-g",s.Fps.ToString(),"-r",s.Fps.ToString(),"-force_key_frames","expr:gte(t,n_forced*1)"]);
        args.AddRange(["-progress","pipe:1","-f","null","-"]);
        using var proc=Media.Build("ffmpeg",AppContext.BaseDirectory,args.ToArray());
        proc.Start();
        try{
            job.Attach(proc);
            var errors=proc.StandardError.ReadToEndAsync();
            var progress=proc.StandardOutput.ReadToEndAsync();
            using var timeout=new Timer(_=>{try{if(!proc.HasExited)proc.Kill();}catch{}},null,30000,Timeout.Infinite);
            using var stream=proc.StandardInput.BaseStream;
            var mux=new LiveMux(stream,s,null);
            var stats=new FrameStats();
            using var clock=new TestClock();
            int warm=s.Fps,frames=s.Fps*2;
            void Draw(int i){gpu.Pattern(i);gpu.ConvertFrame();gpu.Write(mux,stats);}
            var t=Stopwatch.StartNew();
            for(int i=0;i<warm;i++){clock.Wait(i*10000000L/s.Fps-t.Elapsed.Ticks);Draw(i);}
            clock.Wait(warm*10000000L/s.Fps-t.Elapsed.Ticks);
            long start=mux.VideoBytes;
            var cpu=host.TotalProcessorTime;
            var worker=proc.TotalProcessorTime;
            t.Restart();
            for(int i=0;i<frames;i++){
                clock.Wait(i*10000000L/s.Fps-t.Elapsed.Ticks);
                long begin=t.Elapsed.Ticks;
                Draw(warm+i);
                long end=t.Elapsed.Ticks;
                sample.Times.Add((end-begin)/10000d);
                if(end>(i+1)*10000000L/s.Fps)sample.Late++;
            }
            sample.Cpu+=(host.TotalProcessorTime-cpu).TotalMilliseconds;
            // Count work queued at the end of the run as well.
            sample.Bytes+=mux.VideoBytes-start;
            stream.Close();
            if(!proc.WaitForExit(10000))throw new IOException("Zeitlimit beim Vergleich.");
            if(proc.ExitCode!=0)throw new IOException("Fehler beim Vergleich. "+errors.Result);
            sample.Ffmpeg+=(proc.TotalProcessorTime-worker).TotalMilliseconds;
            var line=progress.Result.Split('\n').LastOrDefault(x=>x.StartsWith("frame="));
            if(line==null||!int.TryParse(line[6..],out int count)||count!=frames+warm)
                throw new IOException("Die Bildzahl im Vergleich weicht ab.");
        }finally{if(!proc.HasExited)proc.Kill();}
    }
}

sealed class TestClock:IDisposable {
    [DllImport("kernel32.dll")]static extern nint CreateWaitableTimerExW(nint sa,nint name,uint flags,uint access);
    [DllImport("kernel32.dll")]static extern bool SetWaitableTimer(nint handle,ref long time,int interval,nint cb,nint unused,bool resume);
    [DllImport("kernel32.dll")]static extern uint WaitForSingleObject(nint handle,uint ms);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(nint handle);
    readonly nint handle=CreateWaitableTimerExW(0,0,2,0x1F0003);
    public void Wait(long ticks){
        if(ticks<=0)return;
        long due=-ticks;
        if(handle==0||!SetWaitableTimer(handle,ref due,0,0,0,false)||WaitForSingleObject(handle,200)!=0)
            throw new IOException("Hochauflösender Zeitgeber nicht verfügbar.");
    }
    public void Dispose(){if(handle!=0)CloseHandle(handle);}
}

