using System;
using System.Diagnostics;

namespace MixMic;

internal static class WristTriadTests
{
    const float Width=.043f;
    static int checks;
    static void Check(bool success,string message)
    {
        checks++;
        if(!success)throw new Exception(message);
    }

    // Independent forward model: place each test sender on the glass,
    // transform into the hand, then convert the three points to Unity axes.
    static float[] Points(float[] pose,float width=Width,float factor=1)
    {
        var points=new float[9];
        for(int i=0;i<3;i++)
        {
            var pt=Pose.Apply(pose,i==1?width:0,i==2?width:0,0);
            points[3*i]=factor*pt[0];
            points[3*i+1]=factor*pt[1];
            points[3*i+2]=-factor*pt[2];
        }
        return points;
    }
    static bool Near(float[] m,float[] target,float tolerance=2e-6f)
    {
        for(int i=0;i<12;i++)
            if(!(Math.Abs(m[i]-target[i])<=tolerance))return false;
        return true;
    }

    static void Geometry()
    {
        float[] output=new float[12];
        // The wire profile keeps two decimals of millimetres. Changing avatar
        // size multiplies the measured local distances, including the offset.
        const string key="MMW4_L_FFCE0000FFDD0000000000007FFF101B012C010400B40672";
        var fixture=Pose.RotX(-37,-.050f,0,.035f);
        foreach(float factor in new[]{.65f,1f,1.8f})
        {
            var profile=WristProfile.Parse(key,factor);
            Check(profile!=null && profile.ContactPose && Math.Abs(profile.Width-.04123f)<1e-6f,
                "contact profile width");
            Check(WristTriad.TrySolve(Points(fixture,.04123f,factor),profile.Width,output) &&
                Near(output,fixture),"scaled profile conversion");
        }
        float[] factorSet={.1f,.35f,1f,1.65f/1.328f,2.1f,8f};
        for(int tilt=-180;tilt<=180;tilt+=30)
        for(int turn=-180;turn<=180;turn+=30)
        for(int roll=-180;roll<=180;roll+=30)
        {
            float[] pose=Pose.Placement(new WristPlacement{X=-.029f,Y=-.004f,Z=.039f,Pitch=tilt,Yaw=turn,Roll=roll});
            foreach(float scale in factorSet)
            {
                var p=Points(pose,Width,scale);
                Check(WristTriad.TrySolve(p,Width,output),"valid triangle rejected");
                Check(Pose.IsRigid(output) && Near(output,pose),"reflection, translation or handedness error");
            }
        }
        var reference=Pose.RotX(42,.034f,-.004f,.041f);
        float[] points=Points(reference);
        points[4]+=.00002f;
        points[7]-=.00004f;
        Check(WristTriad.TrySolve(points,Width,output) && Pose.IsRigid(output) && Near(output,reference,.003f),
            "small asynchronous perturbations should still fit an orthonormal basis");
        var before=(float[])output.Clone();
        foreach(float bad in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity,1.01f,-1.01f})
        for(int i=0;i<9;i++)
        {
            var corrupt=Points(reference);
            corrupt[i]=bad;
            Check(!WristTriad.TrySolve(corrupt,Width,output) && Near(before,output,0),"invalid coordinate changed output");
        }
        foreach(float bad in new[]{float.NaN,float.PositiveInfinity,-Width,0,.3f})
            Check(!WristTriad.TrySolve(points,bad,output),"invalid width");
        var collinear=Points(reference);
        Array.Copy(collinear,3,collinear,6,3);
        var torn=Points(reference);
        torn[3]+=.005f;
        var skew=Points(reference);
        skew[6]+=.005f;
        foreach(var bad in new[]{null,new float[0],new float[8],new float[9],collinear,torn,skew,
                    Points(reference,Width,.05f),Points(reference,Width,9),Points(Pose.RotX(0,.27f,0,0))})
            Check(!WristTriad.TrySolve(bad,Width,output) && Near(before,output,0),"inconsistent sample or out-of-range pose");
        Check(!WristTriad.TrySolve(points,Width,null) && !WristTriad.TrySolve(points,Width,new float[11]),"invalid destination");
    }

    static void Timing()
    {
        var solver=new WristTriad();
        long start=Stopwatch.Frequency,hold=Stopwatch.Frequency*WristTriad.HoldMilliseconds/1000;
        float[] result=new float[12],local=Pose.RotX(27,-.031f,.005f,.036f),points=Points(local);
        var grip=Pose.RotX(-75,.12f,1.35f,-.40f);
        var p=new WristProfile{Hand=1,Marker="left",Width=Width};
        foreach(int side in new[]{-1,1})
        {
            p.Hand=side<0?1:2;
            // Express the wrist relative to a grip whose local axes are XYZ.
            float[] hand={0,0,side,side*.012f, 0,-1,0,0, side,0,0,.049f};
            var target=Pose.Mul(grip,Pose.Mul(hand,local));
            Check(!solver.Solve(p,grip,null,start,start,result),"old hand reused without data");
            Check(!solver.Solve(p,grip,points,start+1,start,result),"future timestamp");
            Check(!solver.Solve(p,grip,points,start-hold-1,start,result),"stale initial sample");
            Check(solver.Solve(p,grip,points,start,start,result) && Near(result,target),"wrong grip convention");
            var movedGrip=Pose.RotX(22,-.26f,1.23f,-.13f);
            var movedTarget=Pose.Mul(movedGrip,Pose.Mul(hand,local));
            Check(solver.Solve(p,movedGrip,null,start+1,start+1,result) && Near(result,movedTarget),
                "brief gap must follow live grip");
            var glitch=Points(Pose.RotX(-30,.012f,0,.022f));
            Check(solver.Solve(p,movedGrip,glitch,start-1,start+2,result) && Near(result,movedTarget),"out-of-order sample");
            Check(solver.Solve(p,movedGrip,new float[9],start+hold,start+hold,result) &&
                Near(result,movedTarget) && solver.LastGoodAt==start,"rejected data must not refresh age");
            Check(!solver.Solve(p,grip,points,start,start+hold+1,result),"expired sample repeated");
            Check(solver.Solve(p,grip,points,start+hold+2,start+hold+2,result) && Near(result,target),"reacquisition");
        }
        p.Marker="changed";
        Check(!solver.Solve(p,grip,null,start+hold+3,start+hold+3,result) && solver.LastGoodAt==-1,"profile boundary");
        Check(solver.Solve(p,grip,points,0,0,result),"time zero");
        p.Width=.05f;
        Check(!solver.Solve(p,grip,null,0,1,result),"width change");
        Check(solver.Solve(p,grip,points,2,2,result),"width rescale");
        Check(!solver.Solve(p,new float[12],points,3,3,result) && solver.LastGoodAt==-1,"invalid grip");
        Check(!solver.Solve(null,grip,points,4,4,result),"no profile");
        Check(solver.Solve(p,grip,points,5,5,result),"profile restored");
        solver.Reset();
        Check(!solver.Solve(p,grip,null,5,6,result) && solver.LastGoodAt==-1,"reset");
    }

    public static void Main()
    {
        Geometry();
        Timing();
        var solver=new WristTriad{LeadMs=10};
        var p=new WristProfile{Hand=1,Marker="test",Width=Width};
        var grip=Pose.RotX(0,0,0,0);
        var measured=new float[12];
        var expected=new float[12];
        long period=Stopwatch.Frequency/100;
        var first=Points(Pose.RotX(0,0,0,0));
        var second=Points(Pose.RotX(0,.001f,0,0));
        var third=Points(Pose.RotX(0,.002f,0,0));
        Check(solver.Solve(p,grip,first,0,0,measured) &&
            solver.Solve(p,grip,second,period,period,measured) &&
            new WristTriad().Solve(p,grip,third,period,period,expected) && Near(measured,expected),"10 ms leading motion");
        Check(solver.Predicted,"prediction reported");
        solver.LeadMs=0;
        Check(solver.Solve(p,grip,second,period,period,measured) && !solver.Predicted &&
            new WristTriad().Solve(p,grip,second,period,period,expected) && Near(measured,expected),"live bypass");
        solver.LeadMs=10;
        Check(solver.Solve(p,grip,second,period,period,measured) && solver.Predicted,"instant A/B without resetting history");
        Check(solver.Solve(p,grip,null,-1,period*4,measured) && !solver.Predicted &&
            new WristTriad().Solve(p,grip,second,period,period,expected) && Near(measured,expected),"stop predicting during a gap");
        solver.Reset();
        Check(solver.Solve(p,grip,second,0,0,measured) && Near(measured,expected),"never use history across reset");
        Console.WriteLine($"Wrist triad: {checks} checks passed (geometry and simulated receipt timestamps).");
    }
}
