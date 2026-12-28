using System;
using System.Collections.Generic;

namespace MixMic;

// The observed dial T and the uncorrected contact solution R are both
// expressed relative to the grip. Solve T = B * scaleTranslation(R, s).
// Scaling the full lever arm is important as the forearm rotates under IK.
// Any constant offset at the joint is absorbed by B's translation.
internal sealed class StereoAlignment
{
    internal const int Required=5;
    sealed class Sample
    {
        internal float[] Raw,Target,View;
        internal double Scale,Error;
    }
    readonly List<Sample> samples=new();
    internal int Count=>samples.Count;
    internal void Clear()=>samples.Clear();
    internal enum Result { Invalid, Same, Collected, Unstable, Complete }

    internal static double Angle(float[] a,float[] b)
    {
        double trace=0;
        for(int i=0;i<12;i++)if(i%4!=3)trace+=(double)a[i]*b[i];
        return Math.Acos(Math.Max(-1,Math.Min(1,(trace-1)*.5)))*180/Math.PI;
    }
    internal static double Distance(float[] a,float[] b)
    {
        double sum=0;
        for(int i=3;i<12;i+=4){double d=a[i]-b[i];sum+=d*d;}
        return Math.Sqrt(sum);
    }
    internal static void ScaleArm(float[] p,float scale)
    {
        p[3]*=scale;p[7]*=scale;p[11]*=scale;
    }
    static void Normalize(float[] p,int i)
    {
        double sum=0;
        for(int j=i;j<12;j+=4)sum+=p[j]*p[j];
        for(int j=i;j<12;j+=4)p[j]/=(float)Math.Sqrt(sum);
    }
    static float[] Mean(float[][] values)
    {
        float[] p=new float[12];
        foreach(var value in values)for(int j=0;j<12;j++)p[j]+=value[j]/values.Length;
        Normalize(p,0);
        float dot=p[0]*p[1]+p[4]*p[5]+p[8]*p[9];
        for(int i=1;i<12;i+=4)p[i]-=p[i-1]*dot;
        Normalize(p,1);
        p[2]=p[4]*p[9]-p[8]*p[5];p[6]=p[8]*p[1]-p[0]*p[9];p[10]=p[0]*p[5]-p[4]*p[1];
        return p;
    }

    internal Result Add(StereoGeometry.Measurement hit,float[] gripInHead,float[] rawInGrip,float nominal,
        out WristPlacement fit,out double rms)
    {
        fit=null;rms=-1;
        if(hit==null || !Pose.IsRigid(hit.Glass) || !Pose.IsRigid(gripInHead) || !Pose.IsRigid(rawInGrip))return Result.Invalid;
        double scale=hit.Width/nominal;
        if(!(scale>=.75 && scale<=1.5 && hit.Rms>=0 && hit.Rms<=1.35))return Result.Invalid;
        var target=Pose.Mul(Pose.Inverse(gripInHead),hit.Glass);
        if(Distance(target,rawInGrip)>.19)return Result.Invalid;
        foreach(var sample in samples)
            if(Angle(sample.View,hit.Glass)<9)return Result.Same;
        samples.Add(new Sample{Raw=(float[])rawInGrip.Clone(),Target=target,View=hit.Glass,Scale=scale,Error=hit.Rms});
        if(Count<Required)return Result.Collected;
        double meanScale=0,cost=0;
        foreach(var s in samples){meanScale+=s.Scale/Count;cost+=s.Error*s.Error/Count;}
        var all=new float[Count][];
        for(int i=0;i<Count;i++)
        {
            var s=samples[i];
            ScaleArm(s.Raw,(float)meanScale);
            all[i]=Pose.Mul(s.Target,Pose.Inverse(s.Raw));
        }
        var bias=Mean(all);
        fit=Pose.FromMatrix(bias,(float)meanScale);
        foreach(var s in samples)
        {
            var predicted=Pose.Mul(bias,s.Raw);
            if(Math.Abs(s.Scale/meanScale-1)>.035 || Distance(predicted,s.Target)>.005 ||
                Angle(predicted,s.Target)>5)fit=null;
        }
        if(fit==null){Clear();return Result.Unstable;}
        rms=Math.Sqrt(cost);
        return Result.Complete;
    }
}
