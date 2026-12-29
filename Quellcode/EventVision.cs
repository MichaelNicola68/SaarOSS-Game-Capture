namespace Game;

enum GameVision { Off, Battlefield, Diablo, Foreground }
readonly record struct Moment(int Index,int Count,bool Headshot=false){
    public string Name=>Count switch{0=>"Massaker",1=>Headshot?"Kopfschuss":"Abschuss",2=>Headshot?"Doppel-Kill · Kopf":"Doppel-Kill",_=>$"{Count}× Mehrfach-Kill"+(Headshot?" · Kopf":"")};
}
readonly record struct Region(int Left,int Top,int Width,int Height,int W,int H){
    public static Region For(GameVision game,int w,int h){
        int Scale(int n)=>(int)Math.Round(n*h/1440.0/4)*4;
        bool bf=game==GameVision.Battlefield;
        int rw=Math.Min(w/4*4,Scale(bf?1536:256));
        return new(bf?(w-rw)/8*4:Math.Max(0,w-3*h)/8*4,Scale(bf?900:400),rw,Scale(96),bf?768:256,bf?48:96);
    }
    public void Normalize(ReadOnlySpan<byte> pixels,int stride,byte[] target){
        for(int y=0;y<H;y++){
            int y0=y*Height/H,y1=Math.Max(y0,(y+1)*Height/H-1);
            for(int x=0;x<W;x++){
                int x0=x*Width/W,x1=Math.Max(x0,(x+1)*Width/W-1);
                target[y*W+x]=(byte)((pixels[y0*stride+x0]+pixels[y0*stride+x1]+pixels[y1*stride+x0]+pixels[y1*stride+x1]+2)/4);
            }
        }
    }
}

// Geometry of the large score icons. Require two dark eye sockets, bright
// forehead, bridge and chin. Smaller assists and the award banner are ignored.
sealed class EventVision(GameVision game,double fps){
    // A headshot has a split crown. Use relative contrast to handle its
    // dim and bright variants. Count only distinct, evenly spaced centres.
    static (int Count,bool Head) Skulls(ReadOnlySpan<byte> a){
        const int w=768;
        Span<byte> centers=stackalloc byte[w];centers.Clear();
        for(int y=18;y<=27;y++){
            for(int x=12;x<w-12;x++){
                int p=y*w+x;
                int bridge=(a[p]+a[p+1])/2;
                int eyes=Math.Max(a[p-4]+a[p-3],a[p+4]+a[p+5])/2;
                if(bridge<72||bridge-eyes<23)continue;
                int light=a[p-6*w];
                int sides=Math.Max(a[p-5*w-10],a[p-5*w+11]);
                bool normal=light>=150&&a[p-8*w-3]>=light-26&&a[p-8*w+3]>=light-26&&a[p+5*w]>=light-26&&
                    eyes<=light-38&&a[p]>=eyes+30&&a[p+1]>=eyes+26&&a[p+3*w-4]>=eyes+30&&a[p+3*w+4]>=eyes+30&&
                    sides<=light-28&&a[p-5*w-6]>=light-30&&a[p-5*w+6]>=light-30&&a[p-13*w]<=light-25&&a[p+8*w]<=light-20&&
                    Math.Abs(a[p-7*w+3]-light)<=24&&Math.Abs(a[p-7*w-3]-light)<=24;
                int notch=(a[p-9*w]+a[p-9*w+1]+a[p-8*w])/3;
                int wings=Math.Min(a[p-8*w-4],a[p-8*w+4]);
                bool head=y is >=21 and <=23&&x<=w/2+12&&wings-notch>=22&&wings>eyes+15&&
                    a[p-4*w]-Math.Min(a[p-5*w-10],a[p-5*w+11])>=16&&a[p-4*w-6]>eyes+19&&a[p-4*w+6]>eyes+19&&
                    a[p+3*w-4]>eyes+18&&a[p+3*w+4]>eyes+18&&a[p+6*w]>eyes+19&&
                    a[p+6*w]-Math.Min(a[p+9*w],a[p+9*w+1])>=12&&a[p-13*w]<wings-15&&
                    Math.Abs(a[p-8*w+4]-a[p-8*w-4])<36;
                if(head)centers[x]=2;
                else if(normal&&centers[x]==0)centers[x]=1;
            }
        }
        int last=-100,best=0,count=0;
        bool hasHead=false;
        for(int x=12;x<w-12;x++){
            if(centers[x]==0)continue;
            hasHead|=centers[x]==2;
            if(x-last<14)continue;
            count=x-last is >=20 and <=28?count+1:1;
            best=Math.Max(best,count);last=x;
        }
        return (best,hasHead);
    }
    // German MASSAKER! heading. Match the spacing of nine strokes and the
    // multiplier below it. A continuing streak is one event.
    static bool Streak(ReadOnlySpan<byte> a){
        ReadOnlySpan<int> ink=[15,29,44,63,79,98,114,133,150,167];
        ReadOnlySpan<int> gaps=[8,34,56,71,87,110,128,145,174];
        for(int y=18;y<=30;y+=2)for(int dx=-10;dx<=10;dx++){
            int letters=0,spaces=0;
            foreach(int x in ink){
                int max=0;
                for(int j=0;j<18;j++)max=Math.Max(max,a[(j+y)*256+Math.Max(0,x+dx)]);
                if(max>=99)letters++;
            }
            if(letters<9)continue;
            foreach(int x in gaps){
                int max=0;
                for(int j=1;j<17;j++)max=Math.Max(max,a[(j+y)*256+Math.Max(0,x+dx)]);
                if(max<87)spaces++;
            }
            if(spaces<7)continue;
            int gold=0;
            for(int j=y+38;j<y+66;j++)for(int x=75;x<160;x++)if(a[j*256+x]>111)gold++;
            if(gold>=48)return true;
        }
        return false;
    }
    int start=-1,last=-1,seen,heads,reported,confirmed,previous;
    bool reportedHead;
    public Moment? Read(ReadOnlySpan<byte> frame,int index){
        var (score,head)=game==GameVision.Battlefield?Skulls(frame):(Streak(frame)?1:0,false);
        if(score==0)return null;
        if(start<0||index-last>fps*(game==GameVision.Diablo?4:1.25)){
            start=index;seen=heads=reported=confirmed=previous=0;reportedHead=false;
        }
        last=index;seen++;
        if(head)heads++;
        confirmed=Math.Max(confirmed,Math.Min(previous,score));previous=score;
        if(seen<2||confirmed<=reported&&(heads<2||reportedHead))return null;
        reported=Math.Max(1,confirmed);reportedHead=heads>=2;
        return new(start,game==GameVision.Diablo?0:reported,reportedHead);
    }
}
