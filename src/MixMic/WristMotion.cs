using System;
using System.Diagnostics;

namespace MixMic;

// UI/VR thread. Delay the completed dial in standing space before converting
// back to the current controller frame. A delayed hand-local offset alone
// cannot compensate a whole-arm translation.
internal sealed class WristMotion
{
    const int Capacity=32;
    readonly float[][] poses=new float[Capacity][];
    readonly long[] ticks=new long[Capacity];
    readonly float[] filtered=new float[12], delayed=new float[12], delta=new float[12],
        inv=new float[12], rotation=new float[12];
    int count,index;
    internal WristMotion(){for(int i=0;i<Capacity;i++)poses[i]=new float[12];}
    internal void Reset()=>count=0;

    // Normalized quaternion interpolation in A's frame. Consecutive samples
    // are less than 60 degrees apart (larger jumps restart the history).
    void Blend(float[] a,float[] b,double t,float[] result)
    {
        if(t<=0 || t>=1){Array.Copy(t<=0?a:b,result,12);return;}
        Pose.Mul(Pose.Inverse(a,inv),b,delta);
        double w=.5*Math.Sqrt(1+delta[0]+delta[5]+delta[10]);
        double k=t/(4*w);
        double x=k*(delta[9]-delta[6]),y=k*(delta[2]-delta[8]),z=k*(delta[4]-delta[1]);
        w=1-t+t*w;
        double s=2/(w*w+x*x+y*y+z*z);
        rotation[0]=(float)(1-s*(y*y+z*z));rotation[1]=(float)(s*(x*y-z*w));rotation[2]=(float)(s*(x*z+y*w));
        rotation[4]=(float)(s*(x*y+z*w));rotation[5]=(float)(1-s*(x*x+z*z));rotation[6]=(float)(s*(y*z-x*w));
        rotation[8]=(float)(s*(x*z-y*w));rotation[9]=(float)(s*(y*z+x*w));rotation[10]=(float)(1-s*(x*x+y*y));
        Pose.Mul(a,rotation,result);
        Pose.NormalizeAxes(result);
        for(int i=3;i<12;i+=4)result[i]=(float)(a[i]+t*(b[i]-a[i]));
    }

    internal bool History(long target,float[] result)
    {
        if(count==0)return false;
        int hi=index,lo=index;
        for(int j=1;j<count && ticks[lo]>target;j++)
        {
            hi=lo;lo=(lo+Capacity-1)%Capacity;
        }
        Blend(poses[lo],poses[hi],lo==hi?1:(target-ticks[lo])/(double)(ticks[hi]-ticks[lo]),result);
        return ticks[lo]<=target;
    }
    internal void Apply(float[] world,long stamp,double delayMs,int smoothing)
    {
        if(!Pose.IsRigid(world)){Reset();return;}
        double dt=(stamp-ticks[index])/(double)Stopwatch.Frequency;
        if(count>0 && (dt<=0 || dt>.065 || StereoAlignment.Distance(world,poses[index])>.16 ||
            StereoAlignment.Angle(world,poses[index])>55))Reset();
        index=(index+1)%Capacity;
        ticks[index]=stamp;
        Array.Copy(world,poses[index],12);
        count=Math.Min(count+1,Capacity);
        if(count==1){Array.Copy(world,filtered,12);return;}
        long target=stamp-(long)(Math.Max(0,Math.Min(40,delayMs))*Stopwatch.Frequency/1000);
        History(target,delayed);
        if(smoothing>0)
        {
            // Strong attenuation at rest. Open the filter as positional or
            // angular travel exceeds normal submillimetre tracking noise.
            double dist=StereoAlignment.Distance(filtered,delayed);
            double angle=StereoAlignment.Angle(filtered,delayed);
            double interval=Math.Max(.006,Math.Min(.018,dt));
            double motion=Math.Max(dist/.23,angle/145)/interval;
            double tau=(smoothing==1?.012:smoothing==2?.023:.036)/(1+motion*motion);
            if(angle<60)Blend(filtered,delayed,1-Math.Exp(-dt/tau),world);
            else Array.Copy(delayed,world,12);
        }
        else Array.Copy(delayed,world,12);
        Array.Copy(world,filtered,12);
    }
}
