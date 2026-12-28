using System;
using System.Diagnostics;
using V = (double x,double y,double z);

namespace MixMic;

// Prototype A. Input is a coherent snapshot of the three contacts in the
// normalized Unity hand frame, NOT three world-space positions. The Unity
// receiver and OpenVR grip must agree on the anatomical frame and origin.
internal sealed class WristTriad
{
    internal const int HoldMilliseconds=80;
    private static readonly long HoldTicks=Stopwatch.Frequency*HoldMilliseconds/1000;
    private readonly float[] local=new float[12],joint=new float[12];
    private readonly float[] previous=new float[12],future=new float[12],incoming=new float[12];
    private long before=-1;
    internal double LeadMs { get; set; }
    internal bool Predicted { get; private set; }
    private int hand;
    private string marker;
    private float width;
    internal long LastGoodAt { get; private set; }=-1;

    internal void Reset()
    {
        Predicted=false;
        LastGoodAt=-1;
        before=-1;
        hand=0;
        marker=null;
        width=0;
    }

    private static V Add(V a,V b)=>(a.x+b.x,a.y+b.y,a.z+b.z);
    private static V Sub(V a,V b)=>(a.x-b.x,a.y-b.y,a.z-b.z);
    private static V Scale(V a,double s)=>(a.x*s,a.y*s,a.z*s);
    private static double Dot(V a,V b)=>a.x*b.x+a.y*b.y+a.z*b.z;
    private static V Cross(V a,V b)=>(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
    private static V Unit(V v)=>Scale(v,1/Math.Sqrt(Dot(v,v)));
    private static V Col(float[] m,int i)=>(m[i],m[i+4],m[i+8]);
    private static void Put(float[] m,int i,V v){m[i]=(float)v.x;m[i+4]=(float)v.y;m[i+8]=(float)v.z;}

    // A = glass centre, B = A + one glass width along X, C = A + one
    // glass width along Y. XYZ triples in ABC order. Unity looks into +Z,
    // OpenVR into -Z. Reflect Z before constructing the outward normal.
    // Width is in tracking metres. A common positive scale on all three
    // contact positions cancels. Invalid samples leave the output untouched.
    internal static bool TrySolve(float[] points,float width,float[] result)
    {
        if(points==null || points.Length<9 || result==null || result.Length<12 ||
            !(width>=.02f && width<=.22f))return false;
        for(int i=0;i<9;i++)
            if(!(points[i]>=-1 && points[i]<=1))return false;

        V a=(points[0],points[1],-points[2]);
        V b=(points[3],points[4],-points[5]);
        V c=(points[6],points[7],-points[8]);
        V u=Sub(b,a),v=Sub(c,a);
        double l=Math.Sqrt(Dot(u,u)),h=Math.Sqrt(Dot(v,v));
        // Reject collapsed, skewed or badly torn triangles before normalizing.
        // These are consistency guards. A rigid but delayed sample can pass.
        if(l<1e-5 || h<1e-5 || Math.Abs(l-h)>.02*(l+h) || Math.Abs(Dot(u,v))>.04*l*h)
            return false;

        // Least-squares similarity fit for the right triangle. Centring A,B,C
        // gives axis covariances d/3 and e/3. With z fixed, maximize
        // x.d + (z cross x).e. This uses all points without a preferred axis.
        V d=Sub(Scale(u,2),v),e=Sub(Scale(v,2),u);
        V z=Unit(Cross(u,v)),x=Unit(Add(d,Cross(e,z))),y=Cross(z,x);
        double edge=(Dot(x,d)+Dot(y,e))*.25;
        if(!(edge>=width*.099999 && edge<=width*8.00001))return false;
        V centre=Scale(Sub(Scale(Add(Add(a,b),c),width/edge),Scale(Add(x,y),width)),1.0/3);
        if(!(Dot(centre,centre)<=.25*.25))return false;
        Put(result,0,x);Put(result,1,y);Put(result,2,z);Put(result,3,centre);
        return true;
    }

    // Times are local Stopwatch ticks. sampleAt marks receipt, not the
    // unknown capture time in VRChat. During a brief gap reuse only the
    // hand-relative transform and compose it with the current grip every frame.
    // Optional short extrapolation, local to the hand. Off unless explicitly
    // selected. Reception time cannot reveal the client's real render delay.
    private float[] Estimate(long now)
    {
        if(!(LeadMs>0 && LeadMs<=25) || before<0)return local;
        double ms=1000.0*(LastGoodAt-before)/Stopwatch.Frequency;
        double age=1000.0*(now-LastGoodAt)/Stopwatch.Frequency;
        if(ms<6 || ms>26 || age>ms*1.25)return local;
        double t=Math.Min(2,Math.Min(25,LeadMs+age)/ms);
        V delta=Sub(Col(local,3),Col(previous,3));
        if(Dot(delta,delta)>.000064 || Dot(Col(local,0),Col(previous,0))<.988 ||
            Dot(Col(local,1),Col(previous,1))<.988)return local;
        V Ahead(int i)=>Add(Col(local,i),Scale(Sub(Col(local,i),Col(previous,i)),t));
        V x=Unit(Ahead(0)),z=Unit(Cross(x,Ahead(1)));
        Put(future,0,x);Put(future,1,Cross(z,x));Put(future,2,z);Put(future,3,Ahead(3));
        Predicted=true;
        return future;
    }

    internal bool Solve(WristProfile p,float[] gripWorld,float[] points,long sampleAt,long now,float[] result)
    {
        Predicted=false;
        if(p==null || p.Hand is not (1 or 2) || !Pose.IsRigid(gripWorld) ||
            result==null || result.Length<12 || now<0)
        {
            Reset();
            return false;
        }
        if(hand!=p.Hand || marker!=p.Marker || width!=p.Width || now<LastGoodAt)
        {
            Reset();
            hand=p.Hand;
            marker=p.Marker;
            width=p.Width;
        }
        if(sampleAt>LastGoodAt && sampleAt<=now && now-sampleAt<=HoldTicks &&
            TrySolve(points,width,incoming))
        {
            before=LastGoodAt;
            Array.Copy(local,previous,12);
            Array.Copy(incoming,local,12);
            LastGoodAt=sampleAt;
        }
        if(LastGoodAt<0 || now-LastGoodAt>HoldTicks)return false;

        // Same grip-to-wrist model as WristAuto.Solve. Contact measurements
        // replace the elbow estimate, not the anatomical hand calibration.
        int side=hand==1?-1:1;
        V back=Col(gripWorld,2),outward=Scale(Col(gripWorld,0),side);
        V x=Scale(back,side);
        Put(joint,0,x);
        Put(joint,1,Cross(outward,x));
        Put(joint,2,outward);
        Put(joint,3,Add(Col(gripWorld,3),Add(Scale(back,.049),Scale(outward,.012))));
        Pose.Mul(joint,Estimate(now),result);
        return Pose.IsRigid(result);
    }
}
