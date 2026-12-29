using System.Drawing;
using System.Drawing.Imaging;
namespace Game;

static class Screenshots {
    public static string DirectoryFor(string root)=>Path.Combine(root,"Screenshots");

    // Shared with video. Input and output are physical desktop coordinates.
    public static Rectangle Area(Rectangle bounds,int mode){
        int w=bounds.Width&~1,h=bounds.Height&~1;
        if(mode is 1 or 2 or 3){
            int k=Math.Min(w/32,h/18);w=k*32;h=k*18;
        }else if(mode==5){
            int k=Math.Min(w/12,h/4);w=k*12;h=k*4;
        }
        int x=mode switch{2=>0,3=>bounds.Width-w,_=>(bounds.Width-w)/2};
        return new(bounds.Left+x,bounds.Top+(bounds.Height-h)/2,w,h);
    }

    public static (string Path,Size Size) Capture(string folder,Rectangle area,bool auto,bool smart=false){
        using var bitmap=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppRgb);
        using(var g=Graphics.FromImage(bitmap))
            g.CopyFromScreen(area.Location,Point.Empty,area.Size,CopyPixelOperation.SourceCopy);
        return Save(folder,bitmap,auto,smart);
    }

    internal static (string Path,Size Size) Save(string folder,Bitmap bitmap,bool auto,bool smart=false){
        // Use the instant of the key press even in automatic mode.
        var border=auto?GameArea.FromBitmap(bitmap,smart):default;
        var rect=new Rectangle(border.Side,border.Top,bitmap.Width-2*border.Side,bitmap.Height-2*border.Top);
        var dir=DirectoryFor(folder);
        if(Media.Free(folder)<(long)rect.Width*rect.Height*4+32*1024*1024)
            throw new IOException("Zu wenig Speicherplatz für das Bild.");
        Directory.CreateDirectory(dir);
        var id=Guid.NewGuid().ToString("N");
        string path=Path.Combine(dir,$"Screenshot-{DateTime.Now:yyyy-MM-dd_HH-mm-ss-fff}-{id[..8]}.png");
        string tmp=Path.Combine(dir,"."+id+".tmp");
        using var crop=bitmap.Clone(rect,PixelFormat.Format24bppRgb);
        bool created=false;
        try{
            using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;
                crop.Save(output,ImageFormat.Png);
                output.Flush(true);
            }
            File.Move(tmp,path);
            return (path,rect.Size);
        }catch{
            if(created)try{File.Delete(tmp);}catch{}
            throw;
        }
    }
}

readonly record struct ShotKey(uint Mod,uint Vk) {
    public static ShotKey Default=>new(0,0x79);
    public bool Off=>this==default;
    public bool Valid=>Off||(Mod<=7 &&
        (Vk is >=0x70 and <=0x87 or 0x2C or >=0x60 and <=0x6F or 0x2D or 0x24 or 0x23 or 0x21 or 0x22
           || ((Mod&3)!=0 && Vk is >=0x30 and <=0x39 or >=0x41 and <=0x5A))
        && Vk!=0x7B && !(Mod==3 && Vk is 0x78 or 0x79 or 0x7A) && !(Mod==1&&Vk==0x73));
    public string Label=>Off?"Aus":((Mod&2)!=0?"Strg + ":"")+((Mod&1)!=0?"Alt + ":"")+((Mod&4)!=0?"Umschalt + ":"")+
        (Vk switch{
            0x2C=>"Druck",0x2D=>"Einfg",0x24=>"Pos1",0x23=>"Ende",0x21=>"Bild ↑",0x22=>"Bild ↓",
            >=0x60 and <=0x69=>"Num "+(Vk-0x60),>=0x70 and <=0x87=>"F"+(Vk-0x6F),
            >=0x30 and <=0x5A=>((char)Vk).ToString(),_=>System.Windows.Input.KeyInterop.KeyFromVirtualKey((int)Vk).ToString()
        });
    public static ShotKey Load(string path){
        if(!File.Exists(path))return Default;
        if(new FileInfo(path).Length>128)throw new IOException("Ungültige Tastenbelegung.");
        var fields=File.ReadAllText(path).Trim().Split(',');
        if(fields.Length==2&&uint.TryParse(fields[0],out uint mod)&&uint.TryParse(fields[1],out uint vk)){
            ShotKey key=new(mod,vk);
            if(key.Valid)return key;
        }
        throw new IOException("Screenshot-Taste bitte neu wählen.");
    }
    public void Save(string path){
        if(!Valid)throw new ArgumentException("Unzulässige Tastenkombination.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp=path+"."+Guid.NewGuid().ToString("N");
        try{
            File.WriteAllText(tmp,$"{Mod},{Vk}");
            File.Move(tmp,path,true);
        }finally{try{File.Delete(tmp);}catch{}}
    }
}
