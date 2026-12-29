namespace Game;

// Stereo 16-bit, 48 kHz. A packet describes sound that was already played
// when Windows delivered it. Keep the samples on the recording timeline.
sealed class AudioClock {
    const int Capacity=48000;
    readonly int[] ring=new int[Capacity];
    long cursor,tail;
    bool started;
    int late;
    public int Late=>Volatile.Read(ref late);
    public void Add(ReadOnlySpan<byte> bytes,long end){
        var input=MemoryMarshal.Cast<byte,int>(bytes);
        if(input.IsEmpty)return;
        long at=end-input.Length;
        lock(ring){
            // Preserve consecutive blocks through normal scheduler jitter.
            // Re-anchor after long pauses or clock divergence.
            if(started&&Math.Abs(at-tail)<=960)at=tail;
            else if(started&&at<tail){
                // Discard the overlap without shifting later packets into the future.
                if(end<=tail)return;
                input=input[(int)(tail-at)..];at=tail;
            }
            started=true;
            tail=at+input.Length;
            if(at<cursor&&end>0&&cursor>0)late++;
            long from=Math.Max(at,cursor),until=Math.Min(tail,cursor+Capacity);
            if(until<=from)return;
            var usable=input.Slice((int)(from-at),(int)(until-from));
            int i=(int)(from%Capacity),n=Math.Min(usable.Length,Capacity-i);
            usable[..n].CopyTo(ring.AsSpan(i));
            usable[n..].CopyTo(ring);
        }
    }
    public void Read(Span<byte> bytes){
        var output=MemoryMarshal.Cast<byte,int>(bytes);
        lock(ring){
            int i=(int)(cursor%Capacity),n=Math.Min(output.Length,Capacity-i);
            var first=ring.AsSpan(i,n);var second=ring.AsSpan(0,output.Length-n);
            first.CopyTo(output);second.CopyTo(output[n..]);
            first.Clear();second.Clear();
            cursor+=output.Length;
        }
    }
}
