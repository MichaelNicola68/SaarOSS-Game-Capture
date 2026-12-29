global using System;
global using System.IO;
global using System.Diagnostics;
global using System.Linq;
global using System.Collections.Generic;
global using System.Threading;
global using System.Threading.Tasks;
global using System.Runtime.InteropServices;
global using System.Text.Json;
using System.Globalization;
using Microsoft.Win32.SafeHandles;
namespace Game;

record Profile(string Folder,int X,int Y,int Width,int Height,int Fps,int Seconds,string Encoder,int Rate,bool SystemSound,bool Mic,bool Pointer,bool Test=false,bool TestSound=false,bool Direct=true,bool Pattern=false,int GainDb=SystemGain.DefaultDb,int OriginalWidth=0,int OriginalHeight=0,bool Hybrid=false,bool Motion=false,bool SimulateLoss=false,int MarkCorner=0,bool Split=false,CameraConfig? Camera=null,GameVision Vision=GameVision.Off){
    internal bool SyncAudio{get;init;}=true;
    internal bool ProbeIcons{get;init;}
    public bool NativeAv1=>Encoder=="av1_direct";
    public bool StereoTracks=>Split&&(TestSound||(SystemSound&&Mic));
    public bool CanHybrid=>Direct&&!Pointer&&!Test&&(Encoder=="hevc_nvenc"||NativeAv1);
    public int SourceWidth=>OriginalWidth==0?Width:OriginalWidth;
    public int SourceHeight=>OriginalHeight==0?Height:OriginalHeight;
    public bool Scaled=>OriginalWidth!=0;
    public Profile Reduced(){
        int w=(SourceWidth*3/4)&~3,h=(SourceHeight*3/4)&~1;
        if(w<320||h<160)return this;
        return this with{OriginalWidth=SourceWidth,OriginalHeight=SourceHeight,Width=w,Height=h};
    }
    public string Size=>$"{Width}x{Height}";
    public string Input=>$"{Size} • {Fps} FPS • {Encoder}";
}
record Film(string Path,double Duration,int Width,int Height,bool Sound,string Codec){
    public int AudioTracks{get;init;}
    public int Frames{get;init;}
    public double VideoSeconds{get;init;}
    public double AudioSeconds{get;init;}
    public string? Report{get;init;}
    public string? ReportError{get;init;}
}

static class Media {
    public static string? ToolFolder;
    public static TrustedTools? Remembered;
    public static bool BlockDefault;
    static bool Matches(string path,string expected){
        if(!File.Exists(path))return false;
        using var f=File.OpenRead(path);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(f))==expected;
    }
    public static string Tool(string name){
        if(ToolFolder==null&&BlockDefault)throw new IOException(Ui.Pick("Videowerkzeuge bitte erneut bestätigen.","Please confirm the video tools again."));
        if(Remembered!=null&&ToolFolder==Remembered.Folder)return Remembered.Checked(name);
        var tools=ToolFolder??Path.Combine(AppContext.BaseDirectory,"Werkzeuge");
        if(File.Exists(Path.Combine(tools,"ffmpeg.exe"))&&File.Exists(Path.Combine(tools,"ffprobe.exe")))return Path.Combine(tools,name+".exe");
        var dir=@"D:\Program Files\Audials\Audials 2024";
        string candidate=Path.Combine(dir,name+"_x64.exe");
        if(ToolFolder==null&&Matches(candidate,name=="ffmpeg"?"152CE647DED7055CEA49132BDB3063FC9E8878D5E7A3FE15A75FCAA2C242EAA0":"C5ECDB8824710C28DD8156E645351D459D989B62A562A3F17D486EC4DC837A1E"))return candidate;
        throw new IOException("Bitte ffmpeg.exe und ffprobe.exe in den Programmordner „Werkzeuge“ legen.");
    }
    public static Process Build(string tool,string cwd,params string[] args){
        var p=new Process{StartInfo=new(Tool(tool)){WorkingDirectory=cwd,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true}};
        foreach(var a in args)p.StartInfo.ArgumentList.Add(a);
        return p;
    }
    public static async Task<string> Run(Process p,int timeout=10000){
        using(p){
            p.Start();
            p.StandardInput.Close();
            var error=p.StandardError.ReadToEndAsync();
            var output=p.StandardOutput.ReadToEndAsync();
            using var cts=new CancellationTokenSource(timeout);
            try{await p.WaitForExitAsync(cts.Token);}
            catch(OperationCanceledException){if(!p.HasExited)p.Kill();throw new IOException("Zeitlimit für Videowerkzeug überschritten.");}
            string msg=await error;
            if(p.ExitCode!=0)throw new IOException(msg.Length==0?"Das Videowerkzeug meldet einen Fehler.":msg[..Math.Min(msg.Length,800)]);
            return await output;
        }
    }
    public static async Task<Film> Probe(string file){
        var output=await Run(Build("ffprobe",AppContext.BaseDirectory,"-v","error","-protocol_whitelist","file","-format_whitelist","mov,mp4,m4a,3gp,3g2,mj2","-show_entries","format=duration:stream=codec_type,width,height,codec_name,duration,nb_frames","-of","json",file));
        using var doc=JsonDocument.Parse(output);
        var list=doc.RootElement.GetProperty("streams").EnumerateArray().ToArray();
        var v=list.First(s=>s.GetProperty("codec_type").GetString()=="video");
        double d=double.Parse(doc.RootElement.GetProperty("format").GetProperty("duration").GetString()!,CultureInfo.InvariantCulture);
        if(!double.IsFinite(d)||d<=0)throw new IOException("Unlesbare Videodauer.");
        static double Seconds(JsonElement track)=>track.ValueKind==JsonValueKind.Object&&track.TryGetProperty("duration",out var sec)&&
            double.TryParse(sec.GetString(),NumberStyles.Float,CultureInfo.InvariantCulture,out double t)&&double.IsFinite(t)&&t>0?t:0;
        var audio=list.FirstOrDefault(x=>x.GetProperty("codec_type").GetString()=="audio");
        return new Film(file,d,v.GetProperty("width").GetInt32(),v.GetProperty("height").GetInt32(),list.Any(s=>s.GetProperty("codec_type").GetString()=="audio"),v.GetProperty("codec_name").GetString()!){
            AudioTracks=list.Count(x=>x.GetProperty("codec_type").GetString()=="audio"),
            Frames=v.TryGetProperty("nb_frames",out var count)&&int.TryParse(count.GetString(),out var n)?n:0,
            VideoSeconds=Seconds(v),AudioSeconds=Seconds(audio)
        };
    }
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string,bool> basic=new();
    public static bool BasicOptions(string key)=>basic.ContainsKey(key);
    public static bool OtherGpu(string key)=>key.EndsWith("_amf")||key.EndsWith("_qsv");
    public static string EncoderArgs(string encoder)=>BasicOptions(encoder)?"-c:v "+encoder:encoder switch{
        "av1_nvenc"=>"-c:v av1_nvenc -preset p3 -tune ll",
        "hevc_nvenc"=>"-c:v hevc_nvenc -preset p3 -tune ll",
        "h264_nvenc"=>"-c:v h264_nvenc -preset p3 -tune ll",
        "h264_amf" or "hevc_amf" or "av1_amf"=>"-c:v "+encoder+" -quality speed",
        "h264_qsv" or "hevc_qsv" or "av1_qsv"=>"-c:v "+encoder+" -preset veryfast",
        "libx264"=>"-c:v libx264 -preset ultrafast -tune zerolatency",
        _=>throw new ArgumentException("Unbekannter Encoder.")
    };
    public static async Task<double> Speed(Profile s,int frames=360){
        if(s.NativeAv1)return await NativeAv1.Test(s,frames);
        await Check(s);
        var proc=Build("ffmpeg",AppContext.BaseDirectory,["-v","error","-f","lavfi","-i","testsrc2=s="+s.Size+":r="+s.Fps,"-frames:v",frames.ToString(),"-pix_fmt",OtherGpu(s.Encoder)?"nv12":"yuv420p",..EncoderArgs(s.Encoder).Split(' '),"-b:v",s.Rate+"M","-maxrate",s.Rate+"M","-bufsize",s.Rate*2+"M","-bf","0","-g",s.Fps.ToString(),"-force_key_frames","expr:gte(t,n_forced*1)","-f","null","-"]);
        var t=Stopwatch.StartNew();
        await Run(proc,30000);
        return frames/t.Elapsed.TotalSeconds;
    }
    public static async Task Check(Profile s){
        Tool("ffprobe");
        if(s.NativeAv1){await NativeAv1.Test(s,5);return;}
        if(s.Width>4096&&s.Encoder.StartsWith("h264_"))throw new IOException("Für die volle Monitorbreite bitte HEVC oder AV1 wählen.");
        if(OtherGpu(s.Encoder)||s.Encoder.StartsWith("av1_")||s.Fps>60){
            try{await VerifyFormat(s,EncoderArgs(s.Encoder));}
            catch(IOException)when(OtherGpu(s.Encoder)&&!BasicOptions(s.Encoder)){
                // Some FFmpeg builds expose the encoder but reject its speed preset.
                await VerifyFormat(s,"-c:v "+s.Encoder);
                basic.TryAdd(s.Encoder,true);
            }
            return;
        }
        await Run(Build("ffmpeg",AppContext.BaseDirectory,["-v","error","-f","lavfi","-i","testsrc2=s="+s.Size+":r="+s.Fps,"-frames:v","3",..EncoderArgs(s.Encoder).Split(' '),"-f","null","-"]));
    }
    static async Task VerifyFormat(Profile s,string args){

            // Exercise the same GOP and pixel format, and verify an MP4 round-trip.
            string temp=Path.Combine(Path.GetTempPath(),"SaarOSS-Probe-"+Guid.NewGuid().ToString("N")+".mp4");
            try{
                await Run(Build("ffmpeg",AppContext.BaseDirectory,["-nostdin","-v","error","-n","-f","lavfi","-i","testsrc2=s="+s.Size+":r="+s.Fps,"-frames:v","5","-pix_fmt",s.Encoder=="libx264"?"yuv420p":"nv12",..args.Split(' '),"-b:v",s.Rate+"M","-maxrate",s.Rate+"M","-bufsize",s.Rate*2+"M","-bf","0","-g",s.Fps.ToString(),"-force_key_frames","expr:gte(t,n_forced*1)",temp]));
                var film=await Probe(temp);
                if(film.Codec!=(s.Encoder=="libx264"?"h264":s.Encoder.Split('_')[0])||film.Width!=s.Width||film.Height!=s.Height)throw new IOException("Testbild des Encoders ungültig.");
                await Run(Build("ffmpeg",AppContext.BaseDirectory,"-v","error","-xerror","-i",temp,"-frames:v","1","-f","null","-"));
            }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static long Free(string dir){
        string root=Path.GetPathRoot(Path.GetFullPath(dir))!;
        if(root.Length!=3||new DriveInfo(root).DriveType==DriveType.Network)throw new IOException("Bitte einen lokalen Aufnahmeordner wählen.");
        return new DriveInfo(root).AvailableFreeSpace;
    }
}

// End the child encoder when the UI is killed or crashes.
sealed class EncoderJob : IDisposable {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern SafeFileHandle CreateJobObject(IntPtr attributes,string? name);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool SetInformationJobObject(SafeFileHandle h,int type,byte[] data,int length);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool AssignProcessToJobObject(SafeFileHandle h,IntPtr process);
    readonly SafeFileHandle h=CreateJobObject(IntPtr.Zero,null);
    public void Attach(Process p){
        byte[] limits=new byte[144];
        BitConverter.GetBytes(0x2000).CopyTo(limits,16);
        if(h.IsInvalid||!SetInformationJobObject(h,9,limits,limits.Length)||!AssignProcessToJobObject(h,p.Handle))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(),"Windows konnte den Aufnahmeschutz nicht aktivieren.");
    }
    public void Dispose()=>h.Dispose();
}
