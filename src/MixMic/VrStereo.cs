using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace MixMic;

internal sealed class WristStereo
{
    internal bool Active,Ready;
    internal bool Measuring=>Active && !Ready;
    internal string Status="";
    internal double ErrorPixels=-1,WidthMm=-1,CaptureMs=-1;
    internal int Count=>alignment.Count;
    internal bool Saved=>saved!=null;
    internal bool Applied=>Ready || Saved && !Measuring;
    internal float Scale=>fit?.Scale??1;
    internal readonly StereoAlignment alignment=new();
    string key;
    float nominal;
    WristPlacement saved,fit;
    float[] bias;
    readonly float[] raw=new float[12],inv=new float[12],corrected=new float[12];

    void SetFit(WristPlacement p)
    {
        fit=p;bias=p==null?null:Pose.Placement(p);
        WidthMm=p==null?-1:nominal*p.Scale*1000;
    }
    internal void Bind(WristProfile profile)
    {
        key=profile?.ContactPose==true?"stereo."+Settings.MountKey(profile.Marker).Substring(6):null;
        nominal=profile?.Width??0;
        saved=key==null?null:Settings.Mount(key);
        Stop("");
    }
    internal void Stop(string message)
    {
        Active=Ready=false;
        alignment.Clear();
        SetFit(saved);
        ErrorPixels=CaptureMs=-1;
        Status=message;
    }
    internal void Preview(WristPlacement p,double rms)
    {
        Ready=true;
        SetFit(p);
        ErrorPixels=rms;
        Status=L.T("Vérifie le contour sur le verre","Check the outline on the glass");
    }
    internal void Commit(bool forget,Engine engine)
    {
        if(key==null || (!forget && !Ready))return;
        Settings.SetMount(key,saved=forget?null:fit.Copy());
        Settings.Save(engine);
        Stop(forget?L.T("Calage supprimé","Calibration removed"):L.T("Calage enregistré","Calibration saved"));
    }
    internal void Apply(float[] grip,float[] dial,float[] result)
    {
        Pose.Mul(Pose.Inverse(grip,inv),dial,raw);
        StereoAlignment.ScaleArm(raw,Scale);
        Pose.Mul(bias,raw,corrected);
        Pose.Mul(grip,corrected,result);
    }
}

internal partial class Vr
{
    internal readonly WristStereo Stereo=new();
    internal bool StereoWatchRecognized=>Connected && !Settings.FreeWrist && Settings.AvatarOsc &&
        Settings.Wrist!=0 && PrototypeA && discovery.StereoSupported(profile);
    private bool StereoRecognized=>StereoWatchRecognized;
    internal bool StereoAvailable=>StereoWatchRecognized && contactSource?.Listening==true &&
        UsingContacts && triad.LastGoodAt>=0 &&
        Stopwatch.GetTimestamp()-triad.LastGoodAt<=Stopwatch.Frequency*WristTriad.HoldMilliseconds/1000;
    private long stereoLost;
    private int stereoPort;
    StereoCapture stereoCapture;
    StereoGeometry detector;
    Task<StereoGeometry.Measurement> detection;
    long started,nextCapture,lastMarkers,stableSince,exposure;
    float[] stableGrip,sampleGrip,sampleRaw,stableGlass;
    bool pendingCopy,discardCopy;
    readonly float[] gripInHead=new float[12],rawInGrip=new float[12],inverse=new float[12];

    internal void SetFreeWrist(bool free)
    {
        if(Stereo.Active)CancelStereo();
        Settings.FreeWrist=free;
        if(!free)Settings.AvatarOsc=true;
        if(free)SelectProfile(null,view);
    }

    internal void StartStereo()
    {
        if(Stereo.Active)return;
        if(!StereoAvailable)
        {Stereo.Status=L.T("Montre OSC non détectée","OSC watch unavailable");return;}
        if(view?.Adjusting==true || view?.Grabbing==true)
        {Stereo.Status=L.T("Termine le placement manuel","Finish manual placement");return;}
        Dev.Show(false);
        Dev.Hybrid.Close();
        Stereo.Stop(L.T("Centre le verre dans ta vue","Centre the glass in view"));
        if(!avatarOsc.Markers(false))
        {Stereo.Status=L.T("Échec de l’envoi OSC","OSC send failed");return;}
        Stereo.Active=true;
        stereoLost=0;
        stereoPort=discovery.Port;
        started=Stopwatch.GetTimestamp();
        nextCapture=started+Stopwatch.Frequency;
        lastMarkers=stableSince=0;
        pendingCopy=discardCopy=false;
        detector=new StereoGeometry();
        directPointer.Reset();
        view?.EndSlide();
        if(wrist!=0)HideWrist();
    }

    void EndAcquisition()
    {
        if(Stereo.Measuring)
        {
            avatarOsc.Markers(false);
            avatarOsc.Markers(false);
        }
        stereoCapture?.Dispose();stereoCapture=null;
        detection=null;detector=null;pendingCopy=false;
        wristFramePending=true;
    }
    void StopStereo(string reason)
    {
        EndAcquisition();
        Stereo.Stop(reason);
        Dev.Show(false);
    }
    internal void CancelStereo()
    {
        if(Stereo.Active)StopStereo(L.T("Calibration annulée","Calibration cancelled"));
    }
    internal void AcceptStereo(Engine engine)
    {
        if(!Stereo.Ready || !StereoAvailable || discovery.Port!=stereoPort)return;
        Stereo.Commit(false,engine);Dev.Hybrid.Reset();Dev.SyncMode(true);motion.Reset();Dev.Show(false);
    }
    internal void ForgetStereo(Engine engine)
    {
        if(!Stereo.Active && Stereo.Saved){Stereo.Commit(true,engine);Dev.Hybrid.Reset();Dev.SyncMode(false);motion.Reset();}
    }

    // Both the PC and wrist use this gate. No fallback IK, cached profile or
    // unverified UDP packet may initiate a capture or commit a preview.
    void CheckStereoSignal(long now)
    {
        if(!Stereo.Active)return;
        if(StereoAvailable && discovery.Port==stereoPort){stereoLost=0;return;}
        if(stereoLost==0)stereoLost=now;
        if(!StereoRecognized || discovery.Port!=stereoPort || now-stereoLost>Stopwatch.Frequency/2)
            StopStereo(L.T("Montre OSC perdue · calibration annulée","OSC watch lost · calibration cancelled"));
        else
        {
            if(pendingCopy)discardCopy=true;
            stableSince=0;
            Stereo.Status=L.T("En attente de la montre OSC","Waiting for OSC watch");
        }
    }

    void ReadStereo(long now,uint device,float[] head,bool valid)
    {
        if(!StereoAvailable)return;
        if(now-started>90*Stopwatch.Frequency || discovery.Port!=stereoPort)
        {StopStereo(L.T("Calibration interrompue","Calibration interrupted"));return;}
        if(now-started<Stopwatch.Frequency/5)return;
        if(lastMarkers==0 || now-lastMarkers>Stopwatch.Frequency)
        {
            if(!avatarOsc.Markers(true)){StopStereo(L.T("Échec de l’envoi OSC","OSC send failed"));return;}
            lastMarkers=now;
        }
        if(detection!=null)
        {
            if(!detection.IsCompleted)return;
            var completed=detection;detection=null;
            if(completed.IsFaulted){_=completed.Exception;StopStereo(L.T("Analyse impossible","Analysis failed"));return;}
            Stereo.CaptureMs=(now-exposure)*1000.0/Stopwatch.Frequency;
            var result=Stereo.alignment.Add(completed.Result,sampleGrip,sampleRaw,profile.Width,out var fit,out double rms);
            switch(result)
            {
                case StereoAlignment.Result.Complete:
                    Feedback(device,3900,now);
                    EndAcquisition();Stereo.Preview(fit,rms);
                    Dev.Show(true);Dev.Target=true;
                    return;
                case StereoAlignment.Result.Collected:
                    Feedback(device,3100,now);
                    Stereo.Status=L.T("Incline le poignet de 15°","Tilt your wrist 15°");
                    stableSince=0;
                    break;
                case StereoAlignment.Result.Same:
                    Stereo.Status=L.T("Essaie une autre inclinaison","Try a different tilt");break;
                case StereoAlignment.Result.Unstable:
                    Stereo.Status=L.T("Écart trop grand · recommence","Too much drift · retry");break;
                default:
                    Stereo.Status=L.T("Centre les 4 points dans ta vue","Centre all 4 dots in view");break;
            }
        }
        if(!valid || !UsingContacts || now-triad.LastGoodAt>Stopwatch.Frequency*.06 || dashboardVisible())
        {
            if(pendingCopy)
            {
                stereoCapture.Dispose();stereoCapture=null;
                pendingCopy=false;
            }
            stableSince=0;
            Stereo.Status=!valid || !UsingContacts || now-triad.LastGoodAt>Stopwatch.Frequency*.06?L.T("Attente des contacts OSC","Waiting for OSC contacts"):
                L.T("Ferme le menu SteamVR","Close SteamVR dashboard");
            return;
        }
        Pose.Mul(Pose.Inverse(head,inverse),gripWorld,gripInHead);
        Pose.Mul(Pose.Inverse(gripWorld,inverse),autoWorld,rawInGrip);
        if(stableSince==0 || StereoAlignment.Distance(gripInHead,stableGrip)>.003 ||
            StereoAlignment.Angle(gripInHead,stableGrip)>1.4 || StereoAlignment.Angle(rawInGrip,stableGlass)>1.8 ||
            StereoAlignment.Distance(rawInGrip,stableGlass)>.0025)
        {
            stableSince=now;
            stableGrip=(float[])gripInHead.Clone();stableGlass=(float[])rawInGrip.Clone();
            if(pendingCopy)discardCopy=true;
            if(now>=nextCapture)Stereo.Status=L.T("Garde le poignet immobile","Hold your wrist still");
        }
        if(!pendingCopy)
        {
            if(now<nextCapture || now-stableSince<Stopwatch.Frequency*.18)return;
            sampleGrip=(float[])gripInHead.Clone();
            sampleRaw=(float[])rawInGrip.Clone();
            exposure=now;
            discardCopy=false;
        }
        try
        {
            stereoCapture??=new StereoCapture(outputAdapter);
            if(!stereoCapture.TryRead(out var left,out var right,out string error))
            {
                if(error!=null || now-exposure>Stopwatch.Frequency)
                {StopStereo(error??L.T("Délai GPU dépassé","GPU timeout"));return;}
                pendingCopy=true;return;
            }
            pendingCopy=false;
            nextCapture=now+Stopwatch.Frequency/3;
            if(discardCopy || now-exposure>Stopwatch.Frequency*.12)return;
            exposure=left.SampleTicks;
            var worker=detector;
            detection=Task.Run(()=>worker.Measure(left,right));
        }
        catch(Exception ex) when(ex is InvalidOperationException || ex is NotSupportedException ||
            ex is System.Runtime.InteropServices.ExternalException || ex is ArgumentException || ex is DllNotFoundException)
        {StopStereo(L.T("Capture SteamVR indisponible","SteamVR capture unavailable"));}
    }
}
