using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Drawing.Imaging;

namespace MixMic;

internal partial class Vr
{
    ulong signalHandle;
    long signalEnd;
    bool signalDemo,signalMasked;
    internal static Bitmap SignalCard(string title,bool demo)
    {
        var image=new Bitmap(1024,236,PixelFormat.Format32bppArgb);
        using var g=Graphics.FromImage(image);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        Color ink=Color.FromArgb(30,18,18);
        Color accent=demo?Color.FromArgb(180,203,255):Color.FromArgb(255,183,148);
        MaterialPaint.Fill(g,new RectangleF(4,4,1016,228),72,Color.FromArgb(255,19,17,22));
        MaterialPaint.Stroke(g,new RectangleF(5,5,1014,226),71,accent,4);
        MaterialPaint.Fill(g,new RectangleF(37,44,148,148),54,accent);
        using var pen=new Pen(ink,12){StartCap=LineCap.Round,EndCap=LineCap.Round};
        g.DrawLine(pen,111,85,111,125);
        using var dot=new SolidBrush(ink);
        g.FillEllipse(dot,104,144,14,14);
        MaterialPaint.Text(g,demo?L.T("SIGNAL VR   /   TEST","SIGNAL VR   /   TEST"):
            L.T("SIGNAL VR   /   INCIDENT SIGNALÉ","SIGNAL VR   /   REPORTED INCIDENT"),
            new RectangleF(220,23,752,42),27,accent,true);
        MaterialPaint.Text(g,title,new RectangleF(217,60,756,83),60,Color.White,true);
        MaterialPaint.Text(g,demo?L.T("Aucun joueur réel · Aperçu de l’alerte","Preview only · No real player"):
            L.T("Vérifie l’avatar dans VRChat avant de l’afficher.","Check the avatar in VRChat before showing it."),
            new RectangleF(220,147,775,56),30,Color.FromArgb(239,227,224),false);
        return image;
    }

    internal bool ShowSignal(string name,bool demo)
    {
        if(!Connected)return false;
        if(signalHandle==0)
        {
            ulong h=0;
            if(createOverlay("local.mixmic.signal","Signal VR",ref h)!=0)return false;
            signalHandle=h;
            // Non-interactive panel above the centre of sight, independent of dashboard and hand.
            if(setWidth(h,.71f)!=0 || relative(h,HmdIndex,new float[]{1,0,0,0,0,1,0,.225f,0,0,1,-1.15f})!=0)
            {ReleaseSignal(false);return false;}
        }
        using var card=SignalCard(name,demo);
        if(!Upload(signalHandle,card) || show(signalHandle)!=0){ReleaseSignal(false);return false;}
        signalDemo=demo;signalMasked=Settings.Streamer;
        signalEnd=Stopwatch.GetTimestamp()+6*Stopwatch.Frequency;
        return true;
    }
    internal void TickSignal()
    {
        if(!Connected || signalHandle==0)return;
        if(Stopwatch.GetTimestamp()>=signalEnd || !signalDemo && (!Settings.SignalAlerts || !signalMasked && Settings.Streamer))
            ReleaseSignal(false);
    }
    void ReleaseSignal(bool serverLost)
    {
        if(signalHandle!=0 && !serverLost){hide(signalHandle);destroy(signalHandle);}
        signalHandle=0;
    }
}

internal sealed partial class Panel
{
    private void DrawSignal()
    {
        DrawSettingsHeader("Signal VR");
        Button("signal-preview",new RectangleF(952,124,290,52),L.T("Tester l’alerte","Preview alert"),
            ()=>IslandServer?.TestSignal(),filled:true,persist:false,restRadius:26);
        bool configured=SignalFeed.Origin!="";
        SettingsToggleRow("signal-alerts",new RectangleF(32,192,1216,98),0,1,
            L.T("Alerte à l’arrivée d’un profil signalé","Alert when a reported profile joins"),
            L.T("Bannière dans le casque et sur la montre. Le son suit tes réglages d’alertes.",
                "Headset banner and watch notification. Sound follows your alert preferences."),
            Settings.SignalAlerts,()=>Settings.SignalAlerts=!Settings.SignalAlerts,configured);
        Card(new RectangleF(32,305,602,312),Theme.SurfaceLow,34);
        Card(new RectangleF(648,305,600,312),Theme.SurfaceLow,34);
        Text(IslandServer?.Signals.Status??"Signal VR",new RectangleF(61,324,546,47),26,Theme.Accent,true);
        var hides=IslandServer?.Hides;
        var profile=hides?.Profile??"";
        bool active=Settings.HideProfile!="";
        string account=active?Settings.HideProfile:profile;
        string suffix=account.Length==40 && !Settings.Streamer?" · …"+account.Substring(34):"";
        Text(L.T("Les avatars signalés croisés en jeu seront masqués au prochain lancement. Laisse MixMic ouvert à la fermeture de VRChat.",
            "Flagged avatars you encounter will be hidden next launch. Keep MixMic open when closing VRChat."),
            new RectangleF(61,378,536,108),20,Theme.Text,wrap:true);
        string info=hides?.Status??"";
        if(info=="")info=profile==""?L.T("Compte VRChat non détecté","No VRChat account detected"):
            IslandServer?.GameAttached==true?L.T("Journal connecté","Log connected"):L.T("Dernier compte VRChat","Last VRChat account");
        Text(info+suffix,new RectangleF(61,482,546,44),18,Theme.Muted,true);
        Button("signal-hide",new RectangleF(58,537,548,56),
            active?L.T("Désactiver le masquage ciblé","Disable targeted hiding"):L.T("Activer pour ce compte","Enable for this account"),
            ()=>Settings.HideProfile=active?"":profile,enabled:active || Settings.SignalAlerts && profile!="",selected:active,restRadius:28);
        Text(L.T("Signaler ou demander un retrait","Report or request removal"),new RectangleF(677,324,548,47),25,Theme.Text,true);
        Text(L.T("Liste vérifiée environ chaque heure. Les identifiants restent sur ton PC. Pour la session en cours, utilise « Masquer l’avatar » dans VRChat.",
            "List checked about hourly. IDs stay on your PC. For the current session, use Hide Avatar in VRChat."),
            new RectangleF(677,378,535,140),21,Theme.Muted,wrap:true);
        Button("signal-open",new RectangleF(677,537,535,56),L.T("Ouvrir Signal VR","Open Signal VR"),
            ()=>OpenProject(SignalFeed.Origin+"/"),enabled:configured,persist:false,restRadius:28);
    }
}
