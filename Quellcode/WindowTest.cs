using Forms=System.Windows.Forms;
using System.Drawing;
namespace Game;
static class WindowTest {
    // Capture only the test application window. Never fall back to the desktop.
    public static int Run(string target){
        Directory.CreateDirectory(target);
        var title="SaarOSS-Test-"+Guid.NewGuid().ToString("N");
        using var form=new Forms.Form{Text=title,ClientSize=new Size(960,540),FormBorderStyle=Forms.FormBorderStyle.None,ShowInTaskbar=false,BackColor=Color.Black};
        int frame=0,result=1;
        form.Paint+=(_,e)=>{
            e.Graphics.FillRectangle(Brushes.MidnightBlue,96,0,768,540);
            e.Graphics.FillRectangle(Brushes.Teal,96+frame%650,120,110,110);
            e.Graphics.DrawString("SaarOSS   /   "+frame,SystemFonts.DefaultFont,Brushes.White,120,340);
        };
        using var timer=new Forms.Timer{Interval=15};
        timer.Tick+=(_,_)=>{frame+=7;form.Invalidate();};
        form.Shown+=async (_,_)=>{
            timer.Start();
            try{
                var profile=new Profile(target,0,0,960,540,60,3,"h264_nvenc",8,false,false,false,false,true);
                using(var bitmap=new Bitmap(960,540)){
                    List<BorderSize> set=[];
                    for(int i=0;i<5;i++){
                        await Task.Delay(90);
                        form.DrawToBitmap(bitmap,new Rectangle(0,0,960,540));
                        set.Add(GameArea.FromBitmap(bitmap));
                    }
                    var area=GameArea.Consensus(set,960);
                    if(area!=new BorderSize(96,0))throw new IOException("Testfenster-Ränder nicht erkannt.");
                    profile=area.Apply(profile);
                }
                using var session=new Session(profile,false);
                await session.Start(title);
                for(int i=0;i<45;i++){await Task.Delay(105);session.Tick();}
                await session.Stop();
                var film=await session.Clip(false);
                session.Clean();
                File.WriteAllText(Path.Combine(target,"Fenster-"+title+".txt"),film.ToString());
                result=film.Duration>3.7?0:1;
            }catch(Exception e){File.WriteAllText(Path.Combine(target,"Fenster-"+title+".txt"),e.ToString());}
            form.Close();
        };
        Forms.Application.Run(form);
        return result;
    }
}
