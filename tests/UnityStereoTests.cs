using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;

namespace MixMic;

// Unity's AutoIntegration.Prototype renders the generated HUD mesh and actual
// shader. Ground truth comes from its transform, independent of the fit.
internal static class UnityStereoTests
{
    static StereoEye Read(BinaryReader reader,float x)
    {
        float tangent=(float)Math.Tan(Math.PI/6);
        var plane=reader.ReadBytes(640*640*4);
        if(plane.Length!=640*640*4)throw new EndOfStreamException();
        return new StereoEye {Width=640,Height=640,Rgba=plane,EyeToHead=Pose.RotX(0,x,0,0),
            Left=-tangent,Right=tangent,Top=-tangent,Bottom=tangent};
    }

    static void Main(string[] args)
    {
        using var stream=new GZipStream(File.OpenRead(args[0]),CompressionMode.Decompress);
        using var data=new BinaryReader(stream);
        var detector=new StereoGeometry();
        var alignment=new StereoAlignment();
        var bias=Pose.Placement(new WristPlacement{X=.018f,Y=-.010f,Z=.024f,Pitch=13,Yaw=9,Roll=-28});
        var withheld=new (float[] grip,float[] raw,float[] truth)[2];
        WristPlacement saved=null;
        double worstDistance=0,worstAngle=0,worstWidth=0;
        var times=new double[35];
        int n=0,locks=0;
        for(int tilt=-45;tilt<=45;tilt+=15)
        {
            float[] transform=new float[12];
            for(int i=0;i<12;i++)transform[i]=data.ReadSingle();
            var left=Read(data,-.032f);
            var right=Read(data,.032f);
            var path=new float[21][];
            for(int j=0;j<21;j++)
            {
                path[j]=(float[])transform.Clone();
                path[j][3]+=(j-8)*.00075f;
                path[j][7]+=(j-8)*.00036f;
            }
            int measured=WristRim.Estimate(left,right,path,.043f);
            Console.WriteLine($"Rim tilt {tilt} expected 16 ms, measured {measured} ms");
            if(measured>=0 && Math.Abs(measured-16)>4)throw new Exception("False rim lock");
            if(measured>=0)locks++;
            var blank=new StereoEye{Rgba=new byte[640*640*4],Width=640,Height=640,
                Left=right.Left,Right=right.Right,Top=right.Top,Bottom=right.Bottom,EyeToHead=right.EyeToHead};
            if(WristRim.Estimate(left,blank,path,.043f)>=0)throw new Exception("One eye masked");
            for(int j=0;j<21;j++)path[j]=transform;
            if(WristRim.Estimate(left,right,path,.043f)>=0)throw new Exception("Stationary false lock");
            var hit=detector.Measure(left,right);
            if(hit==null)throw new Exception("Glass not detected for tilt "+tilt);
            var distance=1000*StereoAlignment.Distance(transform,hit.Glass);
            var angle=StereoAlignment.Angle(transform,hit.Glass);
            var width=Math.Abs(43-1000*hit.Width);
            worstDistance=Math.Max(distance,worstDistance);
            worstAngle=Math.Max(angle,worstAngle);
            worstWidth=Math.Max(width,worstWidth);
            Console.WriteLine($"{tilt,3} deg: center {distance:F3} mm, tilt {angle:F3} deg, width error {width:F3} mm, reprojection {hit.Rms:F3} px");
            // Simulate grip-to-forearm variation and a fixed controller bias.
            // Only the central five poses contribute to the fitted profile.
            const float scale=.84f;
            var raw=Pose.RotX(tilt*.3f,.03f+tilt*.0001f,.025f,.105f);
            var lever=(float[])raw.Clone();
            foreach(int k in new[]{3,7,11})lever[k]*=scale;
            var grip=Pose.Mul(transform,Pose.Inverse(Pose.Mul(bias,lever)));
            if(Math.Abs(tilt)==45)withheld[tilt<0?0:1]=(grip,raw,transform);
            else
            {
                var result=alignment.Add(hit,grip,raw,.043f/scale,out var fit,out _);
                if(result==StereoAlignment.Result.Complete)saved=fit;
                else if(result!=StereoAlignment.Result.Collected)throw new Exception("Profile rejected at "+tilt);
            }
            for(int i=0;i<5;i++)
            {
                var start=Stopwatch.GetTimestamp();
                hit=detector.Measure(left,right);
                times[n++]=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;
                if(hit==null)throw new Exception("Unstable detection");
            }
        }
        if(stream.ReadByte()!=-1)throw new Exception("Unknown render fixture format");
        if(locks<6)throw new Exception("Insufficient rim detections");
        if(saved==null)throw new Exception("Incomplete calibration");
        foreach(var sample in withheld)
        {
            StereoAlignment.ScaleArm(sample.raw,saved.Scale);
            var prediction=Pose.Mul(sample.grip,Pose.Mul(Pose.Placement(saved),sample.raw));
            double mm=1000*StereoAlignment.Distance(prediction,sample.truth);
            double degrees=StereoAlignment.Angle(prediction,sample.truth);
            Console.WriteLine($"Held-out pose, simulated grip/contact data: center {mm:F3} mm, angle {degrees:F3} deg");
            if(!(mm<1 && degrees<1))throw new Exception("Holdout calibration error");
        }
        Array.Sort(times);
        Console.WriteLine($"Worst center {worstDistance:F3} mm, angle {worstAngle:F3} deg, width error {worstWidth:F3} mm.");
        Console.WriteLine($"CPU detector only, 35 warm pairs 640x640: median {times[17]:F2} ms, p95 {times[33]:F2} ms.");
        if(!(worstDistance<1 && worstAngle<1 && worstWidth<.5))throw new Exception("Synthetic error limit exceeded");
    }
}
