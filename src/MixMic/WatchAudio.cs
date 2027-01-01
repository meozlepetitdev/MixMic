using System;
using System.Diagnostics;
using System.Threading;

namespace MixMic;

internal enum WatchVisual { Off, Wave, Spectrum, Orbit }
internal enum WatchLight { Auto, Day, Night }

// Single writer (music capture), single reader (UI). The audio callback never waits
// for the watch. A sample copied during a write is discarded until the next frame.
internal sealed class WatchAudio
{
    internal const int Bands=42;
    private const int Size=1024, Mask=Size-1;
    private readonly float[] samples=new float[Size*2];
    private readonly float[] real=new float[Size], imaginary=new float[Size], window=new float[Size];
    private readonly Fft fft=new Fft(Size);
    private readonly int[] edges=new int[Bands+1];
    private int sequence, end, written, consumed;
    private long demand, received;
    private int lastTick;
    private readonly BeatDetector beat=new BeatDetector();
    private long beatDemand;
    internal float ReadBeat()
    {
        var now=Stopwatch.GetTimestamp();
        Interlocked.Exchange(ref beatDemand,now+Stopwatch.Frequency);
        Request();
        return beat.Pulse(now);
    }
    internal void ResetBeat()=>beat.Reset();
    internal WatchAudio()
    {
        for(int i=0;i<Size;i++) window[i]=.5f-.5f*(float)Math.Cos(i*Math.PI*2/(Size-1));
        for(int i=0;i<=Bands;i++)edges[i]=(int)Math.Round(Math.Pow(390,i/(double)Bands));
    }
    internal bool Requested => Stopwatch.GetTimestamp()<Interlocked.Read(ref demand);
    internal void Request() => Interlocked.Exchange(ref demand,Stopwatch.GetTimestamp()+Stopwatch.Frequency);
    internal void Push(float[] source,int count)
    {
        if(!Requested || count<2)return;
        int tick=Environment.TickCount;
        bool gap=unchecked((uint)(tick-lastTick))>150;
        lastTick=tick;
        long now=Stopwatch.GetTimestamp();
        if(gap)beat.Reset();
        long until=Interlocked.Read(ref beatDemand);
        if(now<until)beat.Push(source,count,now);
        else if(until!=0 && Interlocked.CompareExchange(ref beatDemand,0,until)==until)beat.Reset();
        Interlocked.Increment(ref sequence);
        if(gap)written=0;
        int n=Math.Min(count,Size*2);
        int first=Math.Min(n,samples.Length-end);
        Array.Copy(source,count-n,samples,end,first);
        if(first<n) Array.Copy(source,count-n+first,samples,0,n-first);
        end=(end+n)%(Size*2);
        written=Math.Min(Size*2,written+n);
        Interlocked.Exchange(ref received,Stopwatch.GetTimestamp());
        Interlocked.Increment(ref sequence);
    }

    // Pack stereo into one complex transform. Summing symmetric bin energies
    // preserves hard-panned and opposite-phase music without a second FFT.
    internal bool Read(float[] bands)
    {
        int version=Volatile.Read(ref sequence);
        if((version&1)!=0 || version==consumed || written<Size*2 ||
            Stopwatch.GetTimestamp()-Interlocked.Read(ref received)>Stopwatch.Frequency/5) return false;
        int offset=end/2;
        bool silent=true;
        for(int i=0;i<Size;i++)
        {
            int index=((offset+i)&Mask)*2;
            real[i]=samples[index]*window[i];
            imaginary[i]=samples[index+1]*window[i];
            if(real[i]!=0 || imaginary[i]!=0) silent=false;
        }
        Thread.MemoryBarrier();
        if(version!=Volatile.Read(ref sequence))return false;
        consumed=version;
        if(silent)
        {
            Array.Clear(bands,0,Bands);
            return true;
        }
        fft.Forward(real,imaginary);
        float Energy(int i)=>real[i]*real[i]+imaginary[i]*imaginary[i];
        for(int b=0;b<Bands;b++)
        {
            int lo=edges[b],hi=Math.Max(lo+1,edges[b+1]);
            float power=0;
            for(int i=lo;i<hi;i++)power=Math.Max(power,Energy(i)+Energy(Size-i));
            double gain=Math.Sqrt(power)/(Size*.5);
            bands[b]=float.IsNaN(power)?0:(float)Math.Max(0,Math.Min(1,(20*Math.Log10(gain+.000001)+68)/65));
        }
        return true;
    }
}
