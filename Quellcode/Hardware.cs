using Microsoft.Win32;
using NAudio.CoreAudioApi;
namespace Game;
record Adapter(string Name,uint Vendor,ulong VideoRam,ulong Luid){
    public string[] Displays{get;init;}=[];
    public string Family=>Vendor switch{0x10de=>"nvenc",0x1002=>"amf",0x8086=>"qsv",_=>""};
}
record Codec(string Key,string Label){ public override string ToString()=>Label; }
record Machine(List<Adapter> GPUs,string SystemInfo,string Audio,List<Codec> Codecs,string Report){
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool EnumDisplaySettingsEx(string name,int index,[In,Out]byte[] mode,int flags);
    public static int Hz(string name,int index=-1){
        byte[] mode=new byte[220];mode[68]=220;
        return EnumDisplaySettingsEx(name,index,mode,0)?BitConverter.ToInt32(mode,184):0;
    }
    public static string ScreenLabel(System.Windows.Forms.Screen s){
        int hz=Hz(s.DeviceName);
        return (s.Primary?Ui.T("Haupt"):"Monitor "+s.DeviceName.Last())+$"  ·  {s.Bounds.Width} × {s.Bounds.Height}"+(hz>1?$"  ·  {hz} Hz":"");
    }
    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid iid,out IntPtr factory);
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In,Out] ulong[] status);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Description{
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Name;
        public uint Vendor,Device,SubSys,Revision;
        public ulong VRam,SystemRam,SharedRam,Luid;
        public uint Flags;
    }
    delegate int Enumerate(IntPtr factory,uint i,out IntPtr adapter);
    delegate int Describe(IntPtr adapter,out Description desc);
    static T Method<T>(IntPtr o,int index) where T:Delegate=>Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o),index*IntPtr.Size));
    public static ulong AdapterId(nint gpu)=>Method<Describe>(gpu,10)(gpu,out var d)>=0?d.Luid:0;
    delegate int DescribeOutput(IntPtr output,IntPtr data);
    static string[] Outputs(nint adapter){
        var names=new List<string>();
        var get=Method<Enumerate>(adapter,7);
        var ptr=Marshal.AllocHGlobal(128);
        try{
            for(uint i=0;i<32;i++){
                if(get(adapter,i,out nint output)<0)break;
                try{
                    if(Method<DescribeOutput>(output,7)(output,ptr)>=0&&Marshal.ReadInt32(ptr,80)!=0)
                        names.Add(Marshal.PtrToStringUni(ptr,32)!.TrimEnd('\0'));
                }finally{Marshal.Release(output);}
            }
        }finally{Marshal.FreeHGlobal(ptr);}
        return names.ToArray();
    }
    public Adapter? Attached(string name)=>GPUs.FirstOrDefault(g=>g.Displays.Contains(name,StringComparer.OrdinalIgnoreCase))??(GPUs.Count==1?GPUs[0]:null);
    public IEnumerable<Codec> Ranked(string name,int width,bool preferHevc=false){
        var family=Attached(name)?.Family;
        return Codecs.Where(c=>width<=4096||!c.Key.StartsWith("h264_"))
            .OrderBy(c=>c.Key=="libx264"?2:family!=""&&family!=null&&c.Key.EndsWith("_"+family)?0:1)
            .ThenBy(c=>c.Key.StartsWith(preferHevc||width>4096?"hevc_":"h264_")?0:c.Key.StartsWith("av1_")?2:1);
    }
    public static List<Adapter> Graphics(){
        List<Adapter> list=[];
        Guid iid=new("770aae78-f26f-4dba-a829-253c83d1b387");
        if(CreateDXGIFactory1(ref iid,out var f)<0)return list;
        try{
            var enumerate=Method<Enumerate>(f,12);
            for(uint i=0;i<32&&enumerate(f,i,out var gpu)>=0;i++){
                try{if(Method<Describe>(gpu,10)(gpu,out var d)>=0&&(d.Flags&2)==0)list.Add(new(d.Name,d.Vendor,d.VRam,d.Luid){Displays=Outputs(gpu)});}
                finally{Marshal.Release(gpu);}
            }
        }finally{Marshal.Release(f);}
        return list;
    }
    public static string SoundName(DataFlow type){
        try{
            using var devices=new MMDeviceEnumerator();
            using var device=devices.GetDefaultAudioEndpoint(type,Role.Multimedia);
            return device.FriendlyName;
        }catch{return "Kein Standardgerät gefunden";}
    }
    public static async Task<Machine> Detect(string dir){
        var gpus=Graphics();
        var info=new ulong[8];info[0]=64;
        string ram=GlobalMemoryStatusEx(info)?$"{info[1]/1073741824d:F1} GB RAM":"RAM unbekannt";
        string cpu=((string?)Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString",null))?.Trim()??"CPU unbekannt";
        string system=$"{cpu} • {Environment.ProcessorCount} logische Prozessoren • {ram}";
        string sound=$"Ausgabe  ·  {SoundName(DataFlow.Render)}\nMikrofon  ·  {SoundName(DataFlow.Capture)}";
        var log=new List<string>();
        var codecs=new List<Codec>();
        try{log.Add("Videowerkzeug  ·  "+Media.Tool("ffmpeg"));Media.Tool("ffprobe");}
        catch(Exception e){return new(gpus,system,sound,codecs,e.Message);}
        List<Codec> choices=[];
        foreach(var gpu in gpus){
            var pair=gpu.Vendor switch{0x10de=>("nvenc","NVIDIA NVENC"),0x1002=>("amf","AMD AMF"),0x8086=>("qsv","Intel QSV"),_=>("","")};
            if(pair.Item1=="")continue;
            choices.Add(new("h264_"+pair.Item1,"H.264  ·  "+pair.Item2));
            choices.Add(new("hevc_"+pair.Item1,"HEVC  ·  "+pair.Item2));
            if(pair.Item1=="nvenc")choices.Add(new("av1_direct","AV1  ·  Rust / NVENC"));
            choices.Add(new("av1_"+pair.Item1,"AV1  ·  "+pair.Item2));
        }
        choices.Add(new("libx264","H.264  ·  CPU (x264)"));
        foreach(var c in choices.Distinct()){
            try{
                await Media.Check(new(dir,0,0,1280,720,30,30,c.Key,10,false,false,false));
                codecs.Add(c);log.Add("✓   "+c.Label+"   •   720p-Test bestanden"+(Media.BasicOptions(c.Key)?" (Standardoptionen)":""));
            }catch(Exception e){log.Add("–   "+c.Label+"   •   "+e.Message.Split('\n')[0].Trim());}
        }
        return new(gpus,system,sound,codecs,string.Join("\n",log));
    }
}
