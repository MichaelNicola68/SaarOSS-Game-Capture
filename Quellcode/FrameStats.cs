namespace Game;

// Counts re-used surfaces exactly. Luma samples are a separate estimate.
sealed class FrameStats {
    const int Rows=96;
    byte[] last=[];
    public volatile int Total,Reused,Similar,Late;
    public static int Budget(int fps,int frame,long elapsed){
        long left=(frame+1L)*TimeSpan.TicksPerSecond/fps-elapsed;
        return (int)Math.Clamp(left/TimeSpan.TicksPerMillisecond-4,0,Math.Min(10,500/fps));
    }
    public void Observe(bool fresh,ReadOnlySpan<byte> pixels,int width,int height){
        if(!fresh)Reused++;
        else{
            if(last.Length!=width*Rows)last=new byte[width*Rows];
            if(height==Rows){
                var slice=pixels[..last.Length];
                if(Total>0&&slice.SequenceEqual(last))Similar++;
                else slice.CopyTo(last);
                Total++;
                return;
            }
            bool same=Total>0;
            for(int y=0;y<Rows;y++){
                int offset=((2*y+1)*height/(Rows*2))*width;
                var row=pixels.Slice(offset,width);
                var previous=last.AsSpan(y*width,width);
                if(same&&!row.SequenceEqual(previous))same=false;
                row.CopyTo(previous);
            }
            if(same)Similar++;
        }
        Total++;
    }
    public string Report(int fps,int timeouts,int pointer){
        int n=Total,reused=Reused,same=Similar;
        if(n==0)return "Noch keine Bilder erfasst.";
        double factor=(double)fps/n;
        return $"Ausgabebilder   {n:N0}\nNeue DirectX-Bilder   {(n-reused)*factor:F1}/s\nVorheriges Bild erneut verwendet   {reused:N0} ({100d*reused/n:F1} %)\nNeue Bilder mit identischen Prüfzeilen   {same:N0}\nGeschätzte Bildwechsel   {Math.Max(0,n-reused-same)*factor:F1}/s\n\nZeitlimit bei der Bildabfrage   {timeouts:N0}\nNur Mausänderung   {pointer:N0}\nAusgabe über einen Bildtakt im Rückstand   {Late:N0}\n\nMittelwerte der gesamten Sitzung. Verglichen wird die Helligkeit in 96 Bildzeilen. Kleine Änderungen dazwischen können unbemerkt bleiben. Bei Standbildern sind Wiederholungen normal. Die Werte messen keine Spiel-FPS.";
    }
    public static void Verify(){
        var s=new FrameStats();
        byte[] pixels=new byte[640*360];
        for(int i=0;i<120;i++){
            Array.Fill(pixels,(byte)(i/2));
            s.Observe(i%2==0,pixels,640,360);
        }
        if(s.Reused!=60||s.Similar!=0||s.Total!=120)throw new IOException("Wiederholungszähler");
        s.Observe(true,pixels,640,360);
        if(s.Similar!=1)throw new IOException("Gleiches Bild");
        Array.Fill(pixels,(byte)10,640*120,32*640);
        s.Observe(true,pixels,640,360);
        if(s.Similar!=1||Budget(60,0,0)!=8||Budget(60,60,10_000_000)!=8||Budget(60,60,11_000_000)!=0)throw new IOException("Bildtakt");
    }
}
