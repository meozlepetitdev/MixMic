using System;
using System.Drawing;

namespace MixMic;

internal sealed partial class Panel
{
    private bool forgetStereo;
    private int EditingHand => PreviewWristPlacement?.Invoke(1) != null ? 1 :
        PreviewWristPlacement?.Invoke(2) != null ? 2 : 0;

    private void OpenManualFit()
    {
        placementHand = EditingHand != 0 ? EditingHand : Settings.Wrist == 2 ? 2 : 1;
        SettingsPage(2);
    }

    private void DrawWatchPlacement()
    {
        bool free = Settings.FreeWrist;
        if (!vr.Stereo.Saved) forgetStereo = false;
        bool locked = vr.Stereo.Active || EditingHand != 0 || forgetStereo;
        Button("diagnostics",new RectangleF(979,124,269,53),L.T("Diagnostic OSC","OSC diagnostics"),
            () => { devParent=0; SettingsPage(11); },glyph:"sliders",enabled:!locked,restRadius:27,persist:false);
        Card(new RectangleF(32,192,453,425),Theme.SurfaceLow,36);
        Text(L.T("Mode de placement","Placement mode"),new RectangleF(57,212,406,44),27,Theme.Text,true);
        void ChangeMode(bool useFree)
        {
            if (vr.Stereo.Active || EditingHand != 0 || forgetStereo || Settings.FreeWrist == useFree) return;
            vr.Dev.Show(false);
            vr.SetFreeWrist(useFree);
        }
        Button("mode-free",new RectangleF(54,269,171,60),L.T("Libre","Free"),()=>ChangeMode(true),
            selected:free,joinRight:true,restRadius:30,enabled:!locked || free);
        Button("mode-stereo",new RectangleF(229,269,234,60),L.T("Avatar stéréo","Stereo avatar"),()=>ChangeMode(false),
            selected:!free,joinLeft:true,restRadius:30,enabled:!locked || !free);
        bool auto = !free && Settings.AvatarOsc && vr.AutoHand != 0 && Settings.Wrist != 0;
        Text(auto ? L.T("Poignet de l’avatar","Avatar wrist") : L.T("Poignet","Wrist"),
            new RectangleF(57,350,380,42),22,Theme.Text,true);
        string[] hands={L.T("Arrêt","Off"),L.T("Gauche","Left"),L.T("Droite","Right")};
        for(int i=0;i<hands.Length;i++)
        {
            int hand=i;
            bool selected = (auto ? vr.AutoHand : Settings.Wrist)==hand;
            Button("wear-hand-"+i,new RectangleF(54+138*i,403,133,54),hands[i],() => {
                if (!vr.Stereo.Active && EditingHand == 0) Settings.Wrist=hand;
            },selected:selected,joinLeft:i>0,joinRight:i<2,restRadius:27,
                enabled:selected || (!locked && (!auto || i==0)));
        }
        SettingsToggleRow("avatar-osc",new RectangleF(54,501,409,92),0,1,
            L.T("Connexion OSC","OSC connection"),
            free ? L.T("Partager l’état sans déplacer la montre","Share status without moving the watch")
                 : L.T("Requise pour détecter l’avatar","Required to detect the avatar"),
            Settings.AvatarOsc,()=>Settings.AvatarOsc=!Settings.AvatarOsc,!locked);

        Card(new RectangleF(499,192,749,425),Theme.SurfaceLow,36);
        if (free || EditingHand != 0) DrawFreePlacement();
        else DrawStereoPlacement();
    }

    private void DrawFreePlacement()
    {
        Text(Settings.FreeWrist ? L.T("Montre libre","Free placement") : L.T("Réglage en cours","Adjusting placement"),new RectangleF(530,211,674,52),33,Theme.Text,true);
        Text(!Settings.FreeWrist ? L.T("Termine ton réglage au poignet ou sur le PC avant de lancer une calibration.",
            "Finish adjustment on your wrist or PC before starting calibration.") :
            L.T("La montre suit la manette choisie. Chaque poignet garde ses réglages.",
            "The watch follows the selected controller. Each wrist keeps its own settings."),
            new RectangleF(531,263,681,46),17,Theme.Muted,wrap:true);
        void Guide(int i,string glyph,string label,string detail)
        {
            int y=321+i*98;
            MaterialPaint.Fill(g,new RectangleF(522,y,703,94),i==0?25:8,i==0?25:8,i==0?8:25,i==0?8:25,Theme.Container);
            Card(new RectangleF(541,y+21,52,52),Theme.PrimaryContainer,20);
            Glyph(g,glyph,567,y+47,28,Theme.OnPrimaryContainer);
            Text(label,new RectangleF(611,y+11,593,36),21,Theme.Text,true);
            Text(detail,new RectangleF(611,y+46,593,35),16,Theme.Muted);
        }
        Guide(0,"watch",L.T("Déplacer avec l’autre main","Move with your other hand"),
            L.T("Vise la montre et maintiens le grip pour la déplacer.",
                "Aim at the watch and hold the grip to move it."));
        Guide(1,"sliders",L.T("Ajuster la taille","Adjust the size"),
            L.T("Ajoute la gâchette au grip et avance ou recule la main.",
                "Hold the trigger with the grip and move your hand in or out."));
        Button("manual-fit",new RectangleF(522,539,703,55),
            EditingHand != 0 ? L.T("Reprendre le réglage","Resume adjustment")
                : L.T("Régler la position, la rotation et la taille","Adjust position, rotation and size"),
            OpenManualFit,filled:true,persist:false);
    }

    private void DrawStereoPlacement()
    {
        var stereo = vr.Stereo;
        bool ready = stereo.Ready, active = stereo.Active, saved = stereo.Saved;
        string prerequisite = Settings.Wrist == 0 ? L.T("Sélectionne un poignet pour activer la montre.","Choose a wrist to turn on the watch.") :
            !Settings.AvatarOsc ? L.T("Active la connexion OSC dans MixMic et VRChat.","Enable OSC in MixMic and VRChat.") :
            !vr.Connected ? L.T("Lance SteamVR pour commencer.","Start SteamVR to begin.") :
            !vr.PrototypeA ? L.T("Utilise un avatar équipé des repères de calibration.","Wear an avatar with calibration markers.") :
            !vr.StereoWatchRecognized ? L.T("Montre stéréo non détectée. Vérifie le profil de ton avatar et la connexion OSC.",
                "Stereo watch not detected. Check your avatar profile and OSC connection.") :
            vr.ContactState == 1 ? L.T("Port OSC 9001 indisponible.","OSC port 9001 unavailable.") :
            !vr.UsingContacts ? L.T("En attente des trois repères OSC de la montre.","Waiting for the three OSC watch points.") :
            !vr.StereoAvailable ? L.T("Montre stéréo non reconnue par OSC. Vérifie la version Unity.",
                "Stereo watch not detected over OSC. Check the Unity version.") : "";
        string title = ready ? L.T("Vérifie le cadran","Check the dial") :
            active ? L.T("Mesure en cours","Measuring") : saved ? L.T("Profil stéréo actif","Stereo profile active") :
            L.T("Calibration stéréo","Stereo calibration");
        Text(title,new RectangleF(528,207,510,51),31,Theme.Text,true);
        var badge = new RectangleF(1050,215,169,38);
        Card(badge,Theme.TertiaryContainer,19);
        Text(L.T("4 bits synchronisés","4 synced bits"),badge,16,Theme.OnTertiaryContainer,true,StringAlignment.Center);
        string description = ready ?
            L.T("Vérifie le contour sous plusieurs angles dans ton casque avant de valider.",
                "Check the outline in your headset from several angles before saving.") :
            L.T("Ferme le menu SteamVR. Garde la montre immobile au centre de ta vue, puis incline le poignet de 15° à chaque vibration.",
                "Close the SteamVR dashboard. Hold the watch still in the center of your view, then tilt your wrist 15° after each pulse.");
        Text(description,new RectangleF(529,260,686,58),17,Theme.Muted,wrap:true);
        int count = Math.Max(0, Math.Min(StereoAlignment.Required, stereo.Count));
        float step = 695f / StereoAlignment.Required;
        for (int i=0; i<StereoAlignment.Required; i++)
            Card(new RectangleF(530+step*i,332,step-7,9), i<count ? Theme.Accent : Theme.SecondaryContainer,4.5f);
        string status = prerequisite.Length>0 ? prerequisite : stereo.Status;
        if (string.IsNullOrEmpty(status)) status = L.T("Prêt pour la capture","Ready to capture");
        Text(status,new RectangleF(529,348,601,49),17,Theme.Text,true,wrap:true);
        Text(count+" / "+StereoAlignment.Required,new RectangleF(1133,348,81,49),18,Theme.Accent,true,StringAlignment.Far);
        void Metric(int i,string label,double value,string unit)
        {
            int x=526+232*i;
            MaterialPaint.Fill(g,new RectangleF(x,405,228,78),i==0?22:7,i==2?22:7,Theme.Container);
            Text(label,new RectangleF(x+16,411,201,27),15,Theme.Muted);
            Text(value<0 || double.IsInfinity(value) || double.IsNaN(value) ? "—" : value.ToString("0.##")+" "+unit,
                new RectangleF(x+15,436,201,39),23,Theme.Text,true);
        }
        Metric(0,L.T("Erreur de projection","Reprojection error"),stereo.ErrorPixels,"px");
        Metric(1,L.T("Largeur du cadran","Dial width"),stereo.WidthMm,"mm");
        Metric(2,L.T("Temps de capture","Capture time"),stereo.CaptureMs,"ms");
        Text(forgetStereo ? L.T("Effacer la calibration enregistrée pour ce profil ?","Remove this profile’s saved calibration?") :
            L.T("Images des deux yeux analysées localement pendant la calibration.",
                "Both eye images are processed locally during calibration."),
            new RectangleF(529,490,686,37),16,forgetStereo?Theme.Warning:Theme.Muted,forgetStereo);
        if (forgetStereo)
        {
            Button("keep-profile",new RectangleF(525,538,285,56),L.T("Annuler","Cancel"),()=>forgetStereo=false,persist:false);
            Button("delete-profile",new RectangleF(818,538,405,56),L.T("Effacer le profil","Remove profile"),
                ()=>{forgetStereo=false;vr.ForgetStereo(engine);},filled:true,persist:false);
        }
        else if (active)
        {
            Button("cancel-stereo",new RectangleF(525,538,285,56),L.T("Annuler","Cancel"),()=>vr.CancelStereo(),persist:false);
            Button("save-stereo",new RectangleF(818,538,405,56),L.T("Valider le calage","Save alignment"),
                ()=>{if(vr.StereoAvailable)vr.AcceptStereo(engine);},
                filled:true,enabled:ready && vr.StereoAvailable,persist:false);
        }
        else
        {
            if (saved) Button("forget-profile",new RectangleF(525,538,285,56),L.T("Oublier le profil","Forget profile"),
                ()=>forgetStereo=true,persist:false);
            Button("start-stereo",new RectangleF(saved?818:525,538,saved?405:698,56),
                saved ? L.T("Recalibrer","Recalibrate") : L.T("Démarrer la calibration","Start calibration"),
                ()=>{if(vr.StereoAvailable)vr.StartStereo();},
                filled:true,enabled:vr.StereoAvailable && prerequisite.Length==0 && EditingHand==0,persist:false);
        }
    }
}
