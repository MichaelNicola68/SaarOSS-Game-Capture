using System.Management;
namespace Game;

sealed record MeterValues(string Cpu,string Gpu,string Vram,string Ram,string Heat){
    public string Select(int mask){
        string[] labels=[Cpu,Gpu,Vram,Ram,Heat];
        var visible=labels.Where((_,i)=>(mask&(1<<i))!=0).ToArray();
        return string.Join("   ",visible.Take(4))+(visible.Length>4?"\n":"")+string.Join("   ",visible.Skip(4));
    }
}


// Only the busiest hardware engine of the capture adapter is reported.
// One worker owns all native handles; no driver query on the frame or UI thread.
sealed class LoadMeter : IDisposable {
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out ulong idle,out ulong kernel,out ulong user);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("pdh.dll")] static extern uint PdhOpenQueryW(nint data,nuint user,out nint query);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(nint query,string path,nuint user,out nint counter);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(nint query);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterArrayW(nint counter,uint format,ref uint bytes,out uint count,nint data);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("pdh.dll")] static extern uint PdhCloseQuery(nint query);
    // On systems without Windows GPU counters, only use NVML for an unambiguous match.
    [StructLayout(LayoutKind.Sequential)] struct NvUse { public uint Gpu,Memory; }
    [StructLayout(LayoutKind.Sequential)] struct NvRam { public ulong Total,Free,Used; }
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetCount_v2(out uint count);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index,out nint device);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(nint device,out NvUse usage);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetMemoryInfo(nint device,out NvRam memory);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlShutdown();
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(nint device,uint sensor,out uint temp);
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In,Out] ulong[] status);
    static string Physical(){
        ulong[] info=new ulong[8];info[0]=64;
        return GlobalMemoryStatusEx(info)&&info[1]>=info[2]?$"RAM {(info[1]-info[2])/1073741824d:F1}/{info[1]/1073741824d:F1} GiB":"RAM –";
    }
    static string CpuTemperature(){
        try{
            using var query=new ManagementObjectSearcher(@"root\LibreHardwareMonitor","SELECT Identifier, Name, Value FROM Sensor WHERE SensorType='Temperature'");
            query.Options.Timeout=TimeSpan.FromSeconds(2);
            using var rows=query.Get();
            foreach(ManagementObject row in rows){
                using(row){
                    var name=row["Name"] as string;
                    if(row["Identifier"] is not string id||!id.Contains("cpu",StringComparison.OrdinalIgnoreCase)||
                       name is not ("CPU Package" or "Core (Tctl/Tdie)" or "CPU (Tctl/Tdie)" or "CPU Core" or "Core (Tdie)")||row["Value"]==null)continue;
                    double v=Convert.ToDouble(row["Value"]);
                    if(v is >0 and <150)return $"{v:F0} °C";
                }
            }
        }catch{}
        return "–";
    }
    readonly CancellationTokenSource stop=new();
    readonly Task worker;
    public volatile int Cpu=-1,Gpu=-1;
    public volatile MeterValues Values=new("CPU …","GPU …","VRAM …","RAM …","CPU –   GPU –");
    public string Text=>Values.Select(31);
    public LoadMeter(ulong luid){worker=Task.Run(()=>Run(luid,stop.Token));}
    static IEnumerable<(string Name,double Value)> Items(nint counter,string key){
        if(counter==0)yield break;
        uint size=0;
        PdhGetFormattedCounterArrayW(counter,0x200,ref size,out _,0);
        if(size==0||size>8388608)yield break;
        var mem=Marshal.AllocHGlobal((int)size);
        try{
            if(PdhGetFormattedCounterArrayW(counter,0x200,ref size,out uint n,mem)!=0||n>size/24)yield break;
            for(int i=0;i<n;i++){
                var item=mem+i*24; // x64 PDH_FMT_COUNTERVALUE_ITEM_W
                if((uint)Marshal.ReadInt32(item,8)>1)continue;
                string? name=Marshal.PtrToStringUni(Marshal.ReadIntPtr(item));
                if(name==null||!name.Contains(key,StringComparison.OrdinalIgnoreCase))continue;
                double value=BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item,16));
                if(double.IsFinite(value)&&value>=0)yield return (name,value);
            }
        }finally{Marshal.FreeHGlobal(mem);}
    }
    static string Percent(double? v)=>v.HasValue?$"{Math.Clamp(v.Value,0,100):F0}%":"–";
    async Task Run(ulong luid,CancellationToken cancel){
        nint q=0,engine=0,ram=0,nv=0;
        bool nvReady=false,nvTried=false;
        string key=$"luid_0x{luid>>32:x8}_0x{(uint)luid:x8}_";
        try{
            try{
                if(luid!=0&&PdhOpenQueryW(0,0,out q)==0){
                    if(PdhAddEnglishCounterW(q,@"\GPU Engine(*)\Utilization Percentage",0,out engine)!=0)engine=0;
                    if(PdhAddEnglishCounterW(q,@"\GPU Adapter Memory(*)\Dedicated Usage",0,out ram)!=0)ram=0;
                    PdhCollectQueryData(q);
                }
            }catch{engine=ram=0;}
            Task<string>? reading=null;
            string cpuHeat="–";
            long nextReading=0;
            bool prev=GetSystemTimes(out ulong idle,out ulong kernel,out ulong user);
            while(!cancel.IsCancellationRequested){
                await Task.Delay(1000,cancel).ConfigureAwait(false);
                bool ok=GetSystemTimes(out ulong i,out ulong k,out ulong u);
                double? cpu=null,gpu=null,bytes=null;
                if(prev&&ok&&k>=kernel&&u>=user&&i>=idle){
                    ulong total=k-kernel+u-user;
                    if(total>0&&i-idle<=total)cpu=100d*(total-(i-idle))/total;
                }
                (prev,idle,kernel,user)=(ok,i,k,u);
                try{
                    if(q!=0&&(engine!=0||ram!=0)&&PdhCollectQueryData(q)==0){
                        gpu=Items(engine,key).GroupBy(x=>x.Name[x.Name.IndexOf(key,StringComparison.OrdinalIgnoreCase)..])
                            .Select(g=>(double?)g.Sum(x=>x.Value)).Max();
                        var usage=Items(ram,key).ToArray();
                        if(usage.Length>0)bytes=usage.Sum(x=>x.Value);
                    }
                }catch{engine=ram=0;}
                if(!nvTried&&luid!=0){
                    nvTried=true;
                    try{
                        var cards=Machine.Graphics().Where(g=>g.Vendor==0x10de).ToArray();
                        if(cards.Length==1&&cards[0].Luid==luid&&(nvReady=nvmlInit_v2()==0)&&
                            nvmlDeviceGetCount_v2(out uint count)==0&&count==1&&nvmlDeviceGetHandleByIndex_v2(0,out var card)==0)nv=card;
                    }catch{nv=0;}
                }
                if(nv!=0){
                    try{
                        if(gpu==null&&nvmlDeviceGetUtilizationRates(nv,out var use)==0)gpu=use.Gpu;
                        if(bytes==null&&nvmlDeviceGetMemoryInfo(nv,out var memory)==0)bytes=memory.Used;
                    }catch{nv=0;}
                }
                string gpuHeat="–";
                try{if(nv!=0&&nvmlDeviceGetTemperature(nv,0,out uint t)==0&&t is >0 and <150)gpuHeat=$"{t} °C";}catch{}
                if(reading is {IsCompletedSuccessfully:true}){
                    cpuHeat=reading.Result;reading=null;
                    nextReading=Environment.TickCount64+(cpuHeat=="–"?30000:2000);
                }
                if(reading==null&&Environment.TickCount64>=nextReading)reading=Task.Run(CpuTemperature);
                Cpu=cpu.HasValue?(int)Math.Clamp(Math.Round(cpu.Value),0,100):-1;
                Gpu=gpu.HasValue?(int)Math.Clamp(Math.Round(gpu.Value),0,100):-1;
                Values=new($"CPU {Percent(cpu)}",$"GPU {Percent(gpu)}","VRAM "+(bytes.HasValue?$"{bytes/1073741824d:F1} GiB":"–"),
                    Physical(),$"CPU {cpuHeat}   GPU {gpuHeat}");
            }
        }catch(OperationCanceledException){}catch{Values=new("CPU –","GPU –","VRAM –","RAM –","Temperaturen –");}
        finally{
            if(q!=0)PdhCloseQuery(q);
            if(nvReady)try{nvmlShutdown();}catch{}
        }
    }
    public void Dispose(){
        stop.Cancel();
        _=worker.ContinueWith(_=>stop.Dispose(),TaskScheduler.Default);
    }
}
