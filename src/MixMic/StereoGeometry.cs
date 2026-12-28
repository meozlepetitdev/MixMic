using System;
using System.Collections.Generic;
using System.Drawing;
using V = (double x,double y,double z);

namespace MixMic;

// All calculations are in the same HMD frame, metres, looking down -Z.
// Units of the four dots in the private glass shader are 1/43 of its width.
internal sealed class StereoGeometry
{
    internal sealed class Measurement
    {
        internal float[] Glass;
        internal double Width, Rms;
    }
    static readonly double[] X={-15,15,15,-15}, Y={24,24,-24,-24};
    static V Add(V a,V b)=>(a.x+b.x,a.y+b.y,a.z+b.z);
    static V Sub(V a,V b)=>(a.x-b.x,a.y-b.y,a.z-b.z);
    static V Scale(V a,double s)=>(a.x*s,a.y*s,a.z*s);
    static double Dot(V a,V b)=>a.x*b.x+a.y*b.y+a.z*b.z;
    static V Cross(V a,V b)=>(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
    static double Length(V v)=>Math.Sqrt(Dot(v,v));
    static V Unit(V v)=>Scale(v,1/Length(v));
    static V Col(float[] m,int c)=>(m[c],m[4+c],m[8+c]);
    static void Set(float[] m,int i,V a){m[i]=(float)a.x;m[i+4]=(float)a.y;m[i+8]=(float)a.z;}
    static V Rotate(float[] m,V v)=>Add(Add(Scale(Col(m,0),v.x),Scale(Col(m,1),v.y)),Scale(Col(m,2),v.z));

    static bool Valid(StereoEye e)=>e!=null && e.Width>=32 && e.Height>=32 && e.Width<=4096 && e.Height<=4096 &&
        e.Right>e.Left && e.Bottom>e.Top && Pose.IsRigid(e.EyeToHead);
    static V Ray(StereoEye e,PointF p)=>Unit(Rotate(e.EyeToHead,
        (e.Left+(e.Right-e.Left)*p.X/e.Width,-e.Top-(e.Bottom-e.Top)*p.Y/e.Height,-1)));
    static bool Triangulate(StereoEye l,StereoEye r,PointF a,PointF b,out V point)
    {
        point=default;
        var u=Ray(l,a);var v=Ray(r,b);
        var p=Col(l.EyeToHead,3);var q=Col(r.EyeToHead,3);var d=Sub(q,p);
        double c=Dot(u,v), det=1-c*c;
        if(!(det>.0005))return false;
        double s=(Dot(u,d)-c*Dot(v,d))/det, t=s*c-Dot(v,d);
        if(!(s>.12 && s<1.1 && t>.12 && t<1.1))return false;
        var h=Add(p,Scale(u,s));var k=Add(q,Scale(v,t));
        point=Scale(Add(h,k),.5);
        return Length(Sub(h,k))<.003;
    }

    // Refit all eight projections together. Only seven free variables:
    // centre, three infinitesimal rotations and a single uniform width.
    static double Residual(StereoEye e,PointF[] observed,V centre,V x,V y,double w,double[] errors,int offset)
    {
        var m=e.EyeToHead;
        var origin=Sub(centre,Col(m,3));
        double sum=0;
        for(int i=0;i<4;i++)
        {
            var p=Add(origin,Scale(Add(Scale(x,X[i]),Scale(y,Y[i])),w/43));
            double z=-Dot(p,Col(m,2));
            if(z<=.08)return double.PositiveInfinity;
            double dx=(Dot(p,Col(m,0))/z-e.Left)*e.Width/(e.Right-e.Left)-observed[i].X;
            double dy=(-Dot(p,Col(m,1))/z-e.Top)*e.Height/(e.Bottom-e.Top)-observed[i].Y;
            errors[offset++]=dx;errors[offset++]=dy;
            sum+=dx*dx+dy*dy;
        }
        return sum;
    }

    static bool Solve(double[,] a,double[] delta)
    {
        for(int i=0;i<7;i++)
        {
            int best=i;
            for(int j=i+1;j<7;j++)if(Math.Abs(a[j,i])>Math.Abs(a[best,i]))best=j;
            if(!(Math.Abs(a[best,i])>1e-10))return false;
            for(int j=i;j<8;j++)(a[best,j],a[i,j])=(a[i,j],a[best,j]);
            double pivot=a[i,i];
            for(int j=i;j<8;j++)a[i,j]/=pivot;
            for(int j=0;j<7;j++)if(j!=i)
            {
                double m=a[j,i];
                for(int k=i;k<8;k++)a[j,k]-=m*a[i,k];
            }
        }
        for(int i=0;i<7;i++)delta[i]=a[i,7];
        return true;
    }

    internal static Measurement Fit(StereoEye l,StereoEye r,PointF[] a,PointF[] b)
    {
        if(!Valid(l)||!Valid(r)||a?.Length!=4||b?.Length!=4)return null;
        V centre=default,x=default,y=default;
        for(int i=0;i<4;i++)
        {
            if(!Triangulate(l,r,a[i],b[i],out V p))return null;
            centre=Add(centre,Scale(p,.25));
            x=Add(x,Scale(p,.25*43/X[i]));
            y=Add(y,Scale(p,.25*43/Y[i]));
        }
        double w=(Length(x)+Length(y))*.5;
        if(!(w>.018 && w<.24 && Math.Abs(Length(x)-Length(y))<w*.35 && Math.Abs(Dot(x,y))<w*w*.35))return null;
        x=Unit(x);y=Unit(Cross(Cross(x,y),x));
        double[] error=new double[16],tmp=new double[16],d=new double[7];
        double[,] jac=new double[7,16],normal=new double[7,8];
        double Evaluate(V p,V u,V v,double width,double[] dst)=>
            Residual(l,a,p,u,v,width,dst,0)+Residual(r,b,p,u,v,width,dst,8);
        for(int iteration=0;iteration<7;iteration++)
        {
            double cost=Evaluate(centre,x,y,w,error);
            if(!(cost<1600))return null;
            if(cost<1e-9)break;
            const double h=1e-6;
            for(int i=0;i<7;i++)
            {
                V q=i%3==0?(h,0,0):i%3==1?(0,h,0):(0,0,h);
                bool turn=i>=3 && i<=5;
                Evaluate(i<3?Add(centre,q):centre,turn?Add(x,Cross(q,x)):x,turn?Add(y,Cross(q,y)):y,i==6?w+h:w,tmp);
                for(int k=0;k<16;k++)jac[i,k]=(tmp[k]-error[k])/h;
            }
            Array.Clear(normal,0,normal.Length);
            for(int i=0;i<7;i++)
            {
                for(int j=0;j<=7;j++)
                    for(int k=0;k<16;k++)normal[i,j]+=jac[i,k]*(j==7?-error[k]:jac[j,k]);
                normal[i,i]+=1e-6;
            }
            if(!Solve(normal,d))return null;
            V turnBy=(d[3],d[4],d[5]);
            centre=Add(centre,(d[0],d[1],d[2]));
            x=Unit(Add(x,Cross(turnBy,x)));
            y=Unit(Cross(Cross(x,Add(y,Cross(turnBy,y))),x));
            w+=d[6];
        }
        double rms=Math.Sqrt(Evaluate(centre,x,y,w,error)/8);
        V z=Cross(x,y);
        if(!(rms<=1.35 && w>.02 && w<.22 && -Dot(z,Unit(centre))>.24))return null;
        var pose=new float[12];
        Set(pose,0,x);Set(pose,1,y);Set(pose,2,z);Set(pose,3,centre);
        return Pose.IsRigid(pose)?new Measurement{Glass=pose,Width=w,Rms=rms}:null;
    }

    // Work on a worker thread. Traverse each connected component once,
    // reusing the queue and mask, with a bound on the candidate search.
    byte[] mask;
    int[] queue;
    static int ColorId(byte[] p,int i)
    {
        int r=p[i],g=p[i+1],b=p[i+2];
        if(g>=140)
        {
            if(r<=95 && g-r>=85)
            {
                if(b>=140 && b-r>=85)return 1;
                if(b<=95 && g-b>=85)return 4;
            }
            else if(r>=140 && b<=95 && Math.Min(r,g)-b>=85)return 3;
        }
        else if(g<=95 && Math.Min(r,b)>=140 && Math.Min(r,b)-g>=85)return 2;
        return 0;
    }
    PointF[] Detect(StereoEye eye)
    {
        if(!Valid(eye))return null;
        int w=eye.Width,h=eye.Height,n=w*h;
        byte[] p=eye.Rgba;
        if(p==null || p.Length<4*n)return null;
        if(mask==null || mask.Length<n){mask=new byte[n];queue=new int[n];}
        for(int i=0;i<n;i++)mask[i]=(byte)ColorId(p,i*4);
        var blobs=new List<(PointF pos,int area)>[4];
        for(int i=0;i<4;i++)blobs[i]=new();
        for(int i=0;i<n;i++)
        {
            int id=mask[i];
            if(id==0)continue;
            int count=1,x0=w,x1=0,y0=h,y1=0;
            queue[0]=i;mask[i]=0;
            double sx=0,sy=0;
            void Visit(int k)
            {
                if(mask[k]!=id)return;
                mask[k]=0;queue[count++]=k;
            }
            for(int j=0;j<count;j++)
            {
                int k=queue[j],y=k/w,x=k-w*y;
                sx+=x;sy+=y;
                x0=Math.Min(x0,x);x1=Math.Max(x1,x);y0=Math.Min(y0,y);y1=Math.Max(y1,y);
                if(x>0)Visit(k-1);
                if(x<w-1)Visit(k+1);
                if(y>0)Visit(k-w);
                if(y<h-1)Visit(k+w);
            }
            int dx=x1-x0+1,dy=y1-y0+1;
            if(count<12 || count>40000 || x0==0 || y0==0 || x1==w-1 || y1==h-1 ||
                Math.Max(dx,dy)>5*Math.Min(dx,dy) || count<dx*dy*.30)continue;
            float cx=(float)(sx/count+.5),cy=(float)(sy/count+.5);
            // Require a dark surround on the glass to suppress matching scenery.
            int dark=0;
            for(int j=0;j<12;j++)
            {
                double angle=j*Math.PI/6;
                int u=(int)(cx+.70*dx*Math.Cos(angle)),v=(int)(cy+.70*dy*Math.Sin(angle));
                if(u<0 || v<0 || u>=w || v>=h)continue;
                int k=(v*w+u)*4;
                if(Math.Max(p[k],Math.Max(p[k+1],p[k+2]))<115)dark++;
            }
            if(dark>=7 && blobs[id-1].Count<128)blobs[id-1].Add((new PointF(cx,cy),count));
        }
        foreach(var list in blobs)if(list.Count==0)return null;
        PointF[] best=null;
        double score=double.MaxValue,next=double.MaxValue;
        int visits=0;
        foreach(var a in blobs[0])foreach(var b in blobs[1])foreach(var c in blobs[2])foreach(var d in blobs[3])
        {
            if(++visits>120000)return null;
            double ux=b.pos.X-a.pos.X,uy=b.pos.Y-a.pos.Y,vx=d.pos.X-a.pos.X,vy=d.pos.Y-a.pos.Y;
            double area=Math.Abs(ux*vy-uy*vx),avg=(a.area+b.area+c.area+d.area)*.25;
            double errX=ux+d.pos.X-c.pos.X,errY=uy+d.pos.Y-c.pos.Y;
            double ratio=area/avg; // 30 * 48 / (pi * 4^2)
            if(ratio<13 || ratio>53 || Math.Min(Math.Min(a.area,b.area),Math.Min(c.area,d.area))<avg*.42)continue;
            double quality=Math.Sqrt((errX*errX+errY*errY)/area)+Math.Abs(ratio/28.65-1)*.4;
            if(quality<score){next=score;score=quality;best=new[]{a.pos,b.pos,c.pos,d.pos};}
            else if(quality<next)next=quality;
        }
        return score<.52 && next-score>.045?best:null;
    }

    internal Measurement Measure(StereoEye l,StereoEye r)
    {
        var a=Detect(l);
        return a==null?null:Fit(l,r,a,Detect(r));
    }
}
