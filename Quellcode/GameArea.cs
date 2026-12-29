using System.Drawing;
using System.Drawing.Imaging;
namespace Game;

// Measurements describe one symmetric margin per axis, in physical pixels.
// No screenshot or window title is kept. Resolution is locked for the whole session.
readonly record struct BorderSize(int Side,int Top) {
    public Profile Apply(Profile p)=>p with{X=p.X+Side,Y=p.Y+Top,Width=p.Width-2*Side,Height=p.Height-2*Top};
    public static Profile ThreeToOne(Profile p){
        int unit=Math.Min(p.Width/12,p.Height/4);
        int w=unit*12,h=unit*4;
        return p with{X=p.X+(p.Width-w)/2,Y=p.Y+(p.Height-h)/2,Width=w,Height=h};
    }
}
static class GameArea {
    const int Samples=5;
    // Estimate boundaries centrally. Validate the entire discarded surface below.
    // The test requires a broad transition from black to active image, not just one bright pixel.
    static int Edge(ReadOnlySpan<byte> pixels,int width,int height,int stride,bool vertical,bool far){
        int along=vertical?height:width,across=vertical?width:height;
        int maximum=along*30/100;
        int step=Math.Max(1,across/112);
        int start=across/8,stop=across-start;
        int count=(stop-start+step-1)/step;
        int streak=0,first=-1,black=0;
        for(int i=0;i<maximum+8;i++){
            int pos=far?along-1-i:i;
            int k=vertical?pos*stride+start*4:start*stride+pos*4;
            int dk=vertical?step*4:step*stride;
            int lit=0,bright=0;
            for(int j=start;j<stop;j+=step,k+=dk){
                int max=Math.Max(pixels[k],Math.Max(pixels[k+1],pixels[k+2]));
                if(max>5)lit++;
                if(max>=10)bright++;
            }
            if(lit*25<=count)black++;
            if(lit*7>=count&&bright*16>=count){
                if(streak++==0)first=i;
                if(streak==8){
                    if(first<Math.Max(12,along/200)||first>maximum||black*100<first*97)return 0;
                    return first;
                }
            }else streak=0;
        }
        return 0;
    }
    static int Pair(int a,int b){
        if(a<=0||b<=0||Math.Abs(a-b)>4)return 0;
        // Chroma subsampling may color one boundary pixel of an otherwise black bar.
        // Never round inward, even for a single pixel.
        return Math.Min(a,b);
    }
    internal static BorderSize Measure(ReadOnlySpan<byte> pixels,int w,int h,int stride,bool smart=false){
        if(w<320||h<160||stride<w*4||pixels.Length<(long)stride*h)return default;
        int side=Pair(Edge(pixels,w,h,stride,false,false),Edge(pixels,w,h,stride,false,true));
        int top=Pair(Edge(pixels,w,h,stride,true,false),Edge(pixels,w,h,stride,true,true));
        if(w-2*side<320||h-2*top<160)return default;
        // An almost black screen with a small logo or dialog is not a game area.
        if(side+top>0){
            int seen=0,total=0;
            for(int y=h/4;y<h*3/4;y+=Math.Max(1,h/40))
                for(int x=w/4;x<w*3/4;x+=Math.Max(1,w/60)){
                    int i=y*stride+4*x;
                    if(Math.Max(pixels[i],Math.Max(pixels[i+1],pixels[i+2]))>=24)seen++;
                    total++;
                }
            if(seen*8<total)return default;
        }
        if(side+top==0)return default;
        // A narrow intro is weak evidence for the eventual game width. On 32:9
        // preserve at least a full-height 3:1 image. Never infer a vertical crop
        // from a cinematic on an ultrawide monitor.
        if(w>2*h){
            int minWidth=w>3*h?3*h:w*9/10;
            if(top!=0||w-2*side<minWidth)return default;
        }
        // A decoration can extend a few pixels beyond the main playing field.
        // Reduce both cuts by the same amount. Never discard even a faint RGB detail.
        if(smart){
            int safeSide=side,safeTop=top;
            for(int y=0;y<h;y++){
                var row=MemoryMarshal.Cast<byte,uint>(pixels.Slice(y*stride,w*4));
                int dy=Math.Min(y,h-y-1);
                if(dy<safeTop){
                    foreach(uint value in row)if((value&0xffffff)!=0){safeTop=dy;break;}
                }
                for(int x=0;x<safeSide;x++){
                    if(((row[x]|row[w-1-x])&0xffffff)!=0){safeSide=x;break;}
                }
                if(side-safeSide>64||top-safeTop>64)return default;
            }
            return new(safeSide<12?0:safeSide,safeTop<12?0:safeTop);
        }
        // Every proposed margin must be black, including HUD elements at the
        // corners. Ignore alpha. Only runs before capture or on a still image.
        for(int y=0;y<h;y++){
            var row=MemoryMarshal.Cast<byte,uint>(pixels.Slice(y*stride,w*4));
            if(y<top||y>=h-top){
                if(!Black(row))return default;
            }else if(side>0&&(!Black(row[..side])||!Black(row[(w-side)..])))return default;
        }
        return new(side,top);
    }
    static bool Black(ReadOnlySpan<uint> row){
        foreach(uint value in row){
            if((value&0x00ffffff)!=0&&
               ((value&255)>5||((value>>8)&255)>5||((value>>16)&255)>5))return false;
        }
        return true;
    }
    static int Stable(IEnumerable<int> values){
        var a=values.Order().ToArray();
        if(a.Length!=Samples||a[0]<=0||a[^1]-a[0]>4)return 0;
        return a[0];
    }
    internal static BorderSize Consensus(IEnumerable<BorderSize> set,int width){
        var arr=set.ToArray();
        int x=Stable(arr.Select(t=>t.Side)),y=Stable(arr.Select(t=>t.Top));
        // Round outward to the four-pixel blocks used in the Direct3D conversion.
        if(x>0&&(width-2*x)%4!=0)x--;
        return new(x,y);
    }
    internal static unsafe BorderSize FromBitmap(Bitmap bitmap,bool smart=false){
        var rect=new Rectangle(0,0,bitmap.Width,bitmap.Height);
        var bits=bitmap.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try{
            if(bits.Stride<=0)return default;
            return Measure(new ReadOnlySpan<byte>((void*)bits.Scan0,checked(bits.Stride*bits.Height)),bits.Width,bits.Height,bits.Stride,smart);
        }finally{bitmap.UnlockBits(bits);}
    }
    internal sealed class Window {
        readonly Queue<BorderSize> recent=new();
        public BorderSize Push(BorderSize sample,int width){
            if(recent.Count==Samples)recent.Dequeue();
            recent.Enqueue(sample);
            if(recent.Count<Samples)return default;
            var agreed=Consensus(recent,width);
            // The current sample must still support the crop.
            if(sample.Side==0)agreed=agreed with{Side=0};
            if(sample.Top==0)agreed=agreed with{Top=0};
            return agreed;
        }
    }
    internal static bool MatchesWide(Profile p,BorderSize b){
        var target=BorderSize.ThreeToOne(p);
        return target.Width<p.Width&&target.Height==p.Height&&b.Side>0&&b.Top==0
            &&p.Width-2*b.Side==target.Width;
    }
    public static Profile Detect(Profile source,bool wait=false,CancellationToken cancel=default,bool wide=false){
        if(wide&&source.Width<=source.Height*3)
            throw new IOException("Für die 3:1-Erkennung muss der Monitor breiter als 3:1 sein.");
        int deadline=wide?90000:45000;
        using var bitmap=new Bitmap(source.Width,source.Height,PixelFormat.Format32bppArgb);
        var window=new Window();
        var clock=Stopwatch.StartNew();
        int limit=source.Width>2*source.Height?11:Samples;
        for(int i=0;wait?clock.ElapsedMilliseconds<deadline:i<limit;i++){
            if(i!=0){if(cancel.CanBeCanceled)cancel.WaitHandle.WaitOne(wait?240:85);else Thread.Sleep(85);}
            cancel.ThrowIfCancellationRequested();
            using(var g=Graphics.FromImage(bitmap))
                g.CopyFromScreen(source.X,source.Y,0,0,bitmap.Size,CopyPixelOperation.SourceCopy);
            var border=window.Push(FromBitmap(bitmap),source.Width);
            if(!wait&&i+1<limit)continue;
            if(wide){
                if(MatchesWide(source,border))return BorderSize.ThreeToOne(source);
            }else if(wait?border.Side>0:border!=default)return border.Apply(source);
        }
        if(wide&&wait)throw new IOException("Kein stabiler 3:1-Bereich in 90 Sekunden. Aufnahme nicht gestartet. Bei Vollbild bitte den Bildbereich ändern.");
        if(wait)throw new IOException("Keine stabilen Seitenränder in 45 Sekunden. Es wurde keine Aufnahme gestartet. Bitte Bildbereich wählen.");
        return source;
    }

    internal static bool Visible(Bitmap b){
        int n=0;
        for(int j=1;j<12;j++)for(int i=1;i<20;i++){
            var c=b.GetPixel(i*b.Width/20,j*b.Height/12);
            if(Math.Max(c.R,Math.Max(c.G,c.B))>=24)n++;
        }
        return n>=76;
    }
    // Require five visible frames. Use the smallest confirmed black strip,
    // allowing small changes in the decorative edge from frame to frame.
    internal static BorderSize SafeRange(IReadOnlyCollection<BorderSize> set,int width){
        if(set.Count!=Samples)return default;
        int Common(Func<BorderSize,int> axis){
            int n=set.Min(axis);
            return n>=12&&set.Max(axis)-n<=64?n:0;
        }
        // Allow a small guard for HUD ornaments that appear only later.
        int cushion=Math.Clamp(width/400,2,16);
        int x=Math.Max(0,Common(b=>b.Side)-cushion);
        if(x>0&&(width-2*x)%4!=0)x--;
        return new(x,Math.Max(0,Common(b=>b.Top)-Math.Clamp(cushion/2,1,8)));
    }
    public static Profile Smart(Profile source,CancellationToken cancel,bool inspect=false){
        using var bitmap=new Bitmap(source.Width,source.Height,PixelFormat.Format32bppArgb);
        var clock=Stopwatch.StartNew();
        var samples=new List<BorderSize>();
        while(clock.ElapsedMilliseconds<(inspect?2200:45000)){
            cancel.ThrowIfCancellationRequested();
            using(var g=Graphics.FromImage(bitmap))
                g.CopyFromScreen(source.X,source.Y,0,0,bitmap.Size,CopyPixelOperation.SourceCopy);
            if(!Visible(bitmap))samples.Clear();
            else{
                samples.Add(FromBitmap(bitmap,true));
                if(samples.Count==Samples)return SafeRange(samples,source.Width).Apply(source);
            }
            if(cancel.WaitHandle.WaitOne(200))cancel.ThrowIfCancellationRequested();
        }
        return source;
    }

    internal static void Verify(){
        const int W=5120,H=1440;
        using var bmp=new Bitmap(W,H,PixelFormat.Format32bppArgb);
        BorderSize Paint(int l,int r,int t,int b,Color inside,Color outside){
            using(var g=Graphics.FromImage(bmp)){
                g.Clear(outside);
                using var brush=new SolidBrush(inside);
                g.FillRectangle(brush,l,t,W-l-r,H-t-b);

            }
            return FromBitmap(bmp);
        }
        var normal=Paint(400,400,0,0,Color.DarkSlateGray,Color.Black);
        void Must(bool ok,string msg){if(!ok)throw new IOException("Bereichstest: "+msg);}
        Must(normal==new BorderSize(400,0),"Ultrawide");
        bmp.SetPixel(14,7,Color.Yellow);
        Must(FromBitmap(bmp)==default,"Chat in der Ecke");
        Paint(400,400,0,0,Color.Teal,Color.Black);
        bmp.SetPixel(W-5,H-3,Color.FromArgb(0,0,9));
        Must(FromBitmap(bmp)==default,"Schwaches Detail rechts unten");
        Must(Paint(1280,1280,0,0,Color.Sienna,Color.Black)==default,"Helles 16:9-Intro");
        Must(Paint(880,880,0,0,Color.Teal,Color.Black)==default,"Schmales Breitbild-Intro");
        Must(Paint(402,402,0,0,Color.Teal,Color.Black)==default,"Knapp unter 3:1");
        Must(Paint(398,398,0,0,Color.Teal,Color.Black)==new BorderSize(398,0),"Breiter als 3:1");
        Must(Paint(400,399,0,0,Color.Teal,Color.Black)==new BorderSize(399,0),"Nicht nach innen runden");
        Must(Paint(0,0,0,0,Color.Red,Color.Black)==default,"Vollbild");
        Must(Paint(0,0,120,120,Color.DarkSlateBlue,Color.Black)==default,"Ultrawide-Kinovorspann");
        Must(Paint(400,400,120,120,Color.Sienna,Color.FromArgb(4,4,4))==default,"Ultrawide mit vier Balken");
        Must(Paint(400,200,0,0,Color.White,Color.Black)==default,"asymmetrisch");
        Must(Paint(400,400,0,0,Color.Black,Color.Black)==default,"Ladebild");
        Must(Paint(400,400,0,0,Color.White,Color.FromArgb(18,18,18))==default,"Dunkelgrau");
        Must(Consensus([normal,normal,normal,default,normal],W)==default,"Ein Vollbild verhindert den Zuschnitt");
        Must(Consensus([normal,default,normal,default,normal],W)==default,"wechselnd");
        Must(Consensus([normal,normal,new(360,0),normal,normal],W)==default,"widersprüchlich");
        Window window=new();
        for(int i=0;i<36;i++)Must(window.Push(default,W)==default,"Vorlauf");
        for(int i=0;i<4;i++)Must(window.Push(normal,W)==default,"Zu früh");
        Must(window.Push(normal,W)==normal&&window.Push(default,W)==default,"Verzögerte Ränder");
        var p=new Profile("",-5120,-1440,W,H,60,30,"hevc_nvenc",40,false,false,false);
        Must(MatchesWide(p,normal)&&!MatchesWide(p,default)&&!MatchesWide(p,new(1280,0))&&!MatchesWide(p,new(400,60)),"3:1 gegen Intro und Ladebild");
        Must(!MatchesWide(p,new(398,0)),"Warteprofil darf nicht nach innen runden");
        Must(normal.Apply(p).Reduced().Size=="3240x1080","75 Prozent");
        using(var regular=new Bitmap(1920,1080)){
            using(var g=Graphics.FromImage(regular)){
                g.Clear(Color.Black);
                g.FillRectangle(Brushes.Teal,0,100,1920,880);
            }
            Must(FromBitmap(regular)==new BorderSize(0,100),"Normales Kinoformat");
        }
        using(var smaller=new Bitmap(3440,1440)){
            using(var g=Graphics.FromImage(smaller)){
                g.Clear(Color.Black);
                g.FillRectangle(Brushes.Teal,440,0,2560,1440);
            }
            Must(FromBitmap(smaller)==default,"21:9 mit 16:9-Intro");
        }
        Must(normal.Apply(p)==BorderSize.ThreeToOne(p)&&normal.Apply(p).X==-4720,"Monitor links");
        Must(Consensus([new(401,0),new(401,0),new(401,0),new(401,0),new(401,0)],W).Side==400,"Rundung");
    }
}
