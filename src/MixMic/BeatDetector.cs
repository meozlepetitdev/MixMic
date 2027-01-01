using System;
using System.Diagnostics;
using System.Threading;

namespace MixMic;

// Music capture thread only, except Pulse which reads a single timestamp.
// 10 ms onset windows use the capture clock, independent of render cadence.
internal sealed class BeatDetector
{
    private float leftLow,rightLow,energy,background,previous;
    private int frames,cooldown;
    private long onset;

    internal void Reset()
    {
        leftLow=rightLow=energy=background=previous=0;
        frames=cooldown=0;
        Interlocked.Exchange(ref onset,0);
    }

    internal float Pulse(long tick)
    {
        long start=Interlocked.Read(ref onset);
        if(start==0 || tick<start)return 0;
        float remaining=1-(float)((tick-start)*5.0/Stopwatch.Frequency);
        return remaining<=0 ? 0 : remaining*remaining;
    }

    internal void Push(float[] source,int count,long tick)
    {
        for(int i=0;i+1<count;i+=2)
        {
            float left=source[i],right=source[i+1];
            if(!(Math.Abs(left)<=16 && Math.Abs(right)<=16))continue;
            // Bass-weighted energy with a little broadband attack. Separate
            // channels avoid cancellation in hard-panned or antiphase mixes.
            leftLow+=.022f*(left-leftLow);
            rightLow+=.022f*(right-rightLow);
            energy+=leftLow*leftLow+rightLow*rightLow+.075f*(left*left+right*right);
            if(++frames<SmartMix.Window)continue;
            float power=energy/(2*SmartMix.Window);
            if(cooldown>0)cooldown--;
            if(cooldown==0 && power>.000018f && power>2.25f*background && power>1.45f*previous)
            {
                Interlocked.Exchange(ref onset,tick);
                cooldown=17;
            }
            background+=.055f*(power-background);
            previous=power;
            energy=0;
            frames=0;
            if(Math.Abs(leftLow)<1e-18f)leftLow=0;
            if(Math.Abs(rightLow)<1e-18f)rightLow=0;
            if(background<1e-18f)background=0;
        }
    }
}
