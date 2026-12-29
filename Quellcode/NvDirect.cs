using System.Reflection;
using System.Security.Cryptography;
namespace Game;
sealed unsafe class NvDirect : IDisposable {
    static class Api {
        internal static readonly delegate* unmanaged[Cdecl]<nint,nint,int,int,int,int,int,nint*,int> Open;
        internal static readonly delegate* unmanaged[Cdecl]<nint,byte*,int,int> Frame;
        internal static readonly delegate* unmanaged[Cdecl]<nint,void> Close;
        static Api(){
            var path=Path.Combine(AppContext.BaseDirectory,"SaarOSS.Direct.dll");
            var expected=Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().Single(x=>x.Key=="RustHash").Value;
            using var f=File.OpenRead(path);
            if(Convert.ToHexString(SHA256.HashData(f))!=expected)throw new IOException("Prüfsumme der Rust-DLL stimmt nicht.");
            var dll=NativeLibrary.Load(path,typeof(Api).Assembly,DllImportSearchPath.System32);
            Open=(delegate* unmanaged[Cdecl]<nint,nint,int,int,int,int,int,nint*,int>)NativeLibrary.GetExport(dll,"direct_open");
            Frame=(delegate* unmanaged[Cdecl]<nint,byte*,int,int>)NativeLibrary.GetExport(dll,"direct_packet");
            Close=(delegate* unmanaged[Cdecl]<nint,void>)NativeLibrary.GetExport(dll,"direct_close");
        }
    }
    nint handle;
    readonly byte[] packet;
    public NvDirect(Profile p,nint device,nint texture){
        packet=GC.AllocateUninitializedArray<byte>(checked(Math.Max(4194304,p.Width*p.Height*2)+16384),pinned:true);
        nint h=0;
        int code=Api.Open(device,texture,p.Width,p.Height,p.Fps,p.Rate,p.NativeAv1?1:0,&h);
        if(code!=0||h==0)throw new IOException($"NVENC-Start fehlgeschlagen ({code}).");
        handle=h;
    }
    public void Encode(LiveMux? mux){
        fixed(byte* ptr=packet){
            int n=Api.Frame(handle,ptr,packet.Length-16384);
            if(n<=0)throw new IOException($"NVENC konnte das Bild nicht kodieren ({n}).");
            mux?.WritePacket(packet,n);
        }
    }
    public void Dispose(){if(handle!=0)Api.Close(handle);handle=0;}
}
sealed unsafe partial class DesktopGpu {
    nint planeY,planeUV;
    NvDirect? encoder;
    public bool Hybrid=>encoder!=null;
    nint Plane(nint texture,int format){
        int* d=stackalloc int[]{format,4,0,0,0};
        nint view;
        Check(((delegate* unmanaged<nint,nint,int*,nint*,int>)At(dev,8))(dev,texture,d,&view));
        return Own(view);
    }
    void SetupDirect(){
        int* desc=stackalloc int[]{s.Width,s.Height,1,1,103,1,0,0,128|8,0,0};
        nint texture;
        Check(((delegate* unmanaged<nint,int*,nint,nint*,int>)At(dev,5))(dev,desc,0,&texture));
        Own(texture);
        planeY=Plane(texture,61);planeUV=Plane(texture,49);
        encoder=new(s,dev,texture);
    }
    void Planes(bool active){
        nint* views=stackalloc nint[]{active?planeY:0,active?planeUV:0};
        ((delegate* unmanaged<nint,int,int,nint*,nint,void>)At(ctx,68))(ctx,1,2,views,0);
    }
}
