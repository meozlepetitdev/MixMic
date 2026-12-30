using System;

namespace MixMic;

// Deterministic, in-memory 48 kHz stereo. No capture, playback or user settings.
internal static class SmartAudioTests
{
    public static void Run()
    {
        int checks=0;
        void Require(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("Smart audio: "+detail);
            checks++;
        }
        var dsp = new SmartMix();
        const int N = SmartMix.Window*2;
        var music = new float[N];
        var voice = new float[N];
        int sample=0;
        void Blocks(int windows, float amplitude=0, int hz=300, float input=.2f,
            bool duck=true, float amount=.6f, float sensitivity=.5f, float recovery=.5f,
            bool direct=false, float peak=0, bool normalize=false, float strength=1)
        {
            for(int block=0;block<windows;block++)
            {
                for(int i=0;i<N;i+=2)
                {
                    music[i]=input;
                    music[i+1]=-input;
                    voice[i]=voice[i+1]=(float)(amplitude*Math.Sin(2*Math.PI*hz*sample++/48000.0));
                }
                dsp.Process(music,voice,N,duck,direct,peak,amount,sensitivity,recovery,normalize,strength);
            }
        }

        Blocks(120);
        Require(!dsp.Speaking && dsp.Reduction==0 && music[N-2]==.2f,"silence is transparent");
        Blocks(2,.30f);
        Blocks(40);
        Require(!dsp.Speaking && dsp.Reduction==0,"ignore 20 ms interruption");
        Blocks(60,.2f,12000);
        Require(!dsp.Speaking,"high frequency hiss");
        dsp.Reset();
        Blocks(60,.1f,20);
        Require(!dsp.Speaking,"sub-bass rumble");
        dsp.Reset();
        Blocks(80,.12f);
        Require(dsp.Speaking && Math.Abs(dsp.Reduction-.6f)<.001f,"speech reduces music only");
        Require(Math.Abs(music[N-2]-.08f)<.001f && music[N-1]==-music[N-2],"stereo image");
        Require(Math.Abs(voice[N-80])>.1f,"unmodified microphone buffer");
        Blocks(15);
        Require(dsp.Speaking && dsp.Reduction>.59f,"hold over word gaps");
        Blocks(15);
        Require(!dsp.Speaking && dsp.Reduction>.3f && dsp.Reduction<.59f,"smooth release");
        Blocks(180);
        Require(dsp.Reduction==0,"return to unity");
        dsp.Reset();
        Blocks(30,.02f,sensitivity:0);
        Require(!dsp.Speaking,"low sensitivity");
        dsp.Reset();
        Blocks(30,.02f,sensitivity:1);
        Require(dsp.Speaking,"high sensitivity");
        Blocks(40,.2f,duck:false);
        Require(!dsp.Speaking && dsp.Reduction==0,"mute or disabling ducking clears hold");
        dsp.Reset();
        Blocks(30,.1f,amount:0);
        Require(dsp.Reduction==0,"zero depth");
        float Tail(float recovery)
        {
            dsp.Reset();
            Blocks(40,.25f,recovery:recovery);
            Blocks(55,recovery:recovery);
            return dsp.Reduction;
        }
        Require(Tail(0)<.03f && Tail(1)>.25f,"recovery control");

        dsp.Reset();
        Blocks(40,.24f,direct:true);
        Require(!dsp.Speaking,"Steam Link ignores stale routed mic");
        Blocks(40,direct:true,peak:.2f);
        Require(dsp.Speaking && dsp.Reduction>.59f,"direct Steam Link meter");
        Blocks(20,direct:true);
        Require(dsp.Speaking,"direct path hold");
        Blocks(190,direct:true);
        Require(!dsp.Speaking && dsp.Reduction==0,"direct path recovery");
        Blocks(20,direct:true,peak:.15f);
        Blocks(1);
        Require(!dsp.Speaking,"clear speech state on route change");

        dsp.Reset();
        Blocks(300,input:.002f,normalize:true);
        Require(dsp.GainDb==0,"no noise amplification");
        Blocks(600,input:.01f,normalize:true);
        Require(dsp.GainDb>5.8f && dsp.GainDb<=6.001f,"bounded boost");
        Blocks(120,input:1,normalize:true);
        Require(dsp.GainDb< -11.8f && dsp.GainDb>= -12.001f,"bounded cut");
        Blocks(40,input:.01f,normalize:false);
        Require(dsp.GainDb==0 && music[N-2]==.01f,"gain bypass recovers unity");
        dsp.Reset();
        Blocks(400,input:.06f,normalize:true,strength:.5f);
        Require(dsp.GainDb>2.8f && dsp.GainDb<=3.001f,"strength interpolates in dB");
        Blocks(200,input:0,normalize:true);
        Require(Math.Abs(dsp.GainDb)<.05f && music[N-2]==0,"pause clears stale boost");
        dsp.Reset();
        Blocks(180,input:.25f,normalize:true);
        float db = dsp.GainDb;
        Blocks(100,.22f,input:.25f,normalize:true);
        Require(db< -5.8f && Math.Abs(dsp.GainDb-db)<.01f && dsp.Reduction>.59f,"ducking cannot feed back into gain");
        dsp.Reset();
        Require(!dsp.Speaking && dsp.Reduction==0 && dsp.GainDb==0,"source reset");
        var limiter = new Limiter();
        Blocks(600,input:.01f,normalize:true);
        Blocks(1,input:1,normalize:true);
        limiter.Process(music,N);
        Require(limiter.ReductionDb< -1 && Array.TrueForAll(music,x=>Math.Abs(x)<=.8911f),"post-mix transient ceiling");

        // Analyze the same sample stream with unequal WASAPI callback lengths.
        var chunked = new SmartMix();
        dsp.Reset();
        for(int i=0;i<N;i+=2)voice[i]=voice[i+1]=(float)(.15*Math.Sin(2*Math.PI*300*i/96000));
        for(int k=0;k<120;k++)
        {
            for(int i=0;i<N;i++)music[i]=.3f;
            dsp.Process(music,voice,N,true,false,0,.6f,.5f,.5f,true,.75f);
            int at=0;
            while(at<N)
            {
                int n=Math.Min(254,N-at);
                var part=new float[n];
                var side=new float[n];
                for(int i=0;i<n;i++){part[i]=.3f;side[i]=voice[at+i];}
                chunked.Process(part,side,n,true,false,0,.6f,.5f,.5f,true,.75f);
                for(int i=0;i<n;i++)
                    if(Math.Abs(music[at+i]-part[i])>1e-5f)throw new InvalidOperationException("Audio block mismatch");
                at+=n;
            }
        }
        Require(chunked.Speaking && chunked.Reduction>.59f,"irregular render sizes");
        Console.WriteLine(checks+" Smart Audio checks passed.");
    }
}
