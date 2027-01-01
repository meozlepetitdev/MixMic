using System;

namespace MixMic;

// Render thread only. No lookahead, no extra buffers. Speech level is a proxy
// for changes in mouth-to-mic distance, not a physical distance measurement.
internal sealed class VoiceDynamics
{
    int frames, speech, hold, quiet, overload;
    float rumble, mid, energy, speechEnergy, peak, average;
    float gain=1, target=1, gate=1, protect=1;
    float noisePower=.000008f;
    internal volatile float GateDb;
    private bool adaptive;
    internal volatile float GainDb;
    internal volatile bool Overloaded;
    internal volatile bool Attenuating;

    internal void Reset()
    {
        frames=speech=hold=quiet=overload=0;
        rumble=mid=energy=speechEnergy=peak=average=GainDb=GateDb=0;
        noisePower=.000008f;
        adaptive=false;
        gain=target=gate=protect=1;
        Overloaded=Attenuating=false;
    }

    void Analyze(bool level)
    {
        float power=energy/SmartMix.Window;
        // Exclude sub-bass, hiss and isolated high-crest keyboard impulses.
        bool speechBand=speechEnergy>energy*.38f && peak*peak<power*32;
        float threshold=.00010f;
        if(adaptive)
        {
            // 10 ms power windows. Track the room, not speech, silence inserted
            // by the driver, or isolated clicks. Require a stronger onset than
            // continuation to avoid chopping soft word endings.
            threshold=Math.Max(.000016f,noisePower*(hold>0?1.8f:3.6f));
            if(power>1e-10f && peak*peak<power*32 && (!speechBand || power<threshold))
            {
                float measured=Math.Min(.0004f,power);
                noisePower+=(measured-noisePower)*(measured<noisePower?.12f:.022f);
            }
        }
        bool voiced=power>threshold && speechBand;
        speech=voiced?Math.Min(3,speech+1):0;
        if(speech>=2)hold=16;
        else if(hold>0)hold--;
        if(level && speech>=3)
        {
            quiet=0;
            average=average==0?power:average+(power-average)*(power>average?.14f:.035f);
            // Compress towards -20 dBFS RMS. Never boost by more than 6 dB.
            target=Math.Max(.25f,Math.Min(1.995f,.10f/(float)Math.Sqrt(average)));
        }
        else if(!level || ++quiet>=40)
        {
            average=0; target=1; quiet=0;
        }
        if(Math.Abs(mid)<1e-18f)mid=0;
        if(Math.Abs(rumble)<1e-18f)rumble=0;
        frames=0; energy=speechEnergy=peak=0;
    }

    internal void Process(float[] buffer,int count,bool level,bool clean,bool smartGate=false)
    {
        if(smartGate!=adaptive)
        {
            adaptive=smartGate;
            noisePower=.000008f;
        }
        bool analyze=level || clean || adaptive;
        if(!analyze)
        {
            frames=speech=hold=quiet=0;
            rumble=mid=energy=speechEnergy=peak=average=0;
            target=1;
        }
        for(int i=0;i<count;i+=2)
        {
            float left=buffer[i],right=buffer[i+1];
            if(!(Math.Abs(left)<=1000))left=0;
            if(!(Math.Abs(right)<=1000))right=0;
            float max=Math.Max(Math.Abs(left),Math.Abs(right));
            if(analyze)
            {
                float v=.5f*(left+right);
                rumble+=.011f*(v-rumble);
                mid+=.31f*(v-rumble-mid);
                energy+=v*v; speechEnergy+=mid*mid;
                peak=Math.Max(peak,max);
                if(++frames==SmartMix.Window)Analyze(level);
            }

            float desired=level?target:1;
            gain+=(desired-gain)*(!level?.002f:desired<gain?.00085f:.000055f);
            // A gentle downward expander between phrases. Open on the first
            // plausible voiced window to retain consonants. No hard cuts.
            float open=hold==0 && speech==0 ? (adaptive?.032f:clean?.22f:1) : 1;
            gate+=(open-gate)*(open>gate?.012f:adaptive?.00048f:.00085f);
            float scale=gain*gate;
            // Independent, stereo-linked voice ceiling before mixing. Do not
            // lower the music in response to a hot microphone transient.
            protect+=(1-protect)*.00011f;
            if(max*scale*protect>.89f)
            {
                protect=.89f/(max*scale);
                overload=48000;
            }
            else if(overload>0)overload--;
            scale*=protect;
            buffer[i]=left*scale;
            buffer[i+1]=right*scale;
        }
        Overloaded=overload>0;
        Attenuating=gate<.65f;
        GateDb=gate>.999f ? 0 : (float)(20*Math.Log10(gate));
        GainDb=gain==1 ? 0 : (float)(20*Math.Log10(gain));
    }
}
