namespace Game;

// Gain on the loopback source only. The microphone is mixed at its original level.
// A common stereo envelope reduces both channels on overload, without adding look-ahead delay.
sealed class SystemGain {
    public const int DefaultDb=4;
    public const int Ceiling=27570; // approx. -1.5 dBFS at the PCM stage
    const double Release=1.0/7200; // 150 ms at 48 kHz
    const double Glide=1.0/480;    // 10 ms control smoothing
    double target,current,attenuation=1;
    public SystemGain(int db){
        Set(db);
        current=target;
    }
    public void Set(int db)=>Volatile.Write(ref target,Math.Pow(10,Math.Clamp(db,0,12)/20d));
    public void Apply(Span<short> audio,ReadOnlySpan<short> mic){
        double requested=Volatile.Read(ref target);
        bool hasMic=mic.Length!=0;
        if(requested==1 && current==1 && !hasMic){attenuation=1;return;}
        for(int i=0;i<audio.Length;i+=2){
            current+=(requested-current)*Glide;
            if(Math.Abs(current-requested)<0.000001)current=requested;
            double l=audio[i]*current+(hasMic?mic[i]:0);
            double r=audio[i+1]*current+(hasMic?mic[i+1]:0);
            if(current==1 && requested==1)attenuation=1;
            else{
                double peak=Math.Max(Math.Abs(l),Math.Abs(r));
                double allowed=peak>Ceiling?Ceiling/peak:1;
                attenuation=Math.Min(allowed,attenuation+(1-attenuation)*Release);
            }
            audio[i]=(short)Math.Clamp(Math.Round(l*attenuation),short.MinValue,short.MaxValue);
            audio[i+1]=(short)Math.Clamp(Math.Round(r*attenuation),short.MinValue,short.MaxValue);
        }
    }
    public static void Verify(){
        short[] original=[1200,-1300,32767,-32768,0,0,1234,-2468];
        var unchanged=original.ToArray();
        new SystemGain(0).Apply(unchanged,[]);
        if(!unchanged.SequenceEqual(original))throw new Exception("0 dB verändert Signal.");
        short[] normal=[1000,-1000,0,0],mic=[0,0,1234,-2345];
        new SystemGain(DefaultDb).Apply(normal,mic);
        if(!normal.SequenceEqual(new short[]{1585,-1585,1234,-2345}))throw new Exception("Fehler im Systemton- oder Mikrofonpegel.");
        short[] loud=[32767,-16384,22000,28000,-32768,32767];
        var gain=new SystemGain(12);
        gain.Apply(loud,[]);
        if(loud.Any(x=>Math.Abs((int)x)>Ceiling)||Math.Abs(loud[0]+2*loud[1])>2)throw new Exception("Stereo-Begrenzung");
        gain.Set(0);
        short[] silence=new short[48000];
        gain.Apply(silence,[]);
        gain.Apply(unchanged,[]);
        if(silence.Any(x=>x!=0)||!unchanged.SequenceEqual(original))throw new Exception("Zurückstellen oder Stille");
    }
}
