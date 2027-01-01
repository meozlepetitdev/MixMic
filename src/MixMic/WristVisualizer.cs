using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MixMic;

internal sealed partial class WristView
{
    private readonly float[] levels=new float[WatchAudio.Bands], bins=new float[WatchAudio.Bands];
    private readonly PointF[] curve=new PointF[81];
    private WatchVisual lastStyle;
    private long visualTick, nextVisualTick, lastSound;
    private float wavePhase, energy;
    private bool night;
    internal bool MeterActive { get; private set; }
    // Only coarse visual states leave MixMic. No media metadata or audio samples.
    internal void UpdateAvatar(WristOsc output,int hand,WristPlacement placement,long now,bool facing)
    {
        int flags=facing && !Sleeping ? 1:0;
        if(engine.VoiceMuted)flags|=2;
        if(IslandShown && notice.Kind==IslandKind.Message)flags|=4;
        foreach(var device in Devices)
            if(device.Charging && device.Signal!=TrackerState.Disconnected){flags|=8;break;}
        var theme=Settings.IslandColors && !night ? media.CoverPalette : null;
        Color ink=(theme??ExpressiveTheme.AtWrist(DateTime.Now)).Accent;
        int color=ink.GetSaturation()<.07f ? 5 : (int)Math.Round(ink.GetHue()*7/360)%7;
        int level=(flags&1)!=0 && MeterActive && Settings.Visual!=WatchVisual.Off &&
            media.Now?.Playing==true && !MotionPreferences.Reduced ?
            Math.Max(1,Math.Min(6,(int)Math.Round(energy*6))):0;
        output.Update(hand,placement,now,color,level,flags);
    }
    // Settings illustration only. It must not activate audio capture.
    internal bool DisplaySample { get; set; }

    private bool AdvanceMeter(long now,bool show,bool reduced)
    {
        bool changed=lastStyle!=Settings.Visual;
        lastStyle=Settings.Visual;
        if(DisplaySample && lastStyle!=WatchVisual.Off)
        {
            for(int i=0;i<levels.Length;i++)
                levels[i]=.43f+.29f*(float)Math.Cos(i*.51)+.12f*(float)Math.Sin(i*2.7);
            energy=.8f;
            return changed;
        }
        if(!show || reduced || lastStyle==WatchVisual.Off)
        {
            if(energy>0){Array.Clear(levels,0,levels.Length);energy=0;changed=true;}
            visualTick=nextVisualTick=lastSound=0;
            MeterActive=false;
            return changed;
        }
        // Meter only when a corresponding visual is visible. No FFT on the audio thread.
        engine.WatchAudio.Request();
        int cap=Capsule && !Folding ? 15 : night ? 20 : 30;
        if(RenderPressure>0)cap=Math.Min(cap,RenderPressure==1?15:10);
        // Keep the intended cadence even when a 33 ms UI tick lands just before 1/30 s.
        // After a stall, discard missed updates instead of replaying them.
        long period=Stopwatch.Frequency/cap;
        if(!changed && now<nextVisualTick)return false;
        nextVisualTick=changed || nextVisualTick==0 ? now+period : Math.Max(nextVisualTick+period,now+period/2);
        double dt=visualTick==0?.04:Math.Max(0,Math.Min(.1,(now-visualTick)/(double)Stopwatch.Frequency));
        visualTick=now;
        if(engine.WatchAudio.Read(bins))lastSound=now;
        else if(lastSound==0 || now-lastSound>Stopwatch.Frequency*.14)Array.Clear(bins,0,bins.Length);
        float attack=(float)(1-Math.Exp(-dt/.055)),release=(float)(1-Math.Exp(-dt/.18));
        float peak=0;
        for(int i=0;i<levels.Length;i++)
        {
            float next=levels[i]+(bins[i]-levels[i])*(bins[i]>levels[i]?attack:release);
            levels[i]=next<.008f?0:next;
            peak=Math.Max(peak,levels[i]);
        }
        changed |= peak>0 || energy>0;
        energy=peak;
        MeterActive=peak>0;
        if(MeterActive)wavePhase=(float)((wavePhase+dt*.81)%1);
        return changed;
    }

    private void PaintMusicLevel(Graphics g, ExpressiveTheme t, double position, double duration)
    {
        float progress=duration>0?Unit((float)(position/duration))*Unit(albumEntry.Value):0;
        float gain=night?.66f:1;
        using var pen=new Pen(t.Alternate,5.6f){StartCap=LineCap.Round,EndCap=LineCap.Round};
        bool orbit=Settings.Visual==WatchVisual.Orbit;
        if(Settings.Visual==WatchVisual.Wave)
        {
            float low=0,mid=0,high=0;
            for(int i=0;i<14;i++){low+=levels[i];mid+=levels[i+14];high+=levels[i+28];}
            for(int i=0;i<curve.Length;i++)
            {
                float u=i/(float)(curve.Length-1),v=1-u;
                double sound=Math.Sqrt((low*v*v+2*mid*v*u+high*u*u)/14);
                double phase=Math.PI*2*(6.25*u-wavePhase)+.16*Math.Sin(Math.PI*2*(u-wavePhase));
                double radius=(4*Unit(energy*5)+9*sound)*gain*Smooth(Unit(10*u))*Smooth(Unit(10*(progress-u)));
                curve[i]=new PointF(45+326*u,257-(float)(radius*Math.Sin(phase)));
            }
            float head=45+326*progress;
            // Keep a gap on each side of the scrubber, using a single continuous spline.
            var saved=g.Save();
            g.SetClip(new RectangleF(36,236,Math.Max(0,head-45),42),CombineMode.Intersect);
            pen.Width=7;
            g.DrawCurve(pen,curve);
            g.Restore(saved);
            if(head<359)
            {
                pen.Width=7;
                pen.Color=ExpressiveTheme.Blend(t.SurfaceLow,t.Accent,.48f);
                g.DrawLine(pen,head+12,257,371,257);
                Fill(g,new RectangleF(367,254.5f,5,5),2.5f,t.Alternate);
            }
            Fill(g,new RectangleF(head-3,241,6,32),3,t.Text);
        }
        else
        {
            for(int i=0;i<levels.Length;i++)
            {
                float amp=levels[i]*gain;
                if(orbit)
                {
                    double a=i*(Math.PI*2/levels.Length);
                    float dx=(float)Math.Sin(a),dy=-(float)Math.Cos(a),r=43+10*amp;
                    pen.Width=3.5f;
                    pen.Color=i%8<3?t.Alternate:t.Accent;
                    g.DrawLine(pen,85+41*dx,193+41*dy,85+r*dx,193+r*dy);
                }
                else
                {
                    float x=46+i*324f/(levels.Length-1),h=1.5f+14*amp;
                    pen.Color=i<10?t.Alternate:t.Accent;
                    g.DrawLine(pen,x,257-h,x,257+h);
                }
            }
            DrawProgress(g,new RectangleF(105,orbit?266:285,206,7),progress,t.Accent,t.SecondaryContainer);
        }
        float y=orbit?255:274;
        Label(g,Panel.Time(position),16,2,t.Text,new RectangleF(37,y,66,28),Left);
        Label(g,duration>0?Panel.Time(duration):"—",16,2,t.Muted,new RectangleF(313,y,66,28),Right);
    }
}
