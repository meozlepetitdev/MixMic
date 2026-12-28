using System;

namespace MixMic;

// Geometry from unity/Build/WatchHardware.cs. Search only along the recent
// trajectory. No translation, rotation or scale is learned from the image.
internal static class WristRim
{
    static int Light(StereoEye e,float[] p,double x,double y,double z)
    {
        double depth=-(p[8]*x+p[9]*y+p[10]*z+p[11]);
        if(depth<.12)return -1;
        double u=((p[0]*x+p[1]*y+p[2]*z+p[3])/depth-e.Left)*e.Width/(e.Right-e.Left)-.5;
        double v=(-(p[4]*x+p[5]*y+p[6]*z+p[7])/depth-e.Top)*e.Height/(e.Bottom-e.Top)-.5;
        if(!(u>=0 && v>=0 && u<e.Width-1 && v<e.Height-1))return -1;
        int i=((int)v*e.Width+(int)u)*4;
        double fx=u-(int)u,fy=v-(int)v;
        var pixels=e.Rgba;
        double L(int k)=>(pixels[k]+2*pixels[k+1]+pixels[k+2])*.25;
        int j=i+4*e.Width;
        return (int)((L(i)*(1-fx)+L(i+4)*fx)*(1-fy)+(L(j)*(1-fx)+L(j+4)*fx)*fy);
    }

    static double Score(StereoEye e,float[] p,double unit)
    {
        int sides=0;
        double total=0;
        for(int side=0;side<4;side++)
        {
            bool vertical=side<2;
            double sign=side%2==0?1:-1;
            double edge=vertical?21.5:21.5*640/416;
            int votes=0;
            for(int i=-4;i<=4;i++)
            {
                double offset=(vertical?4.6:2.1)*i;
                int At(double grow,double depth)
                {
                    double along=(edge+grow)*sign;
                    return Light(e,p,(vertical?along:offset)*unit,(vertical?offset:along)*unit,-depth*unit);
                }
                int peak=At(2.23,.58),inner=At(.52,0),outer=At(3.55,1.9);
                if(peak<35 || inner<0 || outer<0)continue;
                double contrast=peak-.55*inner-.45*outer;
                if(contrast<14 || peak<inner+8)continue;
                total+=Math.Min(100,contrast);
                votes++;
            }
            if(votes>=4)sides++;
        }
        return sides>=3?total/36:0;
    }

    static int Match(StereoEye e,float[][] path,float width)
    {
        var inverse=Pose.Inverse(e.EyeToHead);
        var local=new float[12];
        double[] scores=new double[path.Length];
        int best=0;
        for(int i=0;i<path.Length;i++)
        {
            Pose.Mul(inverse,path[i],local);
            scores[i]=Score(e,local,width/43);
            if(scores[i]>scores[best])best=i;
        }
        if(scores[best]<13)return -1;
        for(int i=0;i<path.Length;i++)
            if(Math.Abs(i-best)>=5 && scores[i]>.88*scores[best])return -1;
        return best;
    }

    // One candidate every 2 ms. A high score in one eye is insufficient.
    internal static int Estimate(StereoEye l,StereoEye r,float[][] path,float width)
    {
        int a=Match(l,path,width);
        if(a<0)return -1;
        int b=Match(r,path,width);
        return b>=0 && Math.Abs(a-b)<=3?a+b:-1;
    }
}
