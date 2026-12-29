using Microsoft.Win32.SafeHandles;
namespace Game;
sealed class FramePump(Profile profile,DesktopGpu gpu) {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeWaitHandle CreateWaitableTimerEx(IntPtr attr,string? name,int flags,uint access);
    [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(SafeWaitHandle timer,ref long time,int interval,IntPtr callback,IntPtr arg,bool resume);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(SafeWaitHandle handle,uint ms);
    public ulong AdapterId=>gpu.AdapterId;
    public volatile int Rate,Changes,Frames;
    public volatile string Live="FPS …";
    public volatile string Detail="Noch kein vollständiges Messintervall.";
    public readonly FrameStats Stats=new();
    long bytes;
    public volatile LoadMeter? Meter;
    public readonly System.Collections.Concurrent.ConcurrentQueue<PerformancePoint> History=new();
    public bool Reconnecting=>gpu.Link?.Recovering==true;
    public string Report=>(gpu.Link==null?"":gpu.Link.Report+"\n")+Detail+"\n\n"+Stats.Report(profile.Fps,gpu.Timeouts,gpu.PointerOnly)+(Frames==0?"":$"\n\nVideodaten an FFmpeg   {Interlocked.Read(ref bytes)/1000d/Frames:F1} kB/Bild\n{(profile.NativeAv1?"GPU direkt · AV1-Pakete":profile.Hybrid?"GPU direkt · HEVC-Pakete":"Standard · unkomprimierte NV12-Bilder")}");
    public volatile int Repeats;
    internal readonly System.Collections.Concurrent.ConcurrentQueue<Moment> Events=new();
    public volatile bool Overloaded;
    public volatile bool End;
    public volatile string? Error;
    public void Run(Process process,Sound? audio,CameraFeed? camera){
        try{
            using var stream=process.StandardInput.BaseStream;
            using var timer=CreateWaitableTimerEx(0,null,2,0x100002);
            var mux=new LiveMux(stream,profile,audio);
            int frame=0,updates=0,previous=0,priorSame=0,priorLate=0,slow=0;
            var vision=profile.Vision==GameVision.Off?null:new EventVision(profile.Vision,profile.Fps);
            byte[] sampleImage=new byte[vision==null?0:768*48];
            int next=0;
            var clock=new Stopwatch();long last=0;int lastLate=0,lastChanges=0;
            while(!End){
                long remaining=(long)frame*10000000/profile.Fps-clock.Elapsed.Ticks;
                if(remaining>0){
                    long due=-remaining;
                    if(!timer.IsInvalid&&SetWaitableTimer(timer,ref due,0,0,0,false))WaitForSingleObject(timer,100);
                    else Thread.Sleep((int)Math.Max(1,remaining/10000));
                }
                if(End)break;
                if(profile.Pattern)gpu.Pattern(frame);
                // Bound the wait by time left until the next output tick.
                int wait=FrameStats.Budget(profile.Fps,frame,clock.Elapsed.Ticks);
                bool fresh=gpu.Acquire(wait);
                if(frame==0&&!fresh){
                    // Wait for initialized pixels before starting the audio and video clocks.
                    Thread.Sleep(12);
                    continue;
                }
                if(gpu.CameraUpdate(camera)||fresh)gpu.ConvertFrame();
                if(fresh){updates++;Changes++;}
                if(frame==0){audio?.Begin();clock.Start();}
                bool inspect=vision!=null&&fresh&&frame>=next;
                gpu.Write(mux,Stats,fresh,inspect?sampleImage:null);
                if(inspect){
                    next=frame+Math.Max(1,profile.Fps/4);
                    if(vision!.Read(sampleImage,frame) is Moment m)Events.Enqueue(m);
                }
                Interlocked.Exchange(ref bytes,mux.VideoBytes);frame++;Frames=frame;
                long elapsed=clock.ElapsedMilliseconds;
                if(frame>1&&elapsed>frame*1000L/profile.Fps)Stats.Late++;
                if(frame%profile.Fps==0){
                    var sample=Meter;
                    History.Enqueue(new(frame/profile.Fps-1,Changes-lastChanges,Stats.Late-lastLate,sample?.Cpu??-1,sample?.Gpu??-1));
                    lastLate=Stats.Late;lastChanges=Changes;
                }
                if(elapsed-last>=1000){
                    double hz=1000d/(elapsed-last);
                    int output=frame-previous;
                    Repeats=output-updates;
                    Rate=(int)Math.Round(updates*hz);
                    int similar=Stats.Similar;
                    Live=$"{output*hz:F0} FPS · {updates*hz:F0} neu/s · {Repeats} Wdh";
                    Detail=$"Letzte {(elapsed-last)/1000d:F2} s   ·   {Live}\nGeschätzte Bildwechsel   {Math.Max(0,updates-similar+priorSame)*hz:F1}/s";
                    // Ignore idle scenes and connection recovery. Use missed output deadlines only.
                    int missed=Stats.Late-priorLate;priorLate=Stats.Late;
                    slow=!Reconnecting&&missed*10>output?Math.Min(3,slow+1):0;
                    Overloaded=slow==3;
                    priorSame=similar;previous=frame;updates=0;last=elapsed;
                }
                if(elapsed-frame*1000L/profile.Fps>2500)throw new IOException("Die Aufnahme fällt zurück. Bitte Bildrate senken oder 75 % wählen.");
            }
            mux.Complete();
        }catch(Exception e){Error=e.Message;}
        finally{gpu.Dispose();}
    }
}
