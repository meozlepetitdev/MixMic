using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace MixMic;

internal sealed partial class WristView
{
    internal WristCalibration Calibration;
    internal Vr StereoOwner;
    internal bool Calibrating=>Calibration?.Open==true && !Adjusting && !Grabbing;
    private static readonly Rectangle DevTool=new(202,40,107,62);
    private static readonly (string Key,Rectangle Box)[] DevKeys={
        ("dev-close",new(324,37,68,68)),("dev-slide",new(24,207,368,76)),
        ("dev-minus",new(24,290,104,72)),("dev-ab",new(134,290,148,72)),("dev-plus",new(288,290,104,72)),
        ("dev-target",new(24,467,182,68)),("dev-log",new(211,467,181,68)),
        ("dev-save",new(24,543,368,68))
    };
    private bool devSliding,calibrationDrawn,toolDevVisible;
    private long nextDevPaint;
    private (double Lead,bool Bypass,bool Target,bool Record,bool Saved,string Hover,string Pressed,Point? Cursor,bool Drag,bool Changed,bool Seed,bool Solved) lastDev;

    private string CalibrationAt(PointF p)
    {
        if(StereoOwner?.Stereo.Ready==true)
            return p.Y>=466 && p.Y<=560?(p.X<208?"stereo-cancel":StereoOwner.StereoAvailable?"stereo-ok":""):"";
        if(Calibration.Target)
        {
            if(Calibration.Mount.Dragging)return "";
            if(p.Y>=46 && p.Y<117)return p.X<204?"dev-cancel-mount":Calibration.Mount.Dirty?"dev-save-mount":"";
            if(p.Y>=470 && p.Y<=560)return p.X<130?"dev-minus":p.X>286?"dev-plus":"dev-ab";
            return Calibration.Mount.Dirty?"":"dev-target";
        }
        if(Calibration.Sync && DevKeys[5].Box.Contains(Point.Truncate(p)))return "dev-mode";
        if(Calibration.Sync && p.Y>=375 && p.Y<=456 && p.X>=24 && p.X<=392)return Calibration.Automatic?"":"dev-smooth";
        if(Calibration.Automatic && p.Y>=205 && p.Y<375)return p.Y>=290?"dev-ab":"";
        if(Calibration.Automatic && DevKeys[7].Box.Contains(Point.Truncate(p)))return "";
        foreach(var k in DevKeys)if(k.Box.Contains(Point.Truncate(p)))return k.Key;
        return "";
    }

    private void CalibrationClick(string id)
    {
        var d=Calibration;
        switch(id)
        {
            case "stereo-ok":StereoOwner?.AcceptStereo(engine);break;
            case "stereo-cancel":StereoOwner?.CancelStereo();break;
            case "dev-close":EndSlide();d.Show(false);break;
            case "dev-slide" when CursorPoint.HasValue:
                EndSlide();devSliding=true;Slide(CursorPoint.Value.X);break;
            case "dev-minus":d.Set(d.Lead-.5);break;
            case "dev-plus":d.Set(d.Lead+.5);break;
            case "dev-ab":d.Bypass=!d.Bypass;break;
            case "dev-mode":d.Auto(!d.Automatic);Settings.Save(engine);nextDevPaint=0;break;
            case "dev-smooth":d.Smooth((d.Smoothing+1)%4);nextDevPaint=0;break;
            case "dev-save":d.Save(engine);break;
            case "dev-target" when StereoOwner?.Stereo.Saved==true:StereoOwner.StartStereo();break;
            case "dev-target":d.Target=!d.Target;d.Mount.Cancel();break;
            case "dev-cancel-mount":d.Mount.Cancel();d.Target=false;break;
            case "dev-save-mount":if(d.Mount.Save(engine))d.Target=false;break;
            case "dev-log":d.ToggleRecord();break;
        }
    }

    private bool DrawCalibration(ExpressiveTheme t,long now)
    {
        var d=Calibration;
        var state=(d.Lead,d.Bypass,d.Target,d.Recording,d.Unsaved,Hover,Pressed,CursorPoint,
            d.Mount.Dragging,d.Mount.Dirty,d.Mount.FromPhoto,d.Solved);
        if(calibrationDrawn && now<nextDevPaint && lastDev.Equals(state))return false;
        if(!calibrationDrawn)
        {
            if(sliding)EndSlide();
            FinishEntrance();
            calibrationDrawn=true;
        }
        lastDev=state;
        nextDevPaint=now+Stopwatch.Frequency/8;
        using var g=Graphics.FromImage(Image);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);
        using var outline=Panel.RoundPath(new RectangleF(3,3,W-6,H-6),d.Target?111:60);
        using(var surface=new SolidBrush(d.Target?Color.FromArgb(22,0,0,0):t.Background))g.FillPath(surface,outline);
        using(var line=new Pen(d.Solved?t.Accent:t.Warning,4))g.DrawPath(line,outline);
        void Key(int index,string caption,bool accent=false)
        {
            var (id,r)=DevKeys[index];
            if(d.Target && StereoOwner?.Stereo.Ready!=true)r.Y+=190;
            var bg=accent?t.Accent:t.SecondaryContainer;
            var fg=accent?t.OnAccent:t.OnSecondaryContainer;
            if(Hover==id)bg=ExpressiveTheme.Blend(bg,fg,.15f);
            Fill(g,r,Pressed==id?12:28,bg);
            if(index==0)Panel.Glyph(g,"close",r.X+r.Width/2,r.Y+r.Height/2,31,fg);
            else Label(g,caption,index==2||index==4?24:21,2,fg,r,Center);
        }
        string ms=d.Effective.ToString(d.Automatic?"0.0":"0.##")+" ms";
        bool preview=StereoOwner?.Stereo.Ready==true;
        if(preview)
        {
            using var cross=new Pen(t.Accent,3);
            g.DrawLine(cross,171,320,245,320);
            g.DrawLine(cross,208,283,208,357);
            Fill(g,new RectangleF(54,75,308,75),32,t.Background);
            Label(g,L.T("Aperçu stéréo","Stereo preview"),24,2,t.Text,new Rectangle(54,75,308,75),Center);
            Key(5,L.T("Annuler","Cancel"));
            Key(6,StereoOwner.StereoAvailable?L.T("Valider","Save"):L.T("Attente OSC","Waiting for OSC"),StereoOwner.StereoAvailable);
        }
        else if(d.Target)
        {
            using var hair=new Pen(t.Alternate,2);
            using var strong=new Pen(t.Accent,4);
            g.DrawLine(hair,8,320,408,320);
            g.DrawLine(hair,208,184,208,456);
            g.DrawEllipse(strong,147,259,122,122);
            g.DrawEllipse(strong,202,314,12,12);
            for(int i=1;i<10;i++)
            {
                if(i==1 || i==9)continue;
                int n=i==5?30:14;
                g.DrawLine(strong,i*41.6f,6,i*41.6f,n);
                g.DrawLine(strong,i*41.6f,H-6,i*41.6f,H-n);
                g.DrawLine(strong,6,i*64,n,i*64);
                g.DrawLine(strong,W-6,i*64,W-n,i*64);
            }
            if(!d.Mount.Dragging)
            {
                var leftBox=new Rectangle(36,48,165,66);
                var rightBox=new Rectangle(209,48,171,66);
                Fill(g,leftBox,30,t.SecondaryContainer);
                Fill(g,rightBox,30,d.Mount.Dirty?t.Accent:t.SurfaceHigh);
                Label(g,L.T("Annuler","Cancel"),20,2,t.OnSecondaryContainer,leftBox,Center);
                Label(g,d.Mount.Dirty?L.T("Enregistrer","Save"):ms,20,2,d.Mount.Dirty?t.OnAccent:t.Text,rightBox,Center);
                Fill(g,new RectangleF(25,126,366,44),20,t.Background);
                Label(g,d.Solved?L.T("3 points · Grip opposé pour caler","3 points · Grip to align"):d.Status,
                    18,2,d.Solved?t.Accent:t.Warning,new Rectangle(26,126,364,44),Center);
                Fill(g,new RectangleF(52,563,312,40),18,t.Background);
                Label(g,d.Mount.Dirty?L.T("Aperçu · ","Preview · ")+ms:d.Mount.FromPhoto?L.T("Estimation par photos","Photo estimate"):
                    d.Mount.Calibrated?L.T("Calage personnalisé","Custom alignment"):L.T("Sans correction","No correction"),
                    17,1,t.Text,new Rectangle(52,563,312,40),Center);
            }
        }
        else
        {
            Label(g,d.Automatic?L.T("Suivi auto","Auto tracking"):d.Sync?L.T("Retard écran","Display delay"):L.T("Calage 3D","3D alignment"),35,2,t.Text,new Rectangle(28,38,289,54),Left);
            Key(0,"");
            Label(g,d.Status,20,2,d.Solved?t.Accent:t.Warning,new Rectangle(28,96,365,36),Left);
            Label(g,ms,53,2,t.Text,new Rectangle(24,137,368,70),Center);
            float x=46+(float)((d.Automatic?d.Effective:d.Lead)*324/d.Limit);
            Fill(g,new RectangleF(42,233,332,25),12,t.SurfaceHigh);
            if(x>50)Fill(g,new RectangleF(42,233,x-42,25),11,d.Bypass?t.Muted:t.Accent);
            Fill(g,new RectangleF(x-5,219,10,53),5,t.Text);
            if(d.Sync)
            {
                var box=new Rectangle(24,375,368,81);
                Fill(g,box,26,Hover=="dev-smooth"?t.Accent:t.SecondaryContainer);
                string level=(d.Automatic?d.Hybrid.Level:d.Smoothing) switch {1=>L.T("léger","light"),2=>L.T("moyen","medium"),3=>L.T("fort","strong"),_=>L.T("aucun","off")};
                Label(g,L.T("Lissage · ","Smoothing · ")+(d.Bypass?L.T("suspendu","paused"):level),23,2,
                    Hover=="dev-smooth"?t.OnAccent:t.OnSecondaryContainer,box,Center);
            }
            else
            {
            Fill(g,new RectangleF(24,375,368,81),26,t.SurfaceLow);
            Label(g,d.PosesHz<0?"—":Math.Round(d.PosesHz)+" Hz",26,2,t.Alternate,new Rectangle(25,379,180,38),Center);
            Label(g,d.AgeMs<0?"—":d.AgeMs.ToString("0.0")+" ms",26,2,t.Alternate,new Rectangle(210,379,180,38),Center);
            Label(g,L.T("Poses valides","Valid poses"),17,1,t.Muted,new Rectangle(25,417,180,29),Center);
            Label(g,L.T("Âge local","Local age"),17,1,t.Muted,new Rectangle(210,417,180,29),Center);
            }
            Key(5,d.Sync?(d.Automatic?L.T("Mode manuel","Manual mode"):L.T("Mode auto","Auto mode")):L.T("Mire 3D","3D target"));
            Key(6,d.Recording?"Stop · "+d.Seconds+" s":d.Busy?"…":L.T("Capturer CSV","Record CSV"),d.Recording);
            if(d.Automatic)
            {
                var box=DevKeys[3].Box;box.X=24;box.Width=368;
                Fill(g,box,28,t.SecondaryContainer);
                Label(g,d.Bypass?L.T("Reprendre","Resume"):L.T("Comparer sans filtre","Compare unfiltered"),22,2,t.OnSecondaryContainer,box,Center);
                bool recent=d.Hybrid.LastFit>0 && now-d.Hybrid.LastFit<5*Stopwatch.Frequency;
                Label(g,d.Bypass?L.T("En pause","Paused"):recent?L.T("Boîtier repéré","Rim detected"):L.T("Lissage adaptatif","Adaptive smoothing"),20,2,t.Muted,DevKeys[7].Box,Center);
            }
            else Key(7,d.Unsaved?L.T("Enregistrer ","Save ")+d.Lead.ToString("0.##")+" ms":L.T("Valeur enregistrée","Value saved"),d.Unsaved);
        }
        if(!d.Automatic && !preview && (!d.Target || !d.Mount.Dragging))
        {
            Key(2,L.T("−0,5","−0.5"));
            Key(3,d.Bypass?L.T("Reprendre","Resume"):L.T("Tester 0","Test 0"),d.Bypass);
            Key(4,L.T("+0,5","+0.5"));
        }
        if(CursorPoint is Point pt)
        {
            using var pen=new Pen(t.Background,4);
            using var dot=new SolidBrush(t.Text);
            g.DrawEllipse(pen,pt.X-7,pt.Y-7,14,14);
            g.FillEllipse(dot,pt.X-7,pt.Y-7,14,14);
        }
        return true;
    }
}
