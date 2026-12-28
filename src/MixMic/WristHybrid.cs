using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace MixMic;

internal sealed class WristHybrid
{
    static readonly long F=Stopwatch.Frequency;
    internal double Delay {get;private set;}=10;
    internal int Level {get;private set;}=2;
    internal long LastFit {get;private set;}
    internal bool Unavailable=>failureUntil>Stopwatch.GetTimestamp();
    readonly int[] votes=new int[5],sorted=new int[5];
    int accepted;
    double target=10,activity;
    long next,submitted,failureUntil,lastMotion,lastVote;
    bool pending;
    StereoCapture capture;
    Task<int> analysis;
    float[][] path;
    readonly float[] past=new float[12],lastHead=new float[12];
    float width;

    internal void Close()
    {
        capture?.Dispose();capture=null;analysis=null;pending=false;path=null;
    }
    internal void Reset()
    {
        Close();target=Delay=10;Level=2;activity=0;
        accepted=0;lastVote=LastFit=lastMotion=next=failureUntil=0;
    }
    internal void Vote(int delay,long now)
    {
        if(delay<0 || delay>40)return;
        if(now-lastVote>4*F)accepted=0;
        lastVote=now;
        votes[accepted++%5]=delay;
        if(accepted<3)return;
        int n=Math.Min(accepted,5);
        Array.Copy(votes,sorted,n);
        Array.Sort(sorted,0,n);
        int median=sorted[n/2],agree=0;
        for(int i=0;i<n;i++)if(Math.Abs(sorted[i]-median)<=5)agree++;
        if(agree<3)return;
        target+=.36*(median-target);
        LastFit=now;
    }

    internal void Adapt(float[] pose,float[] previous,double dt)
    {
        double speed=Math.Max(StereoAlignment.Distance(pose,previous)/.18,
            StereoAlignment.Angle(pose,previous)/115)/.04;
        activity+=(Math.Min(3,speed)-activity)*(1-Math.Exp(-dt/(speed>activity?.025:.135)));
        if(activity>.95)Level=1;
        else if(activity<.21)Level=3;
        else if(activity>.33 && activity<.8)Level=2;
        double step=8*Math.Min(.03,dt);
        Delay+=Math.Max(-step,Math.Min(step,target-Delay));
    }

    void Failed(long now)
    {
        Close();failureUntil=now+20*F;
    }

    internal void Tick(WristMotion history,float[] head,float[] current,float glassWidth,long now,double dt,
        bool visible,int adapter,GpuTexture gpu)
    {
        bool enough=history.History(now-F/25,past);
        if(enough && dt>0)Adapt(current,past,dt);
        if(!visible || !enough || gpu==null || dt<=0 || dt>.045)
        {
            if(pending || analysis!=null || now-lastMotion>F*4)Close();
            return;
        }
        if(analysis!=null)
        {
            if(!analysis.IsCompleted)return;
            var done=analysis;analysis=null;
            if(done.IsFaulted){_=done.Exception;Failed(now);return;}
            if(now-submitted<F/5)Vote(done.Result,now);
        }
        if(now<failureUntil)return;
        if(!pending)
        {
            if(now<next)return;
            next=now+F/4;
            if(activity<.35 || StereoAlignment.Distance(past,current)<.006 ||
                StereoAlignment.Distance(past,current)>.055)
            {
                if(now-lastMotion>4*F)Close();
                return;
            }
            lastMotion=now;
            var inv=Pose.Inverse(head);
            path=new float[21][];
            for(int i=0;i<path.Length;i++)
            {
                if(!history.History(now-i*F/500,past))return;
                var m=path[i]=Pose.Mul(inv,past);
                if(m[11]>-.20 || m[11]<-.73 || m[10]<.60 ||
                    Math.Abs(m[3])>-.6*m[11] || Math.Abs(m[7])>-.6*m[11])return;
            }
            width=glassWidth;
            Array.Copy(head,lastHead,12);
            if(capture==null)
            {
                // Warm up outside the sample interval. The first call may open
                // runtime handles and must not be matched against an old pose.
                capture=new StereoCapture(adapter,gpu);
                return;
            }
            capture.CenterOn(path[5]);
            submitted=now;
        }
        if(!capture.TryRead(out var l,out var r,out var error))
        {
            if(error!=null || now-submitted>F/10){Failed(now);return;}
            pending=true;return;
        }
        pending=false;
        if(now-submitted>F/18 || StereoAlignment.Angle(lastHead,head)>1.4 ||
            StereoAlignment.Distance(lastHead,head)>.005)return;
        var samples=path;float w=width;
        analysis=Task.Run(()=>WristRim.Estimate(l,r,samples,w));
    }
}
