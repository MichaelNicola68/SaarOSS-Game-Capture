using NAudio.Wave;
using NAudio.CoreAudioApi;

namespace Game;

// A single fixed-rate clock for desktop and microphone, even if Windows sends no packets in silence.
sealed class Sound : IDisposable {
    
    readonly CancellationTokenSource stop=new();
    readonly List<WasapiCapture> inputs=[];
    readonly List<BufferedWaveProvider> buffers=[];
    readonly bool test;
    readonly Stopwatch timer=new();
    readonly List<AudioClock> tracks=[];
    public readonly bool Timed;
    public int Late=>tracks.Sum(t=>t.Late);
    public void WaitForTail(long samples){
        if(!Timed||test)return;
        var wait=samples/48+110-timer.ElapsedMilliseconds;
        if(wait>0)Thread.Sleep((int)Math.Min(160,wait));
    }
    public readonly bool Split;
    readonly byte[] both=new byte[7680];
    readonly SystemGain? gain;
    public void SetGain(int db)=>gain?.Set(db);

    public volatile string? Error;
    public Sound(bool desktop,bool mic,bool testSound,int db,bool split=false,bool timed=false){
        Timed=timed;
        Split=split;
        if(desktop||testSound)gain=new SystemGain(db);
        test=testSound;
        
        try {
            if(desktop) Add(new WasapiLoopbackCapture());
            if(mic) Add(new WasapiCapture());
        } catch {Dispose();throw;}
    }
    void Add(WasapiCapture source){
        inputs.Add(source);
        source.WaveFormat=new WaveFormat(48000,16,2);
        if(Timed){
            var track=new AudioClock();tracks.Add(track);
            source.DataAvailable+=(_,e)=>{
                var end=timer.Elapsed.Ticks*48000L/TimeSpan.TicksPerSecond;
                track.Add(e.Buffer.AsSpan(0,e.BytesRecorded),end);
            };
        }else{
            var buffer=new BufferedWaveProvider(source.WaveFormat){BufferDuration=TimeSpan.FromSeconds(1),DiscardOnBufferOverflow=true};
            buffers.Add(buffer);
            source.DataAvailable+=(_,e)=>buffer.AddSamples(e.Buffer,0,e.BytesRecorded);
        }
        source.RecordingStopped+=(_,e)=>{if(!stop.IsCancellationRequested)Error="Audiogerät getrennt. "+e.Exception?.Message;};
    }
    public volatile int Peak;
    public volatile bool Heard;
    public void Begin(){timer.Restart();foreach(var input in inputs)input.StartRecording();}
    public void Fill(byte[] data,byte[] other){
        if(tracks.Count>0)tracks[0].Read(data);
        if(tracks.Count>1)tracks[1].Read(other);
        if(buffers.Count>0)buffers[0].Read(data,0,data.Length);
        if(buffers.Count>1)buffers[1].Read(other,0,other.Length);
        var samples=MemoryMarshal.Cast<byte,short>(data.AsSpan());
        if(test)for(int i=0;i<samples.Length;i++)samples[i]=(short)((i/2%48<24)?1500:-1500);
        if(test&&Split){
            var mic=MemoryMarshal.Cast<byte,short>(other.AsSpan());
            for(int i=0;i<mic.Length;i++)mic[i]=(short)((i/2%96<48)?900:-900);
        }
        if(gain!=null)gain.Apply(samples,!Split&&inputs.Count>1?MemoryMarshal.Cast<byte,short>(other.AsSpan()):ReadOnlySpan<short>.Empty);
        int peak=0;
        for(int i=0;i<data.Length;i+=2)peak=Math.Max(peak,Math.Abs((int)BitConverter.ToInt16(data,i)));
        if(Split)foreach(short value in MemoryMarshal.Cast<byte,short>(other.AsSpan()))peak=Math.Max(peak,Math.Abs((int)value));
        Peak=Math.Max(peak,Peak*94/100);
        if(peak>32)Heard=true;
    }
    // A single four-channel PCM clock prevents the two stereo sources drifting apart.
    public byte[] FillBlock(byte[] left,byte[] right,byte[] interleaved){
        Fill(left,right);
        if(!Split)return left;
        var a=MemoryMarshal.Cast<byte,int>(left.AsSpan());
        var b=MemoryMarshal.Cast<byte,int>(right.AsSpan());
        var target=MemoryMarshal.Cast<byte,int>(interleaved.AsSpan());
        for(int i=0;i<a.Length;i++){target[i*2]=a[i];target[i*2+1]=b[i];}
        return interleaved;
    }
    public async Task Pump(Stream stream){
        try{
            var token=stop.Token;
            
            Begin();
            var timer=Stopwatch.StartNew();
            byte[] data=new byte[3840],other=new byte[3840];
            long blocks=0;
            while(!token.IsCancellationRequested){
                var block=FillBlock(data,other,both);
                await stream.WriteAsync(block,token).ConfigureAwait(false);
                var delay=++blocks*20-timer.ElapsedMilliseconds;
                if(delay>0)await Task.Delay((int)delay,token).ConfigureAwait(false);
            }
        } catch(Exception e){if(!stop.IsCancellationRequested)Error="Tonübertragung unterbrochen. "+e.Message;}
    }
    public void End()=>stop.Cancel();
    public void Dispose(){
        stop.Cancel();
        
        foreach(var i in inputs){try{i.StopRecording();i.Dispose();}catch{}}
    }
}

