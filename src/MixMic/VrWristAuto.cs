using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MixMic;

internal partial class Vr
{
    private readonly WristDiscovery discovery=new();
    private readonly WristAuto arm=new();
    private readonly WristTriad triad=new();
    private readonly WristMotion motion=new();
    private readonly float[] hybridSample=new float[12];
    internal readonly WristCalibration Dev=new(RequestedLead());
    private static double? RequestedLead()
    {
        foreach(string arg in Environment.GetCommandLineArgs())
            if(arg.StartsWith("--pose-lead-ms=",StringComparison.Ordinal) &&
                double.TryParse(arg.Substring(15),System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,out double value) && value>=0 && value<=25)
                return value;
        return null;
    }
    private readonly float[] contactPoints=new float[9];
    private WristContacts contactSource;
    private float[] contactSeed;
    internal bool UsingContacts { get; private set; }
    internal bool PrototypeA=>profile?.ContactPose==true;
    internal int ContactState=>!PrototypeA ? 0 : contactSource?.Listening!=true ? 1 : UsingContacts ? 3 : 2;
    private WristProfile profile;
    private uint gripDevice=uint.MaxValue;
    private long solvedAt;
    private readonly float[] gripInDevice=new float[12],gripWorld=new float[12],
        autoWorld=new float[12],autoLocal=new float[12],deviceInverse=new float[12];
    internal int AutoHand=>profile?.Hand??0;
    internal float AutoWidth=>profile?.Width??WristView.WidthMeters;
    internal WristPlacement AutoTrim { get; private set; }
    private string autoModel;
    private readonly WristTrim trim=new();
    private readonly float[] adjustedWorld=new float[12];
    private readonly float[] mountedWorld=new float[12];
    private WristCase housing;
    private void SetIntegratedCase(bool active)
    {
        if((housing!=null)==active)return;
        housing?.Dispose();
        housing=active?new WristCase():null;
        // The GL/D3D texture dimensions change only at the profile boundary.
        wristGpu?.Dispose();
        wristGpu=null;
        wristScale=float.NaN;
        wristFramePending=true;
    }

    private void SelectProfile(WristProfile next,WristView v)
    {
        string model=next==null?null:Settings.Model(next.Hand);
        if(ReferenceEquals(next,profile) && model==autoModel)return;
        if(Stereo.Active)CancelStereo();
        triad.Reset();
        Dev.ResetSource();
        UsingContacts=false;
        contactSource?.Dispose();
        contactSeed=null;
        contactSource=next?.ContactPose==true ? new WristContacts():null;
        if(profile?.Marker!=next?.Marker || model!=autoModel)
        {
            autoModel=model;
            AutoTrim=next==null?null:Settings.AutoTrim(next.Marker);
            v?.BindAuto(next?.Hand??0,AutoTrim);
            arm.Reset();
            solvedAt=0;
            gripDevice=uint.MaxValue;
            appliedPlacement=null;
            wristDevice=uint.MaxValue;
            presence.Reset();
            directPointer.Reset();
            view?.EndSlide();
            view?.ResetGrab(true);
        }
        profile=next;
        Dev.Mount.Bind(profile,AutoTrim);
        Stereo.Bind(profile);
        Dev.Hybrid.Reset();
        motion.Reset();
        Dev.SyncMode(Stereo.Saved);
    }

    private unsafe bool ResolveGrip(uint device)
    {
        if(componentState==null)return false;
        string model=DeviceString(device,1003);
        if(string.IsNullOrEmpty(model))return false;
        getControllerState(device,out WristControllerState state,64);
        float* result=stackalloc float[25];
        byte mode=0;
        if(!componentState(model,"handgrip",ref state,ref mode,(IntPtr)result) &&
           !componentState(model,"grip",ref state,ref mode,(IntPtr)result))return false;
        Marshal.Copy((IntPtr)(result+12),gripInDevice,0,12);
        return Pose.IsRigid(gripInDevice);
    }

    private bool ApplyAuto(uint device,float[] head,float[] controller,long now,WristPlacement correction)
    {
        if(controller==null || head==null)
        {
            Dev.Hybrid.Close();
            Dev.NoTracking();
            UsingContacts=false;
            triad.Reset();
            solvedAt=0;
            gripDevice=uint.MaxValue;
            return false;
        }
        if(gripDevice!=device)
        {
            triad.Reset();
            if(!ResolveGrip(device))
            {
                // Older drivers may only report a raw pose. Use the
                // Quest 2 render model's handgrip for that model only.
                string model=DeviceString(device,1003);
                var fallback=model.IndexOf("quest2",StringComparison.OrdinalIgnoreCase)>=0?
                    Pose.RotX(5.037,0,.003f,.097f):Pose.RotX(0,0,0,0);
                Array.Copy(fallback,gripInDevice,12);
            }
            gripDevice=device;
            solvedAt=0;
        }
        double dt=solvedAt==0?0:(now-solvedAt)/(double)Stopwatch.Frequency;
        Pose.Mul(controller,gripInDevice,gripWorld);
        UsingContacts=false;
        if(contactSource?.Listening==true)
        {
            var seed=discovery.InitialContacts(profile);
            if(seed!=contactSeed)contactSource.Seed(contactSeed=seed);
            long at=contactSource.Snapshot(contactPoints,out long packets);
            triad.LeadMs=Stereo.Active || Stereo.Saved || Dev.Mount.Dragging?0:Dev.Effective;
            long start=Stopwatch.GetTimestamp();
            UsingContacts=triad.Solve(profile,gripWorld,contactPoints,at,start,autoWorld);
            Dev.Observe(contactPoints,packets,at,triad.LastGoodAt,start,Stopwatch.GetTimestamp(),UsingContacts,triad.Predicted);
        }
        if(UsingContacts)arm.Reset();
        else if(Stereo.Applied || Stereo.Measuring){Dev.Hybrid.Close();solvedAt=0;return false;}
        else if(!arm.Solve(profile,head,gripWorld,dt,autoWorld)){solvedAt=0;return false;}
        solvedAt=now;
        // Measurements must never inherit photo, hand trim or scale from another mode.
        if(Stereo.Measuring){motion.Reset();return true;}
        if(Stereo.Applied)
        {
            Stereo.Apply(gripWorld,autoWorld,adjustedWorld);
            if(dt<=0 || Dev.Bypass || Stereo.Ready)motion.Reset();
            if(!Dev.Bypass && !Stereo.Ready)
            {
                if(Dev.Automatic)Array.Copy(adjustedWorld,hybridSample,12);
                motion.Apply(adjustedWorld,now,Dev.Effective,Dev.Automatic?Dev.Hybrid.Level:Dev.Smoothing);
                if(Dev.Automatic)
                    Dev.Hybrid.Tick(motion,head,hybridSample,profile.Width*Stereo.Scale,now,dt,
                        wristShown && wristFacing && StereoAvailable && !dashboardVisible() && !wristGpuFailed,
                        outputAdapter,wristGpu);
            }
            else Dev.Hybrid.Close();
        }
        else
        {
            if(PrototypeA)
            {
                Dev.Mount.Apply(gripWorld,autoWorld,mountedWorld);
                Array.Copy(mountedWorld,autoWorld,12);
            }
            trim.Apply(autoWorld,correction,adjustedWorld);
        }
        // Submit the *changing* forearm estimate relative to this frame's
        // device. SteamVR still provides its compositor pose prediction.
        Pose.Mul(Pose.Inverse(controller,deviceInverse),adjustedWorld,autoLocal);
        if(!Pose.IsRigid(autoLocal) || relative(wrist,device,autoLocal)!=0)return false;
        float width=profile.Width*(Stereo.Applied?Stereo.Scale:correction.Scale*(PrototypeA?Dev.Mount.Scale:1f));
        float scale=width/WristView.WidthMeters;
        if(scale!=wristScale && setWidth(wrist,width*(housing==null?1:WristCase.Ratio))!=0)return false;
        if(wristDevice!=device || wristHand!=profile.Hand)
        {
            HideWrist();
            presence.Reset();
            directPointer.Reset();
        }
        appliedPlacement=null;
        wristTransform=autoLocal;
        wristDevice=device;
        wristHand=profile.Hand;
        wristScale=scale;
        return true;
    }
}
