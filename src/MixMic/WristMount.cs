using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace MixMic;

// The OSC triangle is relative to the avatar hand. A constant error in the
// controller -> hand mapping must rotate BEFORE that triangle, not after it.
// Let G be the grip, R the nominal dial relative to G and T the fitted dial.
// Store B = inverse(G) T inverse(R), and render G B R on every new sample.
internal sealed class WristMount
{
    readonly float[] invGrip=new float[12],rawInGrip=new float[12],scratch=new float[12],
        invRaw=new float[12],pointerOrigin=new float[12],pointerSmooth=new float[12],
        startWorld=new float[12],goal=new float[12],current=new float[12],unadjusted=new float[12];
    float[] bias,seed;
    string key;
    float scale=1,initialScale=1;
    bool ready,dirty,scaling;
    long last;
    uint source=uint.MaxValue;
    internal bool Dragging {get;private set;}
    internal bool Dirty=>dirty;
    internal bool HasSeed=>seed!=null;
    internal bool FromPhoto=>bias==null && HasSeed;
    internal float Scale=>scale;
    internal bool Calibrated=>bias!=null && !dirty && Settings.Mount(key)?.Matches(WristPlacement.Neutral)==false;

    internal void Bind(WristProfile profile,WristPlacement trim,string file=null)
    {
        key=profile?.ContactPose==true?Settings.MountKey(profile.Marker):null;
        seed=null;
        if(key!=null && trim?.Matches(WristPlacement.Neutral)==true)
        {
            // Local, user-specific starting estimate. No camera access or network.
            try
            {
                file??=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"wrist-seed.txt");
                if(File.Exists(file) && new FileInfo(file).Length<=1024)
                {
                    var lines=File.ReadAllLines(file);
                    if(lines.Length==3 && lines[0]==profile.Marker && lines[1]==Settings.Model(profile.Hand))
                    {
                        var v=lines[2].Split(' ');
                        var a=new float[6];
                        bool ok=v.Length==6;
                        for(int i=0;ok && i<6;i++)ok=float.TryParse(v[i],NumberStyles.Float,CultureInfo.InvariantCulture,out a[i])
                            && Math.Abs(a[i])<=(i<3?100:90);
                        if(ok)seed=Pose.Placement(new WristPlacement{X=a[0]/1000,Y=a[1]/1000,Z=a[2]/1000,
                            Pitch=a[3],Yaw=a[4],Roll=a[5]});
                    }
                }
            }
            catch(Exception e) when(e is IOException || e is UnauthorizedAccessException){}
        }
        Cancel();
    }

    internal void Cancel()
    {
        Interrupt();
        var p=key==null?null:Settings.Mount(key);
        bias=p==null?null:Pose.Placement(p);
        scale=p?.Scale??1;
        dirty=false;
    }

    internal void Reset(bool photo)
    {
        Interrupt();
        bias=photo && HasSeed?null:Pose.Placement(WristPlacement.Neutral);
        scale=1;dirty=true;
    }

    internal bool Save(Engine engine)
    {
        if(!dirty || Dragging || key==null)return false;
        var p=bias==null?null:Pose.FromMatrix(bias,scale);
        if(bias!=null && p==null)return false;
        Settings.SetMount(key,p);
        Settings.Save(engine);
        dirty=false;
        return true;
    }

    internal void Apply(float[] grip,float[] raw,float[] output)
    {
        Pose.Inverse(grip,invGrip);
        Pose.Mul(invGrip,raw,rawInGrip);
        Array.Copy(raw,unadjusted,12);
        if(bias!=null)
        {
            Pose.Mul(grip,bias,scratch);
            Pose.Mul(scratch,rawInGrip,output);
        }
        else if(seed!=null)Pose.Mul(raw,seed,output);
        else Array.Copy(raw,output,12);
        Array.Copy(output,current,12);
    }

    private float[] FitCurrent(float[] desired)
    {
        Pose.Mul(invGrip,desired,scratch);
        Pose.Inverse(rawInGrip,invRaw);
        var fit=Pose.Mul(scratch,invRaw);
        return Pose.FromMatrix(fit,scale)==null?null:fit;
    }

    private float[] prior;
    private float oldScale;
    private bool oldDirty;
    internal void Interrupt()
    {
        if(Dragging){bias=prior;scale=oldScale;dirty=oldDirty;}
        Dragging=ready=false;source=uint.MaxValue;
    }

    // Only armed in the transparent target. Capture a fresh squeeze anywhere
    // so even an overlay far off the glass can be recovered.
    internal bool Grip(uint device,float[] pointer,bool valid,WristControllerState state,long now)
    {
        if(!valid || !Pose.IsRigid(pointer) || !Pose.IsRigid(current) || key==null)
        {Interrupt();return false;}
        if(device!=source){Interrupt();source=device;}
        bool trigger=(state.Buttons&(1UL<<33))!=0 || state.Trigger>.7f;
        if(!state.Squeezed(Dragging))
        {
            bool consumed=Dragging;
            Dragging=false;ready=!trigger;
            return consumed;
        }
        if(!Dragging)
        {
            if(!ready || trigger)return false;
            prior=bias;oldScale=scale;oldDirty=dirty;
            Dragging=true;ready=false;scaling=false;
            Array.Copy(current,startWorld,12);
            Array.Copy(pointer,pointerOrigin,12);Array.Copy(pointer,pointerSmooth,12);
            last=now;
            return true;
        }
        if(trigger!=scaling)
        {
            scaling=trigger;initialScale=scale;
            Array.Copy(current,startWorld,12);
            Array.Copy(pointer,pointerOrigin,12);Array.Copy(pointer,pointerSmooth,12);
            last=now;return true;
        }
        Pose.SmoothGrip(pointerSmooth,pointer,(now-last)/(double)Stopwatch.Frequency);last=now;
        if(scaling)
        {
            float travel=0;
            for(int i=0;i<12;i+=4)travel+=(pointerOrigin[i+3]-pointerSmooth[i+3])*pointerOrigin[i+2];
            if(bias==null)bias=FitCurrent(current);
            if(bias!=null){scale=Math.Max(.75f,Math.Min(1.5f,initialScale+3*travel));dirty=true;}
            return true;
        }
        Pose.Inverse(pointerOrigin,invRaw);
        Pose.Mul(pointerSmooth,invRaw,scratch);
        Pose.Mul(scratch,startWorld,goal);
        float dist=0;
        for(int i=3;i<12;i+=4)
        {
            goal[i]=startWorld[i]+pointerSmooth[i]-pointerOrigin[i];
            float delta=goal[i]-unadjusted[i];dist+=delta*delta;
        }
        if(dist>.14f*.14f)return true;
        var fit=FitCurrent(goal);
        if(fit!=null){bias=fit;dirty=true;}
        return true;
    }
}
