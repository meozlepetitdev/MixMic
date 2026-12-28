using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MixMic;

internal static class StereoTests
{
    static readonly Random rng=new(722);
    static readonly StereoEye left=Camera(-.032f),right=Camera(.032f);
    static readonly WristProfile profile=WristProfile.Parse("MMW4_L_FFE8FFFDFFE10000000000007FFF101800DA00D900880530",1);
    static readonly float[] bias=Pose.Placement(new WristPlacement{Pitch=17,Yaw=-28,Roll=44,X=.021f,Y=.012f,Z=-.023f});
    const float scale=1.09f;
    static StereoEye Camera(float x)=>new StereoEye{Width=1200,Height=1200,
        Left=-.61f+x,Right=.59f+x,Top=-.56f,Bottom=.64f,EyeToHead=Pose.RotX(0,x,0,0)};
    static void Check(bool ok,string s){if(!ok)throw new Exception(s);}
    static float[] Glass(float pitch,float yaw,float roll,float distance)
    {
        var g=Pose.Placement(new WristPlacement{Pitch=pitch,Yaw=yaw,Roll=roll,X=.015f,Y=.01f});
        g[11]=-distance;
        return g;
    }
    static PointF[] Project(StereoEye e,float[] m,double noise)
    {
        var pixels=new PointF[4];
        for(int i=0;i<4;i++)
        {
            float w=profile.Width*scale;
            var p=Pose.Apply(m,(i==0 || i==3?-15:15)*w/43,(i<2?24:-24)*w/43,0);
            double u=(p[0]-e.EyeToHead[3])/-p[2],v=p[1]/p[2];
            pixels[i]=new PointF((float)((u-e.Left)*1000+noise*(2*rng.NextDouble()-1)),
                (float)((v-e.Top)*1000+noise*(2*rng.NextDouble()-1)));
        }
        return pixels;
    }
    static double Percentile(List<double> a,double pct)
    {
        a.Sort();return a[(int)Math.Ceiling(pct*a.Count)-1];
    }
    static float[] Raw(double deg)
    {
        var p=Pose.RotX(deg,0,0,0);
        return Pose.Mul(p,Pose.RotX(22,.025f,.058f,-.047f));
    }
    static float[] Correct(float[] raw)
    {
        var p=(float[])raw.Clone();
        StereoAlignment.ScaleArm(p,scale);
        return Pose.Mul(bias,p);
    }

    static void Main()
    {
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        Settings.Dir=Path.Combine(Path.GetTempPath(),"MixMic-stereo-"+Guid.NewGuid().ToString("N"));
        var widths=new List<double>();var angles=new List<double>();var mm=new List<double>();var times=new List<double>();
        var sw=new Stopwatch();
        int count=0;
        for(int f=0;f<3;f++)for(int x=-60;x<=60;x+=10)for(int y=-60;y<=60;y+=10)for(int z=-180;z<180;z+=30)
        {
            var g=Glass(x,y,z,.27f+.12f*f);
            if(g[10]<.4)continue;
            count++;
            var a=Project(left,g,.25);var b=Project(right,g,.25);
            sw.Restart();
            var hit=StereoGeometry.Fit(left,right,a,b);
            sw.Stop();
            if(hit==null)continue;
            mm.Add(1000*StereoAlignment.Distance(hit.Glass,g));
            angles.Add(StereoAlignment.Angle(hit.Glass,g));
            widths.Add(1000*Math.Abs(hit.Width-profile.Width*scale));
            times.Add(sw.Elapsed.TotalMilliseconds);
        }
        Console.WriteLine("Synthetic stereo, 64 mm IPD, 1000 px focal, 270/390/510 mm, ±0.25 px per coordinate");
        Console.WriteLine("Accepted {0}/{1}; centre mm median {2:F3} p95 {3:F3}; rotation deg p95 {4:F3}; width mm p95 {5:F3}; CPU fit ms p95 {6:F4}",
            mm.Count,count,Percentile(mm,.50),Percentile(mm,.95),Percentile(angles,.95),Percentile(widths,.95),Percentile(times,.95));
        Check(mm.Count>.94*count && Percentile(mm,.95)<2 && Percentile(angles,.95)<2,"noisy sweep");
        var glass=Glass(20,30,10,.4f);
        var l=Project(left,glass,0);var r=Project(right,glass,0);
        Check(StereoGeometry.Fit(left,right,r,l)==null,"swapped eyes");
        Check(StereoGeometry.Fit(left,right,l,null)==null,"missing eye");
        r[0].Y+=40;
        Check(StereoGeometry.Fit(left,right,l,r)==null,"outlier");
        var session=new StereoAlignment();
        var output=new float[12];
        var calibrated=new WristStereo();calibrated.Bind(profile);
        int accepted=0;
        mm.Clear();angles.Clear();
        for(int k=0;k<100;k++)
        {
            session.Clear();WristPlacement solution=null;
            for(int i=-2;i<=2;i++)
            {
                var raw=Raw(i*9);
                var actual=Glass(i*12,-i*9,13,.35f);
                var grip=Pose.Mul(actual,Pose.Inverse(Correct(raw)));
                var hit=StereoGeometry.Fit(left,right,Project(left,actual,.25),Project(right,actual,.25));
                var code=session.Add(hit,grip,raw,profile.Width,out solution,out _);
                if(i==-2)Check(session.Add(hit,grip,raw,profile.Width,out _,out _)==StereoAlignment.Result.Same,"duplicate");
                if(code==StereoAlignment.Result.Unstable)break;
            }
            if(solution==null)continue;
            accepted++;
            calibrated.Preview(solution,0);
            for(int i=-75;i<=75;i+=5)
            {
                float[] grip=Glass(-i,i/2,80,.36f),raw=Raw(i);
                calibrated.Apply(grip,Pose.Mul(grip,raw),output);
                var truth=Pose.Mul(grip,Correct(raw));
                mm.Add(1000*StereoAlignment.Distance(output,truth));
                angles.Add(StereoAlignment.Angle(output,truth));
            }
        }
        Console.WriteLine("Five-pose fits {0}/100, independent flexion ±75 deg, n={1}; p95 centre {2:F3} mm, p95 rotation {3:F3} deg",
            accepted,mm.Count,Percentile(mm,.95),Percentile(angles,.95));
        Check(accepted>=95 && Percentile(mm,.95)<2,"session");
        var identity=Pose.RotX(0,0,0,0);
        var dial=Raw(0);
        const int steps=200000;
        sw.Restart();
        for(int i=0;i<steps;i++)calibrated.Apply(identity,dial,output);
        sw.Stop();
        Console.WriteLine("Steady state CPU correction {0:F4} microseconds per frame",sw.Elapsed.TotalMilliseconds*1000/steps);
        calibrated.Preview(Pose.FromMatrix(bias,scale),0);
        foreach(int latency in new[]{0,11,22,44})
        {
            mm.Clear();
            for(int i=0;i<3000;i++)
            {
                double Deg(double ms)=>30*Math.Sin(ms*.002*Math.PI);
                calibrated.Apply(identity,Raw(Deg(i-latency)),output);
                mm.Add(1000*StereoAlignment.Distance(output,Correct(Raw(Deg(i)))));
            }
            Console.WriteLine("Simulated contact delay {0} ms, 30 deg at 1 Hz, no prediction, centre p95 {1:F3} mm",
                latency,Percentile(mm,.95));
        }
        Check(Percentile(mm,.95)>5,"delay sensitivity");
        Network();
        Motion();
        Persistence();
        Console.WriteLine("Stereo tests passed");
    }
    static void Motion()
    {
        var hybrid=new WristHybrid();
        var rest=Pose.RotX(0,0,0,0);
        var movingPose=Pose.RotX(18,.018f,0,0);
        long clock=Stopwatch.Frequency;
        for(int i=0;i<2000;i++)
        {
            double before=hybrid.Delay;
            clock+=Stopwatch.Frequency/90;
            if(i%24==0)hybrid.Vote(i%120==0?40:i<1000?22:6,clock);
            hybrid.Adapt(movingPose,rest,1.0/90);
            Check(Math.Abs(before-hybrid.Delay)<.09,"bounded hybrid step");
            if(i==999)Check(Math.Abs(hybrid.Delay-22)<.2,"auto delay despite outliers");
        }
        Check(Math.Abs(hybrid.Delay-6)<.2 && hybrid.Level==1,"auto follows timing change");
        for(int i=0;i<100;i++)hybrid.Adapt(rest,rest,1.0/90);
        Check(hybrid.Level==3,"strong smoothing at rest");
        Console.WriteLine("Hybrid follows 22 -> 6 ms with 20% outliers; step below 0.09 ms at 90 Hz");
        var m=new WristMotion();
        foreach(int hz in new[]{60,90,120,144})
        {
            double raw=0,filtered=0,rawAngle=0,filteredAngle=0,moving=0,original=0;
            long stamp=0;
            m.Reset();
            for(int i=0;i<2000;i++)
            {
                stamp+=(long)((.8+.4*rng.NextDouble())*Stopwatch.Frequency/hz);
                var p=Pose.RotX((rng.NextDouble()-.5)*.8,(float)(rng.NextDouble()-.5)*.0015f,0,0);
                raw+=p[3]*p[3];rawAngle+=p[6]*p[6];
                m.Apply(p,stamp,10,2);
                Check(Pose.IsRigid(p),"jitter rigidity");
                filtered+=p[3]*p[3];filteredAngle+=p[6]*p[6];
            }
            Check(filtered<raw*.6 && filteredAngle<rawAngle*.6,"rest smoothing");
            m.Reset();
            for(int i=0;i<2000;i++)
            {
                stamp+=(long)((.8+.4*rng.NextDouble())*Stopwatch.Frequency/hz);
                double t=stamp/(double)Stopwatch.Frequency;
                float X(double sec)=>(float)(.085*Math.Sin(sec*6.28));
                var p=Pose.RotX(180+360*X(t),X(t),0,0);
                float target=X(t-.010);
                original+=Math.Pow(p[3]-target,2);
                m.Apply(p,stamp,10,2);
                Check(Pose.IsRigid(p) && Math.Abs(p[3])<=.08501,"reversals");
                moving+=Math.Pow(p[3]-target,2);
            }
            Check(moving<original*.3,"phase alignment");
            Console.WriteLine("{0} Hz: rest jitter RMS reduction {1:P1}, angular {2:P1}; 10 ms synthetic lead RMS {3:F2} -> {4:F2} mm",
                hz,1-Math.Sqrt(filtered/raw),1-Math.Sqrt(filteredAngle/rawAngle),1000*Math.Sqrt(original/2000),1000*Math.Sqrt(moving/2000));
            var jump=Pose.RotX(60,.1f,0,0);
            m.Apply(jump,stamp+Stopwatch.Frequency,40,3);
            Check(jump[3]==.1f,"no replay on reconnect");
        }
    }

    static void Network()
    {
        using var receiver=new UdpClient(new IPEndPoint(IPAddress.Loopback,0));
        receiver.Client.ReceiveTimeout=1000;
        var ep=(IPEndPoint)receiver.Client.LocalEndPoint;
        using var client=new WristOsc(ep.Port);
        foreach(bool on in new[]{true,false})
        {
            Check(client.Markers(on),"OSC send");
            var data=receiver.Receive(ref ep);
            Check(data.Length==36 && Encoding.ASCII.GetString(data)=="/avatar/parameters/MMW_Stereo\0\0\0,"+(on?"T":"F")+"\0\0","OSC framing");
        }
    }
    static void Persistence()
    {
        using var engine=new Engine("Spotify","Steam Streaming Microphone");
        var vr=new Vr();
        Settings.PoseLeadHundredths=1111;
        vr.Dev.SyncMode(true);
        vr.Dev.Set(14);vr.Dev.Smooth(3);vr.Dev.Save(engine);
        Settings.Load(engine);
        Check(Settings.WristDelay100==1400 && Settings.WristSmoothing==3 && Settings.PoseLeadHundredths==1111,"independent motion settings");
        vr.Dev.SyncMode(false);
        Check(vr.Dev.Lead==11.11,"legacy lead preserved");
        var s=vr.Stereo;
        Settings.Wrist=1;Settings.AvatarOsc=true;Settings.FreeWrist=false;
        vr.StartStereo();
        Check(!s.Active && !vr.StereoAvailable,"no OSC watch, no capture");
        Settings.SelectModel(1,"Stereo test device");
        var old=Settings.AutoTrim(profile.Marker);old.X=-.0388f;old.Scale=1.5f;
        s.Bind(profile);
        s.Active=true;s.Preview(Pose.FromMatrix(bias,scale),.1);
        vr.CancelStereo();Check(!s.Active && !s.Saved,"cancel");
        s.Active=true;s.Preview(Pose.FromMatrix(bias,scale),.1);
        vr.AcceptStereo(engine);
        Check(!s.Saved && s.Ready,"cannot validate preview after OSC loss");
        s.Commit(false,engine);
        vr.SetFreeWrist(true);Settings.Save(engine);
        Settings.FreeWrist=false;Settings.Load(engine);s.Bind(profile);
        Check(Settings.FreeWrist && s.Saved && Math.Abs(s.Scale-scale)<1e-5,"saved across mode change");
        Check(Settings.AutoTrim(profile.Marker).Matches(old),"manual trim preserved");
        Settings.SelectModel(1,"Other device");s.Bind(profile);
        Check(!s.Saved,"no cross-model leak");
        Settings.SelectModel(1,"Stereo test device");s.Bind(profile);
        vr.ForgetStereo(engine);s.Bind(profile);Check(!s.Saved,"forget");
        vr.SetFreeWrist(false);Check(!Settings.FreeWrist && Settings.AvatarOsc,"enable OSC on switch");
    }
}
