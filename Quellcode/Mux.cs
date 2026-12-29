using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
namespace Game;
sealed class Mark {
    public readonly int Width,Height,Margin,X,Y;
    public readonly byte[] Pixels;
    public Mark(Profile s){
        float px=Math.Clamp(Math.Min(s.Height/61f,s.Width/25f),10,42);
        Width=((int)(px*16)+1)&~1;Height=((int)(px*3.4f)+1)&~1;
        Margin=(int)px;
        X=s.MarkCorner switch{1 or 2=>Margin,4 or 5=>(s.Width-Width)/2,_=>s.Width-Width-Margin};
        Y=s.MarkCorner is 1 or 3 or 4?Margin:s.Height-Height-Margin;
        using var img=new Bitmap(Width,Height,PixelFormat.Format32bppArgb);
        using var g=Graphics.FromImage(img);
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var font=new Font("Segoe UI",px,FontStyle.Regular,GraphicsUnit.Pixel);
        using var shadow=new SolidBrush(Color.FromArgb(120,0,0,0));
        using var white=new SolidBrush(Color.FromArgb(148,255,255,255));
        using var format=new StringFormat{Alignment=StringAlignment.Far};
        void Line(string text,float y){
            g.DrawString(text,font,shadow,Width-2,y+1,format);
            g.DrawString(text,font,white,Width-3,y,format);
        }
        Line("Erstellt mit SaarOSS Game Capture",1);
        Line("saaross.de",px*1.35f);
        var bits=img.LockBits(new Rectangle(0,0,Width,Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        Pixels=new byte[Width*Height*4];Marshal.Copy(bits.Scan0,Pixels,0,Pixels.Length);img.UnlockBits(bits);
    }
}

// Unindexed AVI on stdin. Rational PCM clock. At 90 fps one second consists of 60 short and 30 long blocks.
sealed class LiveMux {
    readonly Stream stream;
    readonly int fps;
    int carry,waiting;
    readonly int hold;
    // AVI chunks may be interleaved with a small lead for video. This lets
    // WASAPI deliver a whole packet before its samples are consumed.
    bool AudioDue()=>audio!=null&&++waiting>hold;
    public void Complete(){
        if(audio==null||waiting==0)return;
        audio.WaitForTail(SamplePairs+(long)waiting*48000/fps);
        while(waiting>0){
            var block=NextAudio();
            stream.Write(audioHeader);stream.Write(block);Writes+=2;
        }
    }
    readonly byte[] extra,extraOther,joined,joinedExtra;
    public long SamplePairs{get;private set;}
    public int Writes{get;private set;}
    public long VideoBytes{get;private set;}
    readonly Sound? audio;
    readonly byte[] pcm,other;
    readonly byte[] videoHeader,audioHeader;
    static byte[] Tag(string id,int size)=>[..Encoding.ASCII.GetBytes(id),..BitConverter.GetBytes(size)];
    public LiveMux(Stream output,Profile s,Sound? sound){
        stream=output;audio=sound;bool compressed=s.Hybrid;fps=s.Fps;
        hold=sound?.Timed==true?(fps*140+999)/1000:0;
        int n=s.Width*s.Height*3/2, samples=48000/s.Fps;
        pcm=new byte[samples*4];other=new byte[pcm.Length];
        extra=new byte[pcm.Length+4];extraOther=new byte[extra.Length];
        int unit=sound?.Split==true?8:4;
        joined=new byte[pcm.Length*2];joinedExtra=new byte[extra.Length*2];
        videoHeader=Tag(compressed?"00dc":"00db",n);audioHeader=Tag("01wb",pcm.Length);
        using var ms=new MemoryStream();
        using var w=new BinaryWriter(ms);
        void Four(string z)=>w.Write(Encoding.ASCII.GetBytes(z));
        void Words(params int[] values){foreach(var v in values)w.Write(v);}
        void List(string name,Action content){
            Four("LIST");long pos=ms.Position;Words(0);Four(name);content();
            long end=ms.Position;ms.Position=pos;Words((int)(end-pos-4));ms.Position=end;
        }
        Four("RIFF");Words(-1);Four("AVI ");
        List("hdrl",()=>{
            Four("avih");Words(56,1000000/s.Fps,n*s.Fps,0,0x100,0,0,audio==null?1:2,n,s.Width,s.Height,0,0,0,0);
            List("strl",()=>{
                Four("strh");Words(56);Four("vids");Four(s.NativeAv1?"AV01":compressed?"HEVC":"NV12");
                Words(0,0,0,1,s.Fps,0,0,n,-1,0,0,(s.Height<<16)|s.Width);
                Four("strf");Words(40,40,s.Width,s.Height,12<<16|1);Four(s.NativeAv1?"AV01":compressed?"HEVC":"NV12");Words(n,0,0,0,0);
            });
            if(audio!=null)List("strl",()=>{
                Four("strh");Words(56);Four("auds");Words(0,0,0,0,unit,48000*unit,0,0,samples*unit,-1,unit,0,0);
                Four("strf");Words(16,(unit/2)<<16|1,48000,48000*unit,16<<16|unit);
            });
        });
        Four("LIST");Words(-1);Four("movi");ms.WriteTo(output);
    }
    byte[] NextAudio(){
        waiting--;
        carry+=48000%fps;
        bool more=carry>=fps;
        if(more)carry-=fps;
        var block=more?extra:pcm;
        SamplePairs+=block.Length/4;
        block=audio!.FillBlock(block,more?extraOther:other,more?joinedExtra:joined);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(audioHeader.AsSpan(4),block.Length);
        return block;
    }
    public void Write(ReadOnlySpan<byte> pixels){
        VideoBytes+=pixels.Length;
        stream.Write(videoHeader);stream.Write(pixels);Writes+=2;
        if(AudioDue()){var block=NextAudio();stream.Write(audioHeader);stream.Write(block);Writes+=2;}
    }
    // Rust already supplied the AVI chunk header and alignment byte.
    // Append PCM in the same reusable buffer before one synchronous pipe write.
    public void WritePacket(byte[] packet,int bytes){
        VideoBytes+=bytes;
        int n=8+bytes+(bytes&1);
        if(AudioDue()){
            var block=NextAudio();
            audioHeader.CopyTo(packet,n);
            block.CopyTo(packet,n+8);
            n+=8+block.Length;
        }
        stream.Write(packet,0,n);Writes++;
    }
}
