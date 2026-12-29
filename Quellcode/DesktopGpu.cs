namespace Game;

// x64 ABI: DXGI 1.2 / ID3D11Device / ID3D11DeviceContext. COM references owned by the capture thread.
sealed unsafe partial class DesktopGpu : IDisposable {
    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid guid,out nint factory);
    [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(nint adapter,int type,nint software,uint flags,nint levels,int count,uint sdk,out nint device,out int level,out nint context);
    [DllImport("d3dcompiler_47.dll")] static extern int D3DCompile(byte[] code,nuint len,nint source,nint macros,nint includes,string entry,string target,int flags,int flags2,out nint blob,out nint errors);
    static void Check(int hr){if(hr<0)Marshal.ThrowExceptionForHR(hr);}
    static nint At(nint ptr,int slot)=>((nint**)ptr)[0][slot];
    static void Release(nint ptr){if(ptr!=0)Marshal.Release(ptr);}
    readonly List<nint> refs=[];
    nint Own(nint ptr){refs.Add(ptr);return ptr;}
    static nint Query(nint obj,string id){
        Guid g=new(id);Check(Marshal.QueryInterface(obj,in g,out nint ptr));return ptr;
    }
    readonly Profile s;
    nint dev,ctx,dup,tex,srv,brand,shader,buf,stage,uav;
    int left,top;
    public ulong AdapterId{get;private set;}
    bool held,valid;
    public DesktopGpu(Profile settings){
        s=settings;
        try{
            if(s.Width%4!=0||s.Height%2!=0||s.Width<320||s.Height<160)throw new IOException("Abmessungen für DirectX ungeeignet.");
            if(s.Pattern){
                Device(0);
                if(s.SimulateLoss)Link=CaptureLink.Simulation();
            }else OpenOutput();
            Setup();
        }catch{Dispose();throw;}
    }
    void Device(nint adapter){
        Check(D3D11CreateDevice(adapter,adapter==0?1:0,0,32,0,0,7,out dev,out int level,out ctx));
        Own(dev);Own(ctx);
        if(level<0xb000)throw new IOException("Direct3D 11 wird benötigt.");
    }
    DisplayIdentity identity;
    public CaptureLink? Link{get;private set;}
    void DropSource(){
        try{EndFrame();}catch(COMException){}
        nint old=dup;dup=0;Release(old);
    }
    void OpenOutput(){
        Connect(false);
        Link=new CaptureLink(ReadSource,DropSource,()=>Connect(true));
    }
    void Connect(bool again){
        Guid guid=new("770aae78-f26f-4dba-a829-253c83d1b387");
        Check(CreateDXGIFactory1(ref guid,out nint factory));
        try{
            byte* desc=stackalloc byte[128];
            for(int i=0;i<32;i++){
                nint adapter;
                if(((delegate* unmanaged<nint,int,nint*,int>)At(factory,12))(factory,i,&adapter)<0)break;
                try{
                    ulong id=Machine.AdapterId(adapter);
                    if(again&&id!=identity.Adapter)continue;
                    for(int j=0;j<32;j++){
                        nint output;
                        if(((delegate* unmanaged<nint,int,nint*,int>)At(adapter,7))(adapter,j,&output)<0)break;
                        try{
                            Check(((delegate* unmanaged<nint,byte*,int>)At(output,7))(output,desc));
                            int* r=(int*)(desc+64);
                            if(r[4]==0||s.X<r[0]||s.Y<r[1]||s.X+s.SourceWidth>r[2]||s.Y+s.SourceHeight>r[3])continue;
                            var candidate=new DisplayIdentity(id,new string((char*)desc,0,32).TrimEnd('\0'),r[0],r[1],r[2],r[3]);
                            if(again&&!identity.Matches(candidate))continue;
                            if(r[5]>1)throw new IOException("Gedrehter Monitor. Bitte Kompatibilitätsmodus verwenden.");
                            if(!again){
                                left=s.X-r[0];top=s.Y-r[1];Device(adapter);
                                AdapterId=id;identity=candidate;
                            }
                            nint o1=Query(output,"00cddea8-939b-4b83-a340-a685226666cc"),d;
                            try{Check(((delegate* unmanaged<nint,nint,nint*,int>)At(o1,22))(o1,dev,&d));}
                            finally{Release(o1);}
                            dup=d;
                            return;
                        }finally{Release(output);}
                    }
                }finally{Release(adapter);}
            }
        }finally{Release(factory);}
        if(again)throw new COMException("Monitor oder Auflösung geändert.",CaptureLink.Unavailable);
        throw new IOException("Kein passender DirectX-Ausgang.");
    }
    nint Texture(int w,int h,byte[]? pixels){
        int* desc=stackalloc int[]{w,h,1,1,87,1,0,0,8,0,0};
        nint result;
        fixed(byte* ptr=pixels){
            nint* init=stackalloc nint[]{(nint)ptr,w*4};
            Check(((delegate* unmanaged<nint,int*,nint*,nint*,int>)At(dev,5))(dev,desc,ptr==null?null:init,&result));
        }
        return Own(result);
    }
    nint View(nint resource,int slot){
        nint result;
        Check(((delegate* unmanaged<nint,nint,nint,nint*,int>)At(dev,slot))(dev,resource,0,&result));
        return Own(result);
    }
    Region region;
    int Extra=>region.Width*region.Height;
    nint Buffer(bool read){
        int* desc=stackalloc int[]{s.Width*(Hybrid?96:s.Height*3/2)+(Hybrid?Extra:0),read?3:0,read?0:128,read?0x20000:0,read?0:64,read?0:4};
        nint result;
        Check(((delegate* unmanaged<nint,int*,nint,nint*,int>)At(dev,3))(dev,desc,0,&result));
        return Own(result);
    }
    static nint BlobPtr(nint b)=>((delegate* unmanaged<nint,nint>)At(b,3))(b);
    void Setup(){
        Mark logo=new(s);
        tex=Texture(s.SourceWidth,s.SourceHeight,null);srv=View(tex,7);
        brand=View(Texture(logo.Width,logo.Height,logo.Pixels),7);
        if(s.Hybrid)SetupDirect();
        if(s.Vision!=GameVision.Off)region=Region.For(s.Vision,s.Width,s.Height);
        buf=Buffer(false);stage=Buffer(true);uav=View(buf,8);
        // Combine the optional resize, watermark and NV12 conversion in one dispatch.
        if(s.Scaled||s.Camera!=null){
            int* desc=stackalloc int[]{0x15,3,3,3,0,1,1,0,0,0,0,0,0};
            nint linear;
            Check(((delegate* unmanaged<nint,int*,nint*,int>)At(dev,23))(dev,desc,&linear));
            Own(linear);
            ((delegate* unmanaged<nint,int,int,nint*,void>)At(ctx,70))(ctx,0,1,&linear);
        }
        string code=$$"""
        #define W {{s.Width}}
        #define H {{s.Height}}
        #define X0 {{logo.X}}
        #define Y0 {{logo.Y}}
        SamplerState linearSampler:register(s0);
        Texture2D<float4> image:register(t0);
        Texture2D<float4> logo:register(t1);
        RWStructuredBuffer<uint> dst:register(u0);
        float3 rgb(int2 p){
            float3 c={{(s.Scaled?"image.SampleLevel(linearSampler,(float2(p)+0.5)/float2(W,H),0).rgb":"image.Load(int3(p,0)).rgb")}};
            if(p.x>=X0 && p.y>=Y0 && p.x<X0+{{logo.Width}} && p.y<Y0+{{logo.Height}}){
                float4 ink=logo.Load(int3(p-int2(X0,Y0),0));
                c=lerp(c,ink.rgb,ink.a);
            }
            return c;
        }
        uint pack(float4 f){
            uint4 v=(uint4)round(clamp(f,0,255));
            return v.x|(v.y<<8)|(v.z<<16)|(v.w<<24);
        }
        float Y(float3 c){return 16+dot(c,float3(46.5594,156.6288,15.8118));}
        float2 UV(float3 c){
            return 128+float2(dot(c,float3(-25.664,-86.336,112)),dot(c,float3(112,-101.73,-10.27)));
        }
        [numthreads(16,8,1)]
        void main(uint3 id:SV_DispatchThreadID){
            int2 p=int2(id.x*4,id.y*2);if(p.x>=W||p.y>=H)return;
            float3 a=rgb(p),b=rgb(p+int2(1,0)),c=rgb(p+int2(2,0)),d=rgb(p+int2(3,0));
            float3 e=rgb(p+int2(0,1)),f=rgb(p+int2(1,1)),g=rgb(p+int2(2,1)),h=rgb(p+int2(3,1));
            uint pos=p.y*(W/4)+id.x;
            dst[pos]=pack(float4(Y(a),Y(b),Y(c),Y(d)));
            dst[pos+W/4]=pack(float4(Y(e),Y(f),Y(g),Y(h)));
            dst[W*H/4+id.y*(W/4)+id.x]=pack(float4(UV((a+b+e+f)*0.25),UV((c+d+g+h)*0.25)));
        }
        """;
        if(Hybrid){
            // 96 diagnostic rows and, only when enabled, the narrow event region.
            code=code.Replace("RWStructuredBuffer", "RWTexture2D<unorm float> luma:register(u1); RWTexture2D<unorm float2> chroma:register(u2); RWStructuredBuffer");
            code=code[..code.IndexOf("uint pos=")]+"""
            float4 even=round(float4(Y(a),Y(b),Y(c),Y(d)));
            float4 odd=round(float4(Y(e),Y(f),Y(g),Y(h)));
            [unroll] for(int i=0;i<4;i++){luma[p+int2(i,0)]=even[i]/255.;luma[p+int2(i,1)]=odd[i]/255.;}
            chroma[p/2]=round(UV((a+b+e+f)*0.25))/255.;
            chroma[p/2+int2(1,0)]=round(UV((c+d+g+h)*0.25))/255.;
            [unroll] for(int k=0;k<2;k++){
                uint row=p.y+k;
                uint j=((row+1)*96-1)/H;
                if((2*j+1)*H/192==row) dst[j*(W/4)+id.x]=pack(k==0?even:odd);
            }
            }
            """;
        }
        if(Hybrid&&Extra>0){
            code=code.Replace("[unroll] for(int k=0;k<2;k++){",$$"""
                if(p.x>={{region.Left}} && p.x<{{region.Left+region.Width}} && p.y>={{region.Top}} && p.y<{{region.Top+region.Height}}){
                    uint q=(96*W+(p.y-{{region.Top}})*{{region.Width}}+p.x-{{region.Left}})/4;
                    dst[q]=pack(even);
                    dst[q+{{region.Width/4}}]=pack(odd);
                }
                [unroll] for(int k=0;k<2;k++){
                """);
        }
        if(s.Pattern&&s.Motion){
            // A deterministic moving terrain, bands of fine detail and a bright pulse.
            // One changing texel supplies the clock. Both encoder paths use the same shader.
            int begin=code.IndexOf("float3 c=");
            int end=code.IndexOf("if(p.x>=X0",begin);
            code=code[..begin]+"""
                float t=round(image.Load(int3(0,0,0)).r*255.);
                float2 q=float2(p)+float2(6*t,2*t);
                float2 tile=floor(q/11.);
                float grain=frac(dot(frac(tile*float2(.131,.179)),tile.yx+13.));
                float a=sin(q.x*.026+sin(q.y*.021)*4.);
                float b=cos(q.y*.019+sin(q.x*.014)*3.);
                float d=length(float2(p)-float2(W,H)*(.5+.18*float2(sin(t*.04),cos(t*.07))));
                float flash=saturate(1.-abs(d-140.-60.*sin(t*.12))*.025);
                float3 c=saturate(float3(.21,.32,.28)+.085*(a+b)+.12*grain+flash*float3(.65,.12,.35));
                """+code[end..];
        }
        byte[] source=System.Text.Encoding.ASCII.GetBytes(WithCamera(code));
        int hr=D3DCompile(source,(nuint)source.Length,0,0,0,"main","cs_5_0",0,0,out var blob,out var error);
        try{
            if(hr<0)throw new IOException(error==0?"Shaderfehler":Marshal.PtrToStringAnsi(BlobPtr(error)));
            nuint len=((delegate* unmanaged<nint,nuint>)At(blob,4))(blob);
            nint sh;
            Check(((delegate* unmanaged<nint,nint,nuint,nint,nint*,int>)At(dev,18))(dev,BlobPtr(blob),len,0,&sh));
            shader=Own(sh);
        }finally{Release(blob);Release(error);}
        ((delegate* unmanaged<nint,nint,nint,int,void>)At(ctx,69))(ctx,shader,0,0);
        nint outView=uav;
        ((delegate* unmanaged<nint,int,int,nint*,nint,void>)At(ctx,68))(ctx,0,1,&outView,0);
    }
    void EndFrame(){
        if(!held)return;
        held=false;Check(((delegate* unmanaged<nint,int>)At(dup,14))(dup));
    }
    public int Timeouts,PointerOnly;
    public bool Acquire(int waitMs=0)=>Link!=null?Link.Read(waitMs,Environment.TickCount64):
        s.Pattern?true:throw new InvalidOperationException("DirectX-Bildquelle fehlt.");
    bool ReadSource(int waitMs){
        if(dup==0)throw new InvalidOperationException("Keine DirectX-Bildquelle.");
        long start=Stopwatch.GetTimestamp();
        for(int attempt=0;;attempt++){
            int leftMs=Math.Max(0,waitMs-(int)Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            if(TryAcquire(valid?leftMs:120,out bool cursor))return true;
            // Pointer events can arrive much faster than the target frame rate.
            // Retry inside the original time budget, with a bound on driver calls.
            if(!cursor||attempt>=15||Stopwatch.GetElapsedTime(start).TotalMilliseconds>=waitMs)return false;
        }
    }
    bool TryAcquire(int timeout,out bool cursor){
        cursor=false;
        EndFrame();
        byte* info=stackalloc byte[96];nint resource;
        int hr=((delegate* unmanaged<nint,int,byte*,nint*,int>)At(dup,8))(dup,timeout,info,&resource);
        if(hr==unchecked((int)0x887A0027)&&valid){Timeouts++;return false;}
        Check(hr);held=true;
        try{
            if(valid&&*(long*)info==0){PointerOnly++;cursor=true;return false;}
            nint input=Query(resource,"6f15aaf2-d208-4e89-9ab4-489535d34f9c");
            try{
                int* box=stackalloc int[]{left,top,0,left+s.SourceWidth,top+s.SourceHeight,1};
                ((delegate* unmanaged<nint,nint,int,int,int,int,nint,int,int*,void>)At(ctx,46))(ctx,tex,0,0,0,0,input,0,box);
            }finally{Release(input);}
        }finally{Release(resource);}
        valid=true;return true;
    }
    public void Pattern(int frame){
        // Benchmark uses generated pixels only, never the desktop texture.
        if(!s.Pattern)throw new InvalidOperationException();
        int* data=stackalloc int[64*32];
        int col=s.Motion?frame&255:(frame*23)&255;
        for(int i=0;i<64*32;i++)data[i]=unchecked((int)0xff000000)|col<<16|((255-col)<<8)|80;
        int* box=stackalloc int[6];
        box[2]=0;box[5]=1;
        if(frame==0){
            int[] grey=new int[s.SourceWidth*s.SourceHeight];Array.Fill(grey,unchecked((int)0xff374562));
            if(s.ProbeIcons)SceneTests.Draw(grey,s);
            fixed(int* ptr=grey)((delegate* unmanaged<nint,nint,int,nint,int*,int,int,void>)At(ctx,48))(ctx,tex,0,0,ptr,s.SourceWidth*4,0);
        }
        box[0]=s.Motion?0:frame*16%(s.SourceWidth-64);box[1]=s.Motion?0:s.SourceHeight/3;box[3]=box[0]+64;box[4]=box[1]+32;
        ((delegate* unmanaged<nint,nint,int,int*,int*,int,int,void>)At(ctx,48))(ctx,tex,0,box,data,64*4,0);
    }
    public void ConvertFrame(){
        if(Hybrid)Planes(true);
        nint* views=stackalloc nint[]{srv,brand,camView};
        ((delegate* unmanaged<nint,int,int,nint*,void>)At(ctx,67))(ctx,0,3,views);
        ((delegate* unmanaged<nint,int,int,int,void>)At(ctx,41))(ctx,(s.Width+63)/64,(s.Height+15)/16,1);
        if(Hybrid)Planes(false);
        views[0]=views[1]=views[2]=0;
        ((delegate* unmanaged<nint,int,int,nint*,void>)At(ctx,67))(ctx,0,3,views);
        ((delegate* unmanaged<nint,nint,nint,void>)At(ctx,47))(ctx,stage,buf);
    }
    public void Write(LiveMux? mux,FrameStats? stats=null,bool fresh=true,byte[]? sample=null){
        if(encoder!=null){
            encoder.Encode(mux);
            if(stats==null)return;
            if(!fresh){stats.Observe(false,default,s.Width,96);return;}
        }
        nint* mapped=stackalloc nint[2];
        Check(((delegate* unmanaged<nint,nint,int,int,int,nint*,int>)At(ctx,14))(ctx,stage,0,1,0,mapped));
        try{
            var pixels=new ReadOnlySpan<byte>((void*)mapped[0],s.Width*(Hybrid?96:s.Height*3/2));
            stats?.Observe(fresh,pixels,s.Width,Hybrid?96:s.Height);
            if(sample!=null&&Extra>0){
                if(Hybrid)region.Normalize(new ReadOnlySpan<byte>((byte*)mapped[0]+s.Width*96,Extra),region.Width,sample);
                else region.Normalize(pixels[(region.Top*s.Width+region.Left)..],s.Width,sample);
            }
            if(Hybrid)return;
            mux?.Write(pixels);
        }
        finally{((delegate* unmanaged<nint,nint,int,void>)At(ctx,15))(ctx,stage,0);}
    }
    public void Dispose(){
        encoder?.Dispose();
        DropSource();
        for(int i=refs.Count-1;i>=0;i--)Release(refs[i]);refs.Clear();
    }
}
