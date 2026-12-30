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
    int signalTab,signalPage;
    string signalFeedback="";
    void SelectSignal(int tab)
    {
        signalTab=tab;signalPage=0;signalFeedback="";invalid=true;
    }

    void ToggleTrusted(string id,bool value)
    {
        signalFeedback=SignalLocal.Trust(id,value) ? value?
            L.T("Alertes et masquage ignorés pour ce profil.","Alerts and hiding skipped for this profile."):
            L.T("Profil retiré de la liste de confiance.","Removed from trusted profiles."):
            L.T("Liste pleine · 128 profils maximum","List full · 128 profiles maximum");
        invalid=true;
    }
    void PasteTrusted()
    {
        string id=null;
        try{id=SignalLocal.ParseProfile(System.Windows.Forms.Clipboard.GetText());}
        catch(System.Runtime.InteropServices.ExternalException){}
        catch(System.Threading.ThreadStateException){}
        if(id!=null)ToggleTrusted(id,true);
        else signalFeedback=L.T("Copie un lien de profil VRChat ou un identifiant usr_…","Copy a VRChat profile URL or usr_… ID.");
        invalid=true;
    }
    void DrawSignalPeople()
    {
        var local=IslandServer?.Local;
        var people=local?.Entries(signalTab)??Array.Empty<SignalLocal.Entry>();
        int pages=Math.Max(1,(people.Length+2)/3);
        signalPage=Math.Min(signalPage,pages-1);
        string explanation=signalTab==1?L.T("32 dernières arrivées de l’instance · formulaire à compléter sur le PC.","Last 32 arrivals in this instance · finish the form on your PC."):
            signalTab==2?L.T("24 dernières alertes de cette session MixMic · conservées en mémoire.","Last 24 alerts in this MixMic session · memory only."):
            L.T("Ces profils sont exclus des alertes et du masquage sur ce PC.","These profiles bypass alerts and hiding on this PC.");
        Text(signalFeedback==""?explanation:signalFeedback,new RectangleF(42,250,915,61),19,Theme.Muted,true);
        if(signalTab==2)Button("signal-clear",new RectangleF(972,256,266,48),L.T("Effacer","Clear history"),
            ()=>{local.ClearHistory();SelectSignal(2);},enabled:people.Length>0,persist:false);
        if(signalTab==3)Button("signal-paste",new RectangleF(972,256,266,48),L.T("Coller un profil","Paste profile"),PasteTrusted);
        if(people.Length==0)
        {
            Card(new RectangleF(32,318,1216,212),Theme.SurfaceLow,34);
            string empty=signalTab==1?(!Settings.SignalAlerts?L.T("Active Signal VR pour voir les prochaines arrivées.","Turn on Signal VR to see new arrivals."):
                L.T("Aucune arrivée détectée dans cette instance.","No arrivals detected in this instance.")):
                signalTab==2?L.T("Aucune alerte récente.","No recent alerts."):L.T("Aucun profil de confiance.","No trusted profiles.");
            Text(empty,new RectangleF(74,380,1132,80),24,Theme.Muted,true,StringAlignment.Center);
        }
        for(int i=0;i<3 && signalPage*3+i<people.Length;i++)
        {
            int y=316+77*i;
            var entry=people[signalPage*3+i];
            bool trusted=SignalLocal.Trusted(entry.Id);
            string id="signal-row-"+i;
            Card(new RectangleF(32,y,1216,71),Theme.SurfaceLow,23);
            Text(entry.Title,new RectangleF(58,y+4,616,34),21,Theme.Text,true);
            string details=signalTab==3?(Settings.Streamer?L.T("Identifiant masqué","ID hidden"):entry.Id):
                entry.When.ToLocalTime().ToString("HH:mm:ss")+entry.Identity;
            Text(details,new RectangleF(58,y+36,614,28),16,Theme.Muted);
            if(signalTab!=3)
                Button(id+"-report",new RectangleF(704,y+10,236,51),L.T("Formulaire PC","PC form"),
                    ()=>OpenProject(SignalLocal.ReportUrl(entry.Id)),enabled:!Settings.Streamer,persist:false);
            Button(id+"-trust",new RectangleF(952,y+10,280,51),trusted?L.T("Retirer de la liste","Remove trust"):L.T("Faire confiance","Trust profile"),
                ()=>ToggleTrusted(entry.Id,!trusted),selected:trusted,enabled:!Settings.Streamer);
        }
        Text(Settings.Streamer?L.T("Actions masquées en mode streamer","Actions limited in streamer mode"):
            L.F("{0} profil(s)","{0} profile(s)",people.Length),new RectangleF(42,553,770,58),19,Theme.Muted);
        Button("signal-prev",new RectangleF(952,554,82,55),"‹",()=>{signalPage--;invalid=true;},enabled:signalPage>0,persist:false);
        Text((signalPage+1)+" / "+pages,new RectangleF(1036,554,119,55),19,Theme.Text,true,StringAlignment.Center);
        Button("signal-next",new RectangleF(1156,554,82,55),"›",()=>{signalPage++;invalid=true;},enabled:signalPage+1<pages,persist:false);
    }
    private void DrawSignal()
    {
        DrawSettingsHeader("Signal VR 2.0");
        var feed=IslandServer?.Signals;
        int wait=feed?.Cooldown??0;
        Button("signal-sync",new RectangleF(678,124,262,52),
            feed?.Checking==true?L.T("Vérification…","Checking…"):
            wait>0?L.F("Actualiser · {0} s","Refresh · {0} s",wait):L.T("Actualiser la liste","Refresh list"),
            ()=>feed?.Update(true),enabled:feed?.CanRefresh==true,persist:false,restRadius:26);
        Button("signal-preview",new RectangleF(952,124,290,52),L.T("Tester l’alerte","Preview alert"),
            ()=>IslandServer?.TestSignal(),filled:true,persist:false,restRadius:26);
        var names=new[]{L.T("Protection","Protection"),L.T("Arrivées","Arrivals"),L.T("Alertes récentes","Recent alerts"),L.T("Confiance","Trusted")};
        for(int i=0;i<4;i++)
        {
            int tab=i;
            Button("signal-tab-"+i,new RectangleF(32+305*i,188,301,55),names[i],()=>SelectSignal(tab),
                selected:i==signalTab,joinLeft:i>0,joinRight:i<3,persist:false,restRadius:27);
        }
        if(signalTab!=0){DrawSignalPeople();return;}
        bool configured=SignalFeed.Origin!="";
        SettingsToggleRow("signal-alerts",new RectangleF(32,253,1216,84),0,1,
            L.T("Alerte à l’arrivée d’un profil signalé","Alert when a reported profile joins"),
            L.T("Bannière dans le casque et sur la montre. Le son suit tes réglages d’alertes.",
                "Headset banner and watch notification. Sound follows your alert preferences."),
            Settings.SignalAlerts,()=>Settings.SignalAlerts=!Settings.SignalAlerts,configured);
        Card(new RectangleF(32,348,602,269),Theme.SurfaceLow,34);
        Card(new RectangleF(648,348,600,269),Theme.SurfaceLow,34);
        Text(IslandServer?.Signals.Status??"Signal VR",new RectangleF(61,356,546,44),23,Theme.Accent,true);
        var hides=IslandServer?.Hides;
        var profile=hides?.Profile??"";
        bool active=Settings.HideProfile!="";
        string account=active?Settings.HideProfile:profile;
        string suffix=account.Length==40 && !Settings.Streamer?" · …"+account.Substring(34):"";
        Text(L.T("Les avatars signalés croisés en jeu seront masqués au prochain lancement. Laisse MixMic ouvert à la fermeture de VRChat.",
            "Flagged avatars you encounter will be hidden next launch. Keep MixMic open when closing VRChat."),
            new RectangleF(61,401,536,88),19,Theme.Text,wrap:true);
        string info=hides?.Status??"";
        if(info=="")info=profile==""?L.T("Compte VRChat non détecté","No VRChat account detected"):
            IslandServer?.GameAttached==true?L.T("Journal connecté","Log connected"):L.T("Dernier compte VRChat","Last VRChat account");
        Text(info+suffix,new RectangleF(61,482,546,44),18,Theme.Muted,true);
        Button("signal-hide",new RectangleF(58,537,548,56),
            active?L.T("Désactiver le masquage ciblé","Disable targeted hiding"):L.T("Activer pour ce compte","Enable for this account"),
            ()=>Settings.HideProfile=active?"":profile,enabled:active || Settings.SignalAlerts && profile!="",selected:active,restRadius:28);
        Text(L.T("Signaler ou demander un retrait","Report or request removal"),new RectangleF(677,356,548,44),23,Theme.Text,true);
        Text(L.T("Liste vérifiée environ chaque heure. Les identifiants restent sur ton PC. Pour la session en cours, utilise « Masquer l’avatar » dans VRChat.",
            "List checked about hourly. IDs stay on your PC. For the current session, use Hide Avatar in VRChat."),
            new RectangleF(677,401,535,122),19,Theme.Muted,wrap:true);
        Button("signal-open",new RectangleF(677,537,256,56),L.T("Signal VR","Signal VR"),
            ()=>OpenProject(SignalFeed.Origin+"/"),enabled:configured,persist:false,restRadius:28);
        Button("signal-appeal",new RectangleF(941,537,277,56),L.T("Réexamen","Request review"),
            ()=>OpenProject(SignalFeed.Origin+"/#appeal"),enabled:configured,persist:false,restRadius:28);
    }
}
