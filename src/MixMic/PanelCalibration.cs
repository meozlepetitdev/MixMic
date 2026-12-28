using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;

namespace MixMic;

internal sealed partial class Panel
{
    private int devParent=2;
    private void DevShortcut(int from)
    {
        Button("dev-panel",new RectangleF(895,123,340,52),L.T("Diagnostic OSC","OSC diagnostics"),
            ()=>{devParent=from;SettingsPage(11);},glyph:"sliders",restRadius:26,persist:false);
    }

    private void DrawDevCalibration()
    {
        var d=vr.Dev;
        DrawSettingsHeader(L.T("Diagnostic OSC","OSC diagnostics"));
        if(d.Sync)Button("sync-auto",new RectangleF(421,124,226,50),d.Automatic?L.T("Suivi auto","Auto tracking"):L.T("Suivi manuel","Manual tracking"),
            ()=>d.Auto(!d.Automatic),selected:d.Automatic,restRadius:25);
        Button("dev-osc",new RectangleF(658,124,224,50),Settings.AvatarOsc?L.T("OSC activé","OSC enabled"):L.T("Activer OSC","Enable OSC"),
            ()=>Settings.AvatarOsc=!Settings.AvatarOsc,selected:Settings.AvatarOsc);
        Button("dev-open",new RectangleF(894,124,344,50),d.Open?L.T("Quitter au poignet","Close on wrist"):L.T("Ouvrir au poignet","Open on wrist"),
            ()=>d.Show(!d.Open),filled:true,glyph:"watch",enabled:d.Available,persist:false);
        Card(new RectangleF(32,192,688,425),Theme.SurfaceLow,36);
        Card(new RectangleF(732,192,516,425),Theme.SurfaceLow,36);
        string info=!Settings.AvatarOsc?L.T("Activer OSC dans MixMic et VRChat","Enable OSC in MixMic and VRChat"):
            Settings.Wrist==0?L.T("Sélectionne un poignet dans Placement","Choose a wrist in Placement"):
            !vr.Connected?L.T("SteamVR déconnecté","SteamVR offline"):d.Status;
        Text(info,new RectangleF(58,207,636,41),24,d.Solved?Theme.Accent:Theme.Text,true);
        Text(d.Sync?L.T("Retard de l’écran","Display delay"):L.T("Anticipation demandée","Requested prediction"),new RectangleF(58,254,362,49),21,Theme.Muted);
        Text(d.Effective.ToString("0.##")+" ms",new RectangleF(420,247,269,57),39,Theme.Accent,true,StringAlignment.Far);
        if(d.Automatic)
        {
            var h=d.Hybrid;
            bool recent=h.LastFit>0 && Stopwatch.GetTimestamp()-h.LastFit<5*Stopwatch.Frequency;
            string status=d.Bypass?L.T("Correction suspendue","Correction paused"):h.Unavailable?L.T("Miroir indisponible · lissage actif","Mirror unavailable · smoothing active"):
                recent?L.T("Boîtier repéré dans les deux yeux","Case detected in both eyes"):
                L.T("En attente d’un mouvement lisible","Waiting for a clear movement");
            Card(new RectangleF(56,320,638,118),Theme.Container,24);
            Text(status,new RectangleF(76,330,595,45),21,Theme.Text,true);
            Text(L.T("Lissage adaptatif","Adaptive smoothing")+"  ·  "+(d.Bypass?0:h.Level)+" / 3",new RectangleF(76,376,590,44),19,Theme.Accent);
            Text(L.T("Le bord de la montre est analysé localement en mouvement. Aucune image enregistrée.",
                "The moving rim is analyzed locally. No images are saved."),new RectangleF(60,444,630,74),17,Theme.Muted,wrap:true);
            Button("hybrid-compare",new RectangleF(56,533,306,60),d.Bypass?L.T("Reprendre","Resume"):L.T("Comparer sans filtre","Compare unfiltered"),()=>d.Bypass=!d.Bypass,persist:false);
            Button("hybrid-manual",new RectangleF(370,533,324,60),L.T("Réglage manuel","Manual adjustment"),()=>d.Auto(false),filled:true);
        }
        else
        {
        Slider("dev-lead",new RectangleF(57,320,636,65),d.Sync?L.T("Augmente si l’écran devance le boîtier","Increase if the screen leads the case"):L.T("Réglage en direct","Live adjustment"),(float)(d.Lead/d.Limit),
            v=>d.Set(Math.Round(v*d.Limit*10)/10),display:d.Lead.ToString("0.##")+" ms",step:d.Sync?.0125f:.004f,persist:false);
        double[] values=d.Sync?new double[]{0,5,10,15,20,30}:new double[]{0,8.33,11.11,13.89,22.22,25};
        for(int i=0;i<values.Length;i++)
        {
            double ms=values[i];
            Button("dev-preset"+i,new RectangleF(56+i*107,396,103,50),ms.ToString("0.##"),()=>d.Set(ms),
                selected:!d.Bypass && d.Lead==ms,joinLeft:i>0,joinRight:i<5,restRadius:25,persist:false);
        }
        Button("dev-bypass",new RectangleF(56,462,208,60),d.Bypass?L.T("Reprendre","Resume"):L.T("Tester 0 ms","Test 0 ms"),
            ()=>d.Bypass=!d.Bypass,selected:d.Bypass,persist:false);
        Button("dev-revert",new RectangleF(271,462,183,60),L.T("Restaurer","Restore"),
            d.Restore,persist:false);
        Button("dev-save",new RectangleF(461,462,234,60),d.Unsaved?L.T("Enregistrer","Save"):L.T("Enregistré","Saved"),
            ()=>d.Save(engine),enabled:d.Unsaved,filled:true,persist:false);
        if(d.Sync)
        {
            Text(L.T("Lissage","Smoothing"),new RectangleF(58,544,135,52),20,Theme.Text,true);
            string[] levels={L.T("Aucun","Off"),L.T("Léger","Light"),L.T("Moyen","Medium"),L.T("Fort","Strong")};
            for(int i=0;i<4;i++)
            {
                int level=i;
                Button("smooth-"+i,new RectangleF(195+i*126,544,122,52),levels[i],()=>d.Smooth(level),
                    selected:!d.Bypass && d.Smoothing==i,joinLeft:i>0,joinRight:i<3,restRadius:26,persist:false);
            }
        }
        else if(d.Available && !vr.Stereo.Saved && !vr.Stereo.Active)
        {
            var m=d.Mount;
            bool wasTarget=d.Target;
            Button("mount-target",new RectangleF(56,544,156,52),d.Target?L.T("Annuler","Cancel"):L.T("Mire 3D","3D target"),
                ()=>{d.Show(true);d.Target=!wasTarget;},selected:d.Target,persist:false);
            Button("mount-photo",new RectangleF(219,544,134,52),L.T("Photos","Photos"),
                ()=>{d.Show(true);d.Target=true;m.Reset(true);},enabled:m.HasSeed,selected:m.FromPhoto,persist:false);
            Button("mount-clear",new RectangleF(360,544,125,52),L.T("Brut","Raw"),
                ()=>{d.Show(true);d.Target=true;m.Reset(false);},persist:false);
            Button("mount-save",new RectangleF(492,544,203,52),L.T("Valider en 3D","Save 3D fit"),
                ()=>{if(m.Save(engine))d.Target=false;},enabled:m.Dirty && !m.Dragging,filled:true,persist:false);
        }
        else Text(vr.Stereo.Saved ? L.T("Calibration stéréo active. Les corrections manuelles sont désactivées.",
            "Stereo profile in use. Manual corrections are disabled.") :
            L.T("Le calage manuel 3D nécessite le profil à trois repères. L’âge local commence à la réception OSC.",
            "Manual 3D alignment requires the three-point profile. Local age starts at OSC receipt."),
            new RectangleF(59,534,632,68),17,Theme.Muted,wrap:true);

        }
        Text(L.T("Suivi de la main","Hand tracking"),new RectangleF(759,206,454,44),24,Theme.Text,true);
        DrawContactPlane(d);
        void Metric(int i,string title,double n,string format,string unit)
        {
            float y=255+i*41;
            Text(title,new RectangleF(953,y,151,43),16,Theme.Muted);
            Text(n<0?"—":n.ToString(format)+unit,new RectangleF(1091,y,130,43),19,Theme.Text,true,StringAlignment.Far);
        }
        Metric(0,L.T("Paquets OSC","OSC packets"),d.PacketsHz,"0"," /s");
        Metric(1,L.T("Poses valides","Valid poses"),d.PosesHz,"0"," Hz");
        Metric(2,L.T("Âge local","Local age"),d.AgeMs,"0.0"," ms");
        Metric(3,L.T("Calcul moyen","Mean solve"),d.SolveMs,"0.000"," ms");
        Metric(4,L.T("Poses acceptées","Accepted poses"),d.ValidPercent,"0.0"," %");
        Button("dev-record",new RectangleF(753,478,259,59),d.Recording?L.T("Arrêter · ","Stop · ")+d.Seconds+" s":d.Busy?L.T("Export…","Exporting…"):L.T("Capturer CSV","Record CSV"),
            d.ToggleRecord,enabled:d.Recording || d.State>=2 && !d.Busy,selected:d.Recording,persist:false);
        Button("dev-folder",new RectangleF(1020,478,202,59),L.T("Dossier CSV","CSV folder"),
            ()=>{try{Process.Start(new ProcessStartInfo(WristCalibration.Folder){UseShellExecute=true});}
            catch(Exception e) when(e is System.ComponentModel.Win32Exception || e is IOException){d.Export=L.T("Accès impossible","Folder unavailable");}},
            enabled:Directory.Exists(WristCalibration.Folder),persist:false);
        Text(d.Export??L.T("Capture locale · 60 s maximum","Local capture · up to 60 s"),new RectangleF(756,549,466,44),17,Theme.Muted);
    }

    private void DrawContactPlane(WristCalibration d)
    {
        Card(new RectangleF(751,261,185,196),Theme.SurfaceHigh,30);
        const float cx=843,cy=357;
        using var grid=new Pen(Theme.OutlineVariant,1);
        for(int i=-2;i<=2;i++)
        {
            g.DrawLine(grid,cx-72,cy+30*i,cx+72,cy+30*i);
            g.DrawLine(grid,cx+30*i,cy-72,cx+30*i,cy+72);
        }
        if(!d.Solved)
        {
            Text("A  B  C",new RectangleF(cx-70,cy-24,140,48),23,Theme.Muted,true,StringAlignment.Center);
            return;
        }
        // Oblique projection of the two measured edges relative to A.
        var p=d.Points;
        float dx=p[3]-p[0],dy=p[4]-p[1],dz=p[5]-p[2];
        float factor=59/(float)Math.Max(.00001,Math.Sqrt(dx*dx+dy*dy+dz*dz));
        PointF At(int i)=>new(cx+factor*(.8f*(p[i]-p[0])-.6f*(p[i+2]-p[2])),
            cy+factor*(.3f*(p[i]-p[0])-.866f*(p[i+1]-p[1])+.4f*(p[i+2]-p[2])));
        PointF a=At(0),b=At(3),c=At(6);
        using var edge=new Pen(Theme.Accent,3);
        using var other=new Pen(Theme.Alternate,3);
        g.DrawLine(edge,a,b);g.DrawLine(other,a,c);g.DrawLine(grid,b,c);
        void Dot(PointF pt,string id,Color bg,Color ink)
        {
            Card(new RectangleF(pt.X-13,pt.Y-13,26,26),bg,13);
            Text(id,new RectangleF(pt.X-13,pt.Y-13,26,26),14,ink,true,StringAlignment.Center);
        }
        Dot(b,"B",Theme.Accent,Theme.OnAccent);
        Dot(c,"C",Theme.TertiaryContainer,Theme.OnTertiaryContainer);
        Dot(a,"A",Theme.InverseSurface,Theme.InverseOnSurface);
    }
}
