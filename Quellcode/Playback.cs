using NAudio.Wave;
using NAudio.CoreAudioApi;
namespace Game;

// Two bounded local decoders. Video presentation follows a monotonic clock.
// The editing cursor always uses original frame numbers, even for a 30 Hz preview.
static class Playback {
    static Process Start(FrameFile f,int start,string[] output){
        var args=new List<string>{"-nostdin","-v","error","-protocol_whitelist","file","-format_whitelist","mov,mp4,m4a,3gp,3g2,mj2",
            "-ss",ClipExport.Seconds(start/f.Fps)};
        if(output.Contains("rawvideo")&&f.Codec is "hevc" or "h264" && Media.Tool("ffmpeg").EndsWith("_x64.exe",StringComparison.OrdinalIgnoreCase))
            args.AddRange(["-c:v",f.Codec+"_cuvid"]);
        args.AddRange(["-i",f.Path,..output,"pipe:1"]);
        var p=Media.Build("ffmpeg",AppContext.BaseDirectory,args.ToArray());
        p.Start();p.StandardInput.Close();
        p.ErrorDataReceived+=(_,_)=>{};p.BeginErrorReadLine();
        return p;
    }
    static void End(Process p){try{if(!p.HasExited)p.Kill();}catch{}}
    static async Task Audio(FrameFile f,int start,Task play,CancellationToken cancel,Action<string> note){
        try{
            using var p=Start(f,start,["-vn","-map","0:a:0","-ar","48000","-ac","2","-f","s16le"]);
            using var reg=cancel.Register(()=>End(p));
            try{
                var buffer=new BufferedWaveProvider(new WaveFormat(48000,16,2)){BufferDuration=TimeSpan.FromSeconds(1)};
                using var output=new WasapiOut(AudioClientShareMode.Shared,true,65);
                output.Init(buffer);
                byte[] chunk=new byte[3840];
                bool started=false;
                while(!cancel.IsCancellationRequested){
                    while(buffer.BufferedBytes>48000)await Task.Delay(20,cancel);
                    int n=await p.StandardOutput.BaseStream.ReadAtLeastAsync(chunk,chunk.Length,false,cancel);
                    if(n==0)break;
                    buffer.AddSamples(chunk,0,n);
                    if(!started){await play.WaitAsync(cancel);output.Play();started=true;}
                }
                while(buffer.BufferedBytes>0)await Task.Delay(20,cancel);
            }finally{End(p);}
        }catch{if(!cancel.IsCancellationRequested)note("Vorschau ohne Ton. Wiedergabegerät prüfen.");}
    }
    public static async Task Run(FrameFile f,int start,bool sound,Action<byte[],int,int,int> render,Action<string> note,CancellationToken token){
        int w=Math.Min(f.Width,960)&~1,h=Math.Max(2,(int)(w*(double)f.Height/f.Width)&~1);
        if(h>540){h=540;w=Math.Max(2,(int)(h*(double)f.Width/f.Height)&~1);}
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(token);
        using var p=Start(f,start,["-an","-vf",$"fps=30,scale={w}:{h}:flags=fast_bilinear","-threads","2","-pix_fmt","bgra","-f","rawvideo"]);
        using var reg=cancel.Token.Register(()=>End(p));
        var go=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task audio=sound?Audio(f,start,go.Task,cancel.Token,note):Task.CompletedTask;
        byte[] bytes=new byte[w*h*4];
        int i=0;
        var clock=new Stopwatch();
        try{
            while(!token.IsCancellationRequested){
                int n=await p.StandardOutput.BaseStream.ReadAtLeastAsync(bytes,bytes.Length,false,token);
                if(n!=bytes.Length)break;
                if(i==0){clock.Start();go.TrySetResult();}
                int delay=(int)(i*1000L/30-clock.ElapsedMilliseconds);
                if(delay>0)await Task.Delay(delay,token);
                if(delay>=-100||i%8==0)render(bytes,w,h,Math.Min(f.Count-1,start+(int)Math.Round(i*f.Fps/30)));
                i++;
            }
            token.ThrowIfCancellationRequested();
            await p.WaitForExitAsync(token);
            if(p.ExitCode!=0||i==0)throw new IOException("Vorschau konnte nicht dekodiert werden.");
        }finally{cancel.Cancel();await audio;}
    }
}
