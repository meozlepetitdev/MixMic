using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MixMic;

internal partial class Vr
{
    private readonly WristDiscovery discovery=new();
    private readonly WristAuto arm=new();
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
            solvedAt=0;
            gripDevice=uint.MaxValue;
            return false;
        }
        if(gripDevice!=device)
        {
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
        if(!arm.Solve(profile,head,gripWorld,dt,autoWorld)){solvedAt=0;return false;}
        solvedAt=now;
        // Submit the *changing* forearm estimate relative to this frame's
        // device. SteamVR still provides its compositor pose prediction.
        trim.Apply(autoWorld,correction,adjustedWorld);
        Pose.Mul(Pose.Inverse(controller,deviceInverse),adjustedWorld,autoLocal);
        if(!Pose.IsRigid(autoLocal) || relative(wrist,device,autoLocal)!=0)return false;
        float width=profile.Width*correction.Scale;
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
