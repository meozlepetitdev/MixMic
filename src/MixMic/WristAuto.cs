using System;
using System.Globalization;
using V = (double x,double y,double z);

namespace MixMic;

// A public avatar is untrusted. Only a fixed-size marker, never paths, code or
// network destinations, can influence the overlay. Distances are in metres.
internal sealed class WristProfile
{
    internal int Hand;
    internal float Upper,Lower,Shoulder,Eye,Width;
    internal float[] Offset;
    internal string Marker;
    internal bool IntegratedCase=>Marker!=null && Marker[3]=='3';
    internal bool ContactPose=>Marker!=null && Marker[3]=='4';
    internal static bool IsMarker(string marker)=>marker!=null && marker.Length==55 &&
        marker.StartsWith("MMW",StringComparison.Ordinal) && marker[3] is '2' or '3' or '4' &&
        marker[4]=='_' && marker[5] is 'L' or 'R' && marker[6]=='_';
    internal float Scale=1;

    internal static WristProfile Parse(string marker,float scale)
    {
        if(!IsMarker(marker))return null;
        var n=new short[12];
        for(int i=0;i<12;i++)
            if(!short.TryParse(marker.Substring(7+i*4,4),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out n[i]))return null;
        float widthMm=marker[3]=='4'?n[7]/100f:n[7];
        if(Math.Abs((int)n[0])>350 || Math.Abs((int)n[1])>350 || Math.Abs((int)n[2])>350 ||
           widthMm<20 || widthMm>220 || n[8]<50 || n[8]>900 || n[9]<50 || n[9]>900 ||
           n[10]<30 || n[10]>700 || n[11]<200 || n[11]>5000)return null;
        if(scale<0)scale=-scale*1000/n[11];
        if(!(scale>=.025f && scale<=25))return null;
        // Reflect both bases across Z for Unity -> OpenVR.
        float x=-n[3]/32767f,y=-n[4]/32767f,z=n[5]/32767f,w=n[6]/32767f;
        float len=x*x+y*y+z*z+w*w;
        if(Math.Abs(len-1)>.021f)return null;
        float k=2/len;
        // Work in tracking space. Even a very small or giant avatar must
        // not create a room-sized overlay or move it far from the wrist.
        float s=Math.Max(.25f,Math.Min(3f,scale))*.001f;
        float gripScale=Math.Max(.5f,Math.Min(2f,1.65f/(n[11]*s)));
        float metres=s*gripScale;
        float[] offset={
            1-k*(y*y+z*z),k*(x*y-z*w),k*(x*z+y*w),n[0]*metres,
            k*(x*y+z*w),1-k*(x*x+z*z),k*(y*z-x*w),n[1]*metres,
            k*(x*z-y*w),k*(y*z+x*w),1-k*(x*x+y*y),-n[2]*metres};
        if(!Pose.IsRigid(offset) || offset[3]*offset[3]+offset[7]*offset[7]+offset[11]*offset[11]>.25f*.25f)return null;
        return new WristProfile {Hand=marker[5]=='L'?1:2,Marker=marker,Scale=scale,Offset=offset,
            Width=Math.Max(.034f,Math.Min(.16f,widthMm*metres)),Upper=n[8]*metres,Lower=n[9]*metres,
            Shoulder=n[10]*metres,Eye=n[11]*metres};
    }
}

// Corrections live in the unadjusted dial frame, never in room space or
// controller space. Cache the matrix so following a moving arm allocates nothing.
internal sealed class WristTrim
{
    WristPlacement last;
    float[] matrix;
    internal void Apply(float[] dial,WristPlacement correction,float[] result)
    {
        if(!correction.SameTransform(last))
        {
            last=correction.Copy();
            matrix=Pose.Placement(last);
        }
        Pose.Mul(dial,matrix,result);
    }
}

// Two-link arm estimate. The tracked hand determines twist, while the
// shoulder/wrist reach and an elbow pole determine the forearm direction.
// All matrices use the row-major 3x4 OpenVR convention, +Z facing the reader.
internal sealed class WristAuto
{
    static V Col(float[] a,int i)=>(a[i],a[i+4],a[i+8]);
    static V Add(V a,V b)=>(a.x+b.x,a.y+b.y,a.z+b.z);
    static V Scale(V a,double s)=>(a.x*s,a.y*s,a.z*s);
    static V Sub(V a,V b)=>Add(a,Scale(b,-1));
    static double Dot(V a,V b)=>a.x*b.x+a.y*b.y+a.z*b.z;
    static V Cross(V a,V b)=>(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
    static V Plane(V a,V axis)=>Sub(a,Scale(axis,Dot(a,axis)));
    static V Unit(V v,V fallback)
    {
        double len=Dot(v,v);
        return len<1e-8?fallback:Scale(v,1/Math.Sqrt(len));
    }
    static void Set(float[] m,int i,V v){m[i]=(float)v.x;m[4+i]=(float)v.y;m[8+i]=(float)v.z;}
    static double Bound(double value,double low,double high)=>Math.Max(low,Math.Min(high,value));
    readonly float[] frame=new float[12],joint=new float[12];
    V lastAxis,lastRight;
    int side;
    internal void Reset()=>side=0;

    // Input is the driver handgrip component in standing space. Its origin
    // is in the palm. Approximate the joint towards the base of the palm.
    internal bool Solve(WristProfile p,float[] head,float[] controller,double dt,float[] result)
    {
        if(p==null || !Pose.IsRigid(controller))return false;
        int sign=p.Hand==1?-1:1;
        V back=Col(controller,2),outward=Scale(Col(controller,0),sign);
        Set(joint,0,Scale(back,sign));
        Set(joint,1,Cross(outward,Col(joint,0)));
        Set(joint,2,outward);
        Set(joint,3,Add(Col(controller,3),Add(Scale(back,.049),Scale(outward,.012))));
        return SolveWrist(p,head,joint,dt,result);
    }

    internal bool SolveWrist(WristProfile p,float[] head,float[] wrist,double dt,float[] result)
    {
        if(p==null || p.Hand is not (1 or 2) || !Pose.IsRigid(head) || !Pose.IsRigid(wrist) ||
           !Pose.IsRigid(p.Offset) || result==null || result.Length<12 || !(dt>=0) ||
           !(p.Upper>0 && p.Lower>0 && p.Eye>0 && p.Shoulder>0))return false;
        bool fresh=side!=p.Hand || dt>.20 || dt==0;
        int sign=p.Hand==1?-1:1;
        V up=(0,1,0),right=Unit(Plane(Col(head,0),up),(1,0,0));
        // Head yaw is a proxy for torso yaw. Suppress brief head movements.
        if(!fresh)right=Unit(Add(lastRight,Scale(Sub(right,lastRight),1-Math.Exp(-dt/.22))),right);
        V outward=Scale(right,sign),back=Cross(right,up);
        V shoulder=Add(Col(head,3),Add(Scale(outward,Bound(p.Shoulder,.10,.29)),
            Add(Scale(up,-Bound(p.Eye*.125,.12,.32)),Scale(back,.07))));
        V position=Col(wrist,3),reach=Sub(position,shoulder);
        double distance=Math.Sqrt(Dot(reach,reach));
        if(!(distance>.03 && distance<1.6))return false;
        V along=Scale(reach,1/distance),fingers=Scale(Col(wrist,0),-sign);
        double upper=Bound(p.Upper,.14,.48),lower=Bound(p.Lower,.13,.46);
        double cos=Bound((distance*distance+lower*lower-upper*upper)/(2*distance*lower),-.20,1);
        V pole=Plane(Add(Scale(outward,.64),Add(Scale(up,-.88),Scale(back,.38))),along);
        // Fingers give a second cue to the elbow plane, not a rigid anchor.
        V bend=Unit(Sub(pole,Scale(Plane(fingers,along),.85)),Unit(pole,up));
        V distal=Unit(Sub(Scale(along,cos),Scale(bend,Math.Sqrt(1-cos*cos))),fingers);
        // A straight wrist is more likely when extending the hand backwards
        // already closes the shoulder-elbow-wrist chain. Fade this prior out
        // smoothly as the mismatch exceeds normal grip/shoulder uncertainty.
        V upperGuess=Sub(reach,Scale(fingers,lower));
        double mismatch=(Math.Sqrt(Dot(upperGuess,upperGuess))-upper)/.034;
        double straight=.83/(1+mismatch*mismatch);
        distal=Unit(Add(Scale(distal,1-straight),Scale(fingers,straight)),distal);
        if(!fresh)distal=Unit(Add(lastAxis,Scale(Sub(distal,lastAxis),1-Math.Exp(-dt/.026))),distal);
        // Shortest rotation from the hand to the forearm preserves palm twist
        // during flexion, without Euler wrap or projecting a near-zero normal.
        V z=Col(wrist,2),axis=Cross(fingers,distal);
        double denom=1+Dot(fingers,distal);
        if(denom>.005)z=Add(z,Add(Cross(axis,z),Scale(Cross(axis,Cross(axis,z)),1/denom)));
        V x=Scale(distal,-sign),y=Unit(Cross(z,x),Col(wrist,1));
        Set(frame,0,x);Set(frame,1,y);Set(frame,2,Cross(x,y));Set(frame,3,position);
        Pose.Mul(frame,p.Offset,result);
        if(!Pose.IsRigid(result))return false;
        lastAxis=distal;lastRight=right;side=p.Hand;
        return true;
    }
}
