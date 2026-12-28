using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;

namespace MixMic;

internal static class WristCalibrationTests
{
    static int checks;
    static void Check(bool ok,string reason)
    {
        if(!ok)throw new Exception(reason);
        checks++;
    }

    static void Main()
    {
        Settings.Dir=Path.Combine(Path.GetTempPath(),"MixMic-dev-"+Guid.NewGuid().ToString("N"));
        Settings.Wrist=1;
        Settings.AvatarOsc=true;
        Settings.ReduceMotion=true;
        Settings.SmartGlance=false;
        L.Set("fr");
        using var engine=new Engine("Spotify","Steam Streaming Microphone");
        using var media=new Media();
        using var perf=new Perf();
        var vr=new Vr();
        var dev=vr.Dev;
        using var panel=new Panel(engine,vr,media,perf);
        using var face=new WristView(engine,media){Calibration=dev};
        string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Prototype-A");
        Directory.CreateDirectory(dir);
        string At(string name)=>Path.Combine(dir,name+".png");
        void Tap(int x,int y,string key)
        {
            face.CursorPoint=new Point(x,y);
            string id=face.At(new PointF(x,y));
            Check(id==key,key+" hit "+id);
            face.Click(id);face.CursorPoint=null;
        }
        Check(dev.Lead==0,"default");
        dev.Set(30);Check(dev.Effective==25,"upper bound");
        dev.Set(-10);dev.Set(double.NaN);Check(dev.Effective==0,"lower bound");
        dev.ToggleRecord();Check(!dev.Recording,"no profile");
        long f=Stopwatch.Frequency,now=Stopwatch.GetTimestamp();
        dev.Tick(3,now);
        dev.Set(11.11);
        float[] p={.02f,.01f,.03f,.06f,.01f,.03f,.02f,.05f,.03f};
        for(int i=0;i<=100;i++)
        {
            long tick=now-f+i*f/100;
            dev.Observe(p,9*i,tick-f/500,tick-f/500,tick,tick+f/100000,true,true);
        }
        Check(dev.PacketsHz==900 && dev.PosesHz==100 && dev.ValidPercent==100 && !dev.Held,"independent rates");
        Check(dev.AgeMs>=2 && dev.AgeMs<2.1 && dev.SolveMs<.011,"local timing");
        face.PreviewScreen("volume");
        face.Render();
        Tap(245,63,"dev-open");
        Check(face.Calibrating,"wrist entry");
        face.Render();
        face.Image.Save(At("dev-watch"));
        float volume=engine.Volume;
        Tap(208,245,"dev-slide");
        Check(face.Sliding && dev.Lead==12.5,"drag start");
        face.Slide(420);Check(dev.Lead==25,"drag upper");
        face.Slide(1);face.EndSlide();
        Check(dev.Lead==0 && !face.Sliding && volume==engine.Volume,"no audio effect");
        dev.Set(11.11);
        Tap(206,322,"dev-ab");Check(dev.Effective==0 && dev.Lead==11.11,"bypass");
        Tap(206,322,"dev-ab");Check(dev.Effective==11.11,"restore");
        Tap(63,321,"dev-minus");Check(dev.Lead==10.61,"minus");
        Tap(346,321,"dev-plus");Check(dev.Lead==11.11,"plus");
        Tap(89,499,"dev-target");face.Render();face.Image.Save(At("dev-target"));
        Tap(205,514,"dev-ab");Check(dev.Effective==0 && dev.Target,"target comparison");
        Tap(205,514,"dev-ab");Tap(200,330,"dev-target");
        Tap(203,580,"dev-save");
        Check(File.Exists(Path.Combine(Settings.Dir,"settings.txt")),"settings saved");
        Settings.PoseLeadHundredths=0;Settings.Load(engine);
        Check(new WristCalibration().Lead==11.11,"persistence");
        Check(new WristCalibration(5).Lead==5,"CLI takes precedence");
        Settings.ReduceMotion=true;
        Tap(300,505,"dev-log");
        dev.Observe(p,901,now,now,now,now+1,true,true);
        dev.Observe(p,901,now,now,now+2,now+3,true,false);
        Check(dev.Held && !dev.Predicted,"held");
        dev.Observe(p,901,-1,now,now+f,now+f+1,false,false);
        Check(!dev.Solved,"fallback");
        Tap(300,505,"dev-log");dev.Flush();
        string[] lines=File.ReadAllLines(Path.Combine(WristCalibration.Folder,dev.Export));
        Check(lines.Length==4 && lines[3].EndsWith(",,,,,,,,,"),"csv data");
        Check(lines[1].Split(',').Length==17 && lines[1].Contains(",11.11,"),"csv invariant units");
        dev.ToggleRecord();dev.Observe(p,902,now,now,now,now+1,true,false);
        dev.Tick(3,now+61*f);dev.Flush();
        Check(!dev.Recording && dev.Export.EndsWith(".csv"),"automatic stop");
        Tap(350,62,"dev-close");Check(!face.Calibrating && face.Render(),"ordinary view restored");
        panel.PreviewAppearance(true);panel.Update();
        void Press(int x,int y){panel.Pointer(new Point(x,y),true);panel.Up();panel.Update();}
        Press(1100,144);
        dev.Observe(p,903,now,now,now,now+1,true,false);
        dev.PosesHz=81;dev.PacketsHz=530;dev.SolveMs=.009;dev.Export=null;
        panel.Redraw();panel.Update();
        panel.Image.Save(At("dev-panel"));
        Press(210,421);Check(dev.Lead==8.33,"desktop preset");
        Press(1030,151);Check(face.Calibrating && dev.Lead==8.33,"PC shares wrist state");
        dev.SyncMode(true);
        dev.Auto(true);
        panel.Redraw();panel.Update();panel.Image.Save(At("hybrid-panel"));
        face.Render();face.Image.Save(At("hybrid-watch"));
        Tap(90,500,"dev-mode");Check(!dev.Automatic,"manual mode");
        panel.Redraw();panel.Update();panel.Image.Save(At("motion-panel"));
        face.Render();face.Image.Save(At("motion-watch"));
        Tap(206,410,"dev-smooth");Check(dev.Smoothing==3 && dev.Unsaved,"wrist smoothing");
        Press(250,566);Check(dev.Smoothing==0,"PC smoothing off");
        Press(420,420);Check(dev.Lead==15,"stereo delay preset");
        Tap(350,320,"dev-plus");Check(dev.Lead==15.5,"fine delay");
        dev.Restore();Check(dev.Lead==10 && dev.Smoothing==2,"restore delay");
        dev.SyncMode(false);
        dev.NoTracking();
        dev.Observe(p,904,now,now,now,now+1,true,false);
        dev.Observe(p,905,now+1,now,now+2,now+3,true,false);
        dev.Observe(p,905,now+1,now,now+4,now+5,true,false);
        dev.Observe(p,906,now+f,now+f,now+f,now+f+1,true,false);
        Check(dev.ValidPercent==50,"rejected changed pose counted once");
        dev.Tick(0,now+2*f);Check(!face.Calibrating,"lost profile");
        Spatial(engine,face,dev,dir);
        Console.WriteLine(checks+" calibration checks passed.");
    }

    static void Spatial(Engine engine,WristView face,WristCalibration dev,string dir)
    {
        const string marker="MMW4_L_FFE8FFFDFFE10000000000007FFF101800DA00D900880530";
        const string model="Oculus Quest2 (Left Controller)";
        var profile=WristProfile.Parse(marker,1);
        var mount=dev.Mount;
        var seed=Path.Combine(Settings.Dir,"seed.txt");
        File.WriteAllLines(seed,new[]{marker,model,"-47.05 -19.51 -35.02 -0.16 -15.59 44.79"});
        Settings.SelectModel(1,"other");
        mount.Bind(profile,WristPlacement.Neutral,seed);
        Check(!mount.HasSeed,"no cross-controller seed");
        Settings.SelectModel(1,model);
        mount.Bind(profile,WristPlacement.Neutral,seed);
        Check(mount.FromPhoto,"matching seed");
        long start=Stopwatch.GetTimestamp(),step=Stopwatch.Frequency;
        var grip=Pose.RotX(18,.3f,1,.1f);
        var raw=Pose.Mul(grip,Pose.RotX(25,.03f,.05f,.04f));
        var output=new float[12];
        mount.Apply(grip,raw,output);
        bool Near(float[] a,float[] b)
        {
            for(int i=0;i<12;i++)if(Math.Abs(a[i]-b[i])>.00002)return false;
            return true;
        }
        Check(!Near(output,raw),"seed active");
        dev.Tick(3,start);dev.Show(true);dev.Target=true;
        dev.Solved=true;dev.Tracked=true;face.Render();
        face.Image.Save(Path.Combine(dir,"dev-target-3d.png"));
        mount.Reset(false);mount.Apply(grip,raw,output);
        Check(Near(output,raw),"raw mode");
        mount.Cancel();Check(mount.FromPhoto,"cancel raw");
        mount.Reset(false);mount.Apply(grip,raw,output);
        var ptr=Pose.RotX(0,.1f,1,.2f);
        var end=Pose.RotX(27,.12f,1.03f,.195f);
        var down=new WristControllerState{GripPressure=.91f};
        Check(!mount.Grip(2,ptr,true,down,start),"held entry");
        mount.Grip(2,ptr,true,default,start);
        Check(mount.Grip(2,ptr,true,down,start),"grip anywhere");
        mount.Grip(2,end,true,down,start+step);
        mount.Apply(grip,raw,output);
        var expected=Pose.RotX(70,raw[3]+.02f,raw[7]+.03f,raw[11]-.005f);
        Check(Near(output,expected),"moved and rotated about glass");
        Check(face.Render(),"immediate transparent target");
        face.Image.Save(Path.Combine(dir,"dev-grab.png"));
        Check(face.Image.GetPixel(102,80).A<40,"controls hidden during alignment");
        mount.Grip(2,end,true,default,start+step);
        Check(face.Render() && face.At(new PointF(300,78))=="dev-save-mount","save on release");
        Check(mount.Save(engine),"save spatial");
        Settings.Load(engine);
        mount.Bind(profile,WristPlacement.Neutral,seed);
        Check(!mount.FromPhoto && mount.Calibrated,"manual fit overrides seed");
        var b=Pose.Mul(Pose.Mul(Pose.Inverse(grip),expected),Pose.Inverse(Pose.Mul(Pose.Inverse(grip),raw)));
        for(int i=-160;i<=160;i+=5)
        {
            var g=Pose.Placement(new WristPlacement{Yaw=i,Roll=30,Pitch=i/2f,Y=0,Z=.03f});
            var handToGlass=Pose.Placement(new WristPlacement{Pitch=15,Roll=i,Yaw=i/2f,X=.02f,Y=.04f,Z=.05f});
            mount.Apply(g,Pose.Mul(g,handToGlass),output);
            Check(Near(output,Pose.Mul(Pose.Mul(g,b),handToGlass)),"hand frame before flexion");
        }
        mount.Grip(2,ptr,true,default,start);
        mount.Grip(2,ptr,true,down,start);
        mount.Grip(2,end,true,down,start+step);
        mount.Interrupt();
        Check(!mount.Dirty && !mount.Dragging,"rollback on lost controller");
        mount.Apply(grip,raw,output);
        Check(Near(output,expected),"previous fit preserved");
        mount.Grip(2,ptr,true,default,start);
        mount.Grip(2,ptr,true,down,start);
        down.Trigger=1;
        mount.Grip(2,ptr,true,down,start+step);
        mount.Grip(2,Pose.RotX(0,.1f,1,.15f),true,down,start+2*step);
        Check(Math.Abs(mount.Scale-1.15f)<.0001,"trigger scale");
        mount.Interrupt();
        Check(mount.Scale==1 && !mount.Dirty,"scale rollback");
        mount.Reset(true);Check(mount.Save(engine) && mount.FromPhoto,"return to photo");
        mount.Bind(null,null);Check(!mount.HasSeed,"contact profile removed");
    }
}
