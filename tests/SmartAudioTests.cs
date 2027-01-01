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
        var mic=new VoiceDynamics();
        void Speech(int windows,float amplitude,int hz=300,bool level=true,bool clean=false,bool gate=false)
        {
            for(int block=0;block<windows;block++)
            {
                for(int i=0;i<N;i+=2)
                    voice[i]=voice[i+1]=(float)(amplitude*Math.Sin(2*Math.PI*hz*sample++/48000.0));
                mic.Process(voice,N,level,clean,gate);
            }
        }
        Speech(240,.025f);
        Require(mic.GainDb>5.7f && mic.GainDb<=6.01f,"voice level compensates quiet speech");
        Speech(120,.6f);
        Require(mic.GainDb< -11 && mic.GainDb>= -12.1f,"voice level reduces loud speech");
        Speech(340,0);
        Require(Math.Abs(mic.GainDb)<.05f,"idle voice level resets");
        Speech(60,.04f,12000,clean:true);
        Require(mic.Attenuating && Math.Abs(voice[1])<.01 && Math.Abs(mic.GainDb)<.05f,"air noise suppressed");
        Array.Clear(voice,0,N);
        voice[54]=voice[55]=.85f;
        mic.Process(voice,N,true,true);
        Require(mic.Attenuating && voice[54]<.2f,"isolated key click");
        Speech(12,.12f,level:false,clean:true);
        Require(!mic.Attenuating && Math.Abs(voice[N-80])>.11,"speech opens expander");
        Speech(8,0,level:false,clean:true);
        Require(!mic.Attenuating,"retain short word gaps");
        mic.Reset();
        voice[0]=1.7f;voice[1]=.85f;
        mic.Process(voice,N,false,false);
        Require(mic.Overloaded && Math.Abs(voice[0]-.89f)<1e-5 && voice[0]==voice[1]*2,"linked microphone ceiling");
        mic.Reset();
        voice[0]=float.NaN;voice[1]=float.PositiveInfinity;
        mic.Process(voice,N,false,false);
        Require(voice[0]==0 && voice[1]==0 && !mic.Overloaded,"invalid sample recovery");
        mic.Reset();
        var partialMic=new VoiceDynamics();
        for(int window=0;window<130;window++)
        {
            for(int i=0;i<N;i+=2)
                voice[i]=voice[i+1]=(float)((window<20?.01:window<90?.04:.8)*Math.Sin(Math.PI*i/160));
            Array.Copy(voice,music,N);
            mic.Process(voice,N,true,true);
            for(int offset=0;offset<N;offset+=234)
            {
                int count=Math.Min(N-offset,234);
                var part=new float[count];
                Array.Copy(music,offset,part,0,count);
                partialMic.Process(part,count,true,true);
                for(int j=0;j<count;j++)
                    if(part[j]!=voice[offset+j])throw new Exception("Variable mic callback boundary");
            }
        }
        Require(mic.GainDb==partialMic.GainDb,"voice dynamics independent of callback size");
        mic.Reset();
        Speech(70,.001f,12000,level:false,gate:true);
        Require(mic.GateDb<-29,"ambient gate attenuates room noise");
        Speech(6,.015f,level:false,gate:true);
        Require(!mic.Attenuating,"quiet room allows soft speech");
        Speech(8,0,level:false,gate:true);
        Require(!mic.Attenuating,"adaptive hold between syllables");
        Speech(200,.024f,12000,level:false,gate:true);
        Speech(6,.015f,level:false,gate:true);
        Require(mic.GateDb<-29,"louder room raises threshold");
        Speech(8,.10f,level:false,gate:true);
        Require(!mic.Attenuating && mic.GateDb==0,"voice opens gate in noisy room");
        Speech(70,0,level:false,gate:true);
        Speech(8,0,level:false);
        Require(mic.GateDb==0,"gate bypass recovers unity");
        mic.Reset();
        Require(mic.GateDb==0 && !mic.Attenuating,"gate reset");

        var beats=new BeatDetector();
        long start=System.Diagnostics.Stopwatch.Frequency;
        Array.Clear(music,0,N);
        beats.Push(music,N,start);
        Require(beats.Pulse(start)==0,"silent capture");
        for(int i=0;i<N;i+=2)
        {
            music[i]=(float)(.2*Math.Sin(2*Math.PI*100*i/96000));
            music[i+1]=-music[i];
        }
        beats.Push(music,N,start);
        Require(beats.Pulse(start)==1 && music[101]==-music[100],"stereo onset, leaves capture unchanged");
        Require(Math.Abs(beats.Pulse(start+start/10)-.25f)<.001f,"onset decay");
        Require(beats.Pulse(start*2)==0,"capture pause expires");
        for(int k=1;k<=50;k++)beats.Push(music,N,start+k*start/100);
        Require(beats.Pulse(start+start/2)==0,"constant bass does not retrigger");
        Array.Clear(music,0,N);
        for(int k=1;k<=40;k++)beats.Push(music,N,start+start/2+k*start/100);
        for(int i=0;i<N;i++)music[i]=.15f;
        beats.Push(music,N/2,start*2);
        beats.Push(music,N/2,start*2);
        Require(beats.Pulse(start*2)==1,"capture block accumulation");
        beats.Reset();
        Require(beats.Pulse(start*2)==0,"source change resets pulse");
        using(var model=new Engine("Spotify",Engine.DefaultDevice))
        {
            Require(model.BeatPulse==0 && !model.WatchAudio.Requested,"no idle meter when source absent");
            model.VoiceMuted=true;
            model.RememberMics=true;
            model.VoiceVolume=.38f;
            model.DuckSensitivity=.7f;
            model.Profiles.Select(model,"casque-A");
            model.VoiceLevel=model.VoiceClean=model.Denoise=model.SmartGate=true;
            model.VoiceVolume=.52f;
            model.Profiles.Select(model,"");
            Require(model.VoiceVolume==.38f && !model.VoiceClean && !model.SmartGate && model.VoiceMuted,"restore Steam Link preferences without unmuting");
            string data=model.Profiles.Save(model);
            model.Profiles.Load("not-base64,0,0,1;"+data);
            model.Profiles.Select(model,"casque-A");
            Require(model.VoiceVolume==.52f && model.Denoise && model.VoiceLevel && model.VoiceClean && model.SmartGate && model.VoiceMuted,"reload mic profile");
            model.RememberMics=false;
            model.Profiles.Select(model,"");
            Require(model.VoiceVolume==.52f,"shared setup without profile recall");
        }
        Console.WriteLine(checks+" Smart Audio checks passed.");
    }
}
