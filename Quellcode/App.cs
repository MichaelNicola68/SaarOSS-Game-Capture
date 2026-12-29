using System.Windows;
namespace Game;
static class App {
    [STAThread] public static int Main(string[] args){
        if(args.Length==2&&args[0]=="--rctest")return ReleaseCheck.Run(Path.GetFullPath(args[1]));
        if(args.Length==1&&args[0]=="--preview-en"){Ui.English=true;args=["--vorschau"];}
        if(args.Length==0)LocalSetup.Load();
        if(args.Length==2&&args[0]=="--szenentest")return SceneTests.Run(Path.GetFullPath(args[1])).GetAwaiter().GetResult();
        if(args.Length==3&&args[0]=="--szenenprobe"&&args[1] is "bf6" or "d4")return SceneTests.Sample(Path.GetFullPath(args[2]),args[1]=="bf6"?GameVision.Battlefield:GameVision.Diablo).GetAwaiter().GetResult();
        if(args.Length==2&&args[0]=="--creatortest")return CreatorTests.Run(Path.GetFullPath(args[1])).GetAwaiter().GetResult();
        if(args.Length==2&&args[0]=="--av1test")return NativeAv1.Verify(Path.GetFullPath(args[1])).GetAwaiter().GetResult();
        if(args.Length==2&&args[0]=="--gamingtest")return Game.Main.TestGaming(Path.GetFullPath(args[1])).GetAwaiter().GetResult();
        if(args.Length==2&&args[0]=="--breitbildtest")return Game.Main.TestWide(Path.GetFullPath(args[1])).GetAwaiter().GetResult();
        if(args.Length==2&&args[0]=="--profiltest")return Game.Main.TestProfiles(Path.GetFullPath(args[1])).GetAwaiter().GetResult();
        if(args.Length==2&&args[0]=="--wechselvideo")return CaptureLink.TestVideo(Path.GetFullPath(args[1])).GetAwaiter().GetResult();
        if(args.Length==2&&args[0]=="--wechseltest")return CaptureLink.Test(Path.GetFullPath(args[1]));
        if(args.Length==2&&args[0]=="--ersatztest")return DirectCheck.Fallback(Path.GetFullPath(args[1])).GetAwaiter().GetResult();
        if(args.Length==2&&args[0]=="--vergleich")return DirectCheck.Bench(Path.GetFullPath(args[1]));
        if(args.Length==2&&args[0]=="--gputest")return DirectCheck.Run(Path.GetFullPath(args[1])).GetAwaiter().GetResult();
        if(args.Length==2&&args[0]=="--bildtest")return Game.Main.ShotTests(Path.GetFullPath(args[1]));
        if(args.Length==2&&args[0]=="--fenstertest")return WindowTest.Run(Path.GetFullPath(args[1]));
        if(args.Length==2&&args[0]=="--test"){
            try{Check.Run(Path.GetFullPath(args[1])).GetAwaiter().GetResult();return 0;}catch{return 1;}
        }
        if(args.Length==1&&args[0] is "--vorschau" or "--empfehlungstest" or "--galerietest"){
            AppDomain.CurrentDomain.UnhandledException+=(_,e)=>{
                try{File.WriteAllText("Vorschaufehler-"+Guid.NewGuid().ToString("N")+".txt",e.ExceptionObject.ToString());}catch{}
            };
        }
        using var guard=new Mutex(true,args.Length==1&&args[0] is "--vorschau" or "--empfehlungstest" or "--galerietest"?null:@"Local\SaarOSS.GameCapture.01",out bool first);
        if(!first){MessageBox.Show("Game Capture ist bereits geöffnet.");return 2;}
        var app=new Application();
        return app.Run(new Main(args.Length==1&&args[0] is "--vorschau" or "--empfehlungstest" or "--galerietest"));
    }
}
