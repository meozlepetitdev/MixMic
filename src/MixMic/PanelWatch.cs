using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MixMic;

internal sealed partial class Panel
{
    private WristView facePreview;
    internal IslandServer IslandServer;
    internal Action DemoNotice;
    // Watch sections are peers. Only manual adjustment and diagnostics drill down.
    private static readonly (int Section, string Fr, string En)[] WatchSections = {
        (0,"Placement","Placement"), (5,"Cadran","Face"), (6,"Affichage","Display"),
        (10,"Smart Island","Smart Island"), (7,"Alertes","Alerts"), (9,"Filtres","Filters"), (8,"Sons","Sounds")
    };

    private int ParentPage => settingsPage switch { 11=>devParent, 12=>9, 4=>wallpaperParent, _=>0 };
    private int wallpaperParent;
    private void LeaveSection()
    {
        if (page == WatchTab && settingsPage == 0 && vr.Stereo.Active) vr.CancelStereo();
        if (page == 7 && settingsPage != 4) wallpaperParent = settingsPage;
        forgetStereo = false;
    }

    private string WatchCaption()
    {
        string watch = L.T("Montre", "Watch");
        if (settingsPage == 11) return watch + " · " + L.T("Diagnostic", "Diagnostics");
        if (settingsPage == 12) return watch + " · Signal VR";
        if (settingsPage == 2) return watch + " · " + L.T("Réglage manuel", "Manual fit");
        foreach (var section in WatchSections)
            if (section.Section == settingsPage) return watch + " · " + L.T(section.Fr, section.En);
        return watch;
    }

    private void DrawWatch()
    {
        if (settingsPage == 2)
        {
            if (vr.Stereo.Saved && !Settings.FreeWrist)
            {
                DrawSettingsHeader(L.T("Calibration stéréo active", "Stereo alignment active"));
                Text(L.T("Reviens au placement pour modifier ton profil.", "Return to Placement to change your profile."),
                    new RectangleF(44, 192, 1192, 70), 22, Theme.Muted);
            }
            else DrawPlacement();
            return;
        }
        if (settingsPage == 11) { DrawDevCalibration(); return; }
        if (settingsPage == 12) { DrawSignal(); return; }
        Card(new RectangleF(32, 124, 931, 53), Theme.SurfaceLow, 25);
        for (int i = 0; i < WatchSections.Length; i++)
        {
            var section = WatchSections[i];
            SectionLink("watch-section-" + section.Section, new RectangleF(32 + 133*i, 124, 133, 53),
                L.T(section.Fr, section.En), settingsPage == section.Section, () => {
                    if (section.Section == 8) OpenSounds();
                    else SettingsPage(section.Section);
                });
        }
        switch (settingsPage)
        {
        case 5: DrawWatchSettings(); break;
        case 6: DrawWearEffects(); break;
        case 7: DrawIslandSettings(); break;
        case 8: DrawSounds(); break;
        case 9: DrawWatchOptions(); break;
        case 10: DrawIslandOptions(); break;
        default: DrawWatchPlacement(); break;
        }
    }

    private void ReleaseFacePreview()
    {
        facePreview?.Dispose();
        facePreview = null;
    }

    internal void PreviewFaces()
    {
        Navigate(WatchTab, 5);
    }

    private void DrawWatchSettings()
    {
        Button("watch-restore", new RectangleF(979,124,269,53), L.T("Réinitialiser ce cadran", "Reset this face"),
            () => Settings.Faces[(int)Settings.Face] = WatchLayout.Default(Settings.Face), restRadius: 24);
        DrawFacePreview();
        DrawFaceControls();
    }

    private void DrawFacePreview()
    {
        Card(new RectangleF(32,192,319,425), Theme.SurfaceLow, 36);
        facePreview ??= new WristView(engine, media) { DisplaySample = true };
        facePreview.Lyrics = Lyrics;
        facePreview.Devices = vr.Devices;
        facePreview.SessionStart = vr.WatchSessionStart;
        facePreview.Render(DateTime.Now);
        var saved = g.Save();
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(facePreview.Image, new Rectangle(62,205,259,398));
        g.Restore(saved);
    }

    internal void PreviewEffects()
    {
        Navigate(WatchTab, 6);
    }

    private void DrawWearEffects()
    {
        SettingsToggleRow("watch-amoled", new RectangleF(979, 124, 269, 53), 0, 1, "AMOLED", "",
            Settings.WristAmoled, () => Settings.WristAmoled = !Settings.WristAmoled);
        DrawFacePreview();
        Card(new RectangleF(367,192,881,425), Theme.SurfaceLow, 36);
        Slider("wrist-light",new RectangleF(402,226,808,68),L.T("Luminosité au poignet","Wrist brightness"),
            (Settings.WristBrightness-.2f)/.8f,v=>Settings.WristBrightness=.2f+v*.8f,
            display:Math.Round(Settings.WristBrightness*100)+" %",step:1f/80);
        Text(L.T("Mode nuit","Night mode"),new RectangleF(402,312,258,41),24,Theme.Text,true);
        Text(L.T("Auto de 22 h à 7 h · Heure du PC","Auto from 10 PM to 7 AM · PC time"),new RectangleF(402,349,315,29),15,Theme.Muted);
        string[] light={ "Auto",L.T("Jour","Day"),L.T("Nuit","Night") };
        for(int i=0;i<light.Length;i++)
        {
            WatchLight option=(WatchLight)i;
            Button("light-"+i,new RectangleF(716+i*171,320,166,54),light[i],()=>Settings.Light=option,
                selected:Settings.Light==option,joinLeft:i>0,joinRight:i<2,restRadius:27);
        }
        Text(L.T("Visualiseur audio","Audio visualizer"),new RectangleF(402,396,490,42),24,Theme.Text,true);
        if (Settings.Face!=WatchFace.Music)
            Button("use-music",new RectangleF(904,397,321,42),L.T("Activer le cadran musical","Use Music face"),
                ()=>Settings.Face=WatchFace.Music,filled:true,restRadius:21);
        string[] styles={L.T("Aucun","Off"),L.T("Onde","Wave"),L.T("Spectre","Spectrum"),L.T("Orbite","Orbit")};
        for(int i=0;i<styles.Length;i++)
        {
            WatchVisual style=(WatchVisual)i;
            Button("visual-"+i,new RectangleF(390+i*210,453,205,57),styles[i],()=>Settings.Visual=style,
                selected:Settings.Visual==style,joinLeft:i>0,joinRight:i<3,restRadius:29);
        }
        string note=Settings.Visual==WatchVisual.Off ? L.T("La montre affiche la progression du morceau.","The watch shows playback progress.") :
            MotionPreferences.Reduced ? L.T("Les animations réduites figent le visualiseur.","Reduced motion pauses the visualizer.") :
            L.T("Le cadran musical analyse le son de l’application choisie, même si l’envoi au micro est coupé.",
            "The Music face analyzes the selected app even when sending to the mic is off.");
        Text(note,new RectangleF(402,522,820,38),16,Theme.Muted);
        Text(L.T("L’analyse s’arrête en veille. Avec VB-Cable, active l’envoi au micro.",
            "Analysis pauses during sleep. For VB-Cable, turn on mic send."),new RectangleF(402,555,820,32),16,Theme.Muted);
    }

    private void DrawIslandOptions()
    {
        Text("Smart Island 3.0",new RectangleF(980,124,260,52),21,Theme.Accent,true,StringAlignment.Center);
        Card(new RectangleF(44,190,1192,100),Theme.SurfaceLow,32);
        Slider("island-scale",new RectangleF(66,206,1146,68),L.T("Taille de la capsule","Island size"),
            (Settings.IslandSize-1)/.45f,v=>Settings.IslandSize=1+v*.45f,
            display:Math.Round(Settings.IslandSize*100)+" %",step:1f/45);
        SettingsToggleRow("glance-on",new RectangleF(44,298,1192,78),0,4,"Smart Glance",
            L.T("Lève le poignet pour voir la capsule. Maintiens le regard pour ouvrir la montre.",
            "Raise your wrist for the island. Keep looking to open the watch."),Settings.SmartGlance,()=>Settings.SmartGlance=!Settings.SmartGlance);
        SettingsToggleRow("live-glance",new RectangleF(44,380,1192,78),1,4,L.T("Activité en direct","Live activity"),
            L.T("Au réveil, affiche le chrono ou la musique. Touche le titre pour ouvrir la montre.",
            "On wake, show the running timer or music. Tap the title to open the watch."),
            Settings.LiveGlance,()=>Settings.LiveGlance=!Settings.LiveGlance,Settings.SmartGlance && Settings.SmartIsland);
        SettingsToggleRow("sleep-mode",new RectangleF(44,462,1192,78),2,4,L.T("Mode sommeil","Sleep mode"),
            L.T("Casque incliné pendant 45 s, la montre passe en veille. Touche-la pour la réveiller.",
            "After 45 seconds with the headset tilted, the watch sleeps. Tap to wake."),
            Settings.SleepMode,()=>Settings.SleepMode=!Settings.SleepMode);
        SettingsToggleRow("island-colors",new RectangleF(44,544,1192,78),3,4,
            L.T("Couleurs de la pochette","Album colors"),
            L.T("Les accents reprennent la pochette. Le fond de la capsule reste noir.",
            "Artwork sets the accents. The island background stays black."),
            Settings.IslandColors,()=>Settings.IslandColors=!Settings.IslandColors);
    }

    private void DrawWatchOptions()
    {
        Button("signal",new RectangleF(980,124,258,53),"Signal VR",()=>SettingsPage(12),filled:true,persist:false,restRadius:27);
        SettingsToggleRow("island-streamer",new RectangleF(44,190,1192,96),0,3,
            L.T("Mode streamer","Streamer mode"),L.T("Masque une partie des pseudos et des mentions, et cache les avatars. Le texte des messages reste visible.",
            "Partially hides usernames and mentions, and hides avatars. Message text stays visible."),
            Settings.Streamer,()=>Settings.Streamer=!Settings.Streamer);
        SettingsToggleRow("smart-dnd",new RectangleF(44,290,1192,96),1,3,
            L.T("Ne pas déranger dans VRChat","Smart DND in VRChat"),
            L.T("Pendant l’envoi de musique en VR, seuls les appels, les erreurs, les batteries faibles et les pertes de suivi restent audibles.",
            "While sending music in VR, only calls, errors, low battery and tracking losses can sound."),
            Settings.SmartDnd,()=>Settings.SmartDnd=!Settings.SmartDnd);
        SettingsToggleRow("group-messages",new RectangleF(44,390,1192,96),2,3,
            L.T("Regrouper les notifications","Group notifications"),
            L.T("Une seule ouverture et un son par rafale. Les appels et alertes urgentes restent prioritaires.",
            "One opening and sound per burst. Calls and urgent alerts keep priority."),
            Settings.GroupMessages,()=>Settings.GroupMessages=!Settings.GroupMessages);
        Card(new RectangleF(44,512,1192,96),Theme.SurfaceLow,32);
        Text(L.T("Amis VRChat","VRChat friends")+(friendCount>0?" · "+friendCount:""),new RectangleF(68,522,700,34),23,Theme.Text,true);
        Text(friendResult??L.T("Arrivées et départs · Export VRCX (CSV ou JSON) ou liste TXT.",
            "Joins and leaves · VRCX export (CSV or JSON) or TXT list."),
            new RectangleF(68,556,704,35),17,Theme.Muted);
        Button("friends",new RectangleF(784,532,190,56),L.T("Fichier…","File…"),()=>SelectFile(true),persist:false,restRadius:28);
        Button("friends-paste",new RectangleF(984,532,224,56),L.T("Coller VRCX","Paste VRCX"),()=>ImportFriends(null),filled:true,persist:false,restRadius:28);
    }

    private void DrawIslandSettings()
    {
        Button("island-test",new RectangleF(979,124,269,53),L.T("Tester au poignet","Send to watch"),
            DemoNotice,filled:true,glyph:"watch",enabled:DemoNotice!=null && Settings.SmartIsland && Settings.Wrist!=0 && vr.Connected,
            persist:false);
        SettingsToggleRow("island-on",new RectangleF(44,190,1192,102),0,4,
            L.T("Notifications au poignet","Wrist notifications"),
            L.T("La capsule annonce les morceaux. Quand la montre est ouverte, les autres alertes apparaissent en haut.",
            "The capsule announces tracks. On the open watch, notifications appear at the top."),
            Settings.SmartIsland,()=>Settings.SmartIsland=!Settings.SmartIsland);
        SettingsToggleRow("island-trackers",new RectangleF(44,296,1192,102),1,4,
            L.T("Alertes des appareils VR","VR device notifications"),
            L.T("Connexion, suivi, charge et batterie faible du casque, des manettes et des trackers.",
            "Connection, tracking, charging and low battery for your headset, controllers and trackers."),
            Settings.IslandTrackers,()=>Settings.IslandTrackers=!Settings.IslandTrackers,Settings.SmartIsland);
        string status=IslandServer?.Failed==true ? L.T("Port occupé · nouvelle tentative automatique","Port busy · retrying automatically") :
            IslandServer?.Connections>0 ? L.T("Client connecté · port 42071","Client connected · port 42071") :
            IslandServer?.Running==true ? L.T("En écoute · port 42071","Listening · port 42071") :
            L.T("Dans Equicord, règle XSOverlay sur le port 42071 et désactive Prefer UDP.",
                "In Equicord, set XSOverlay to port 42071 and turn off Prefer UDP.");
        SettingsToggleRow("island-ws",new RectangleF(44,402,1192,102),2,4,
            L.T("Discord via XSOverlay","Discord via XSOverlay"),status,Settings.IslandSocket && Settings.SmartIsland,
            ()=>Settings.IslandSocket=!Settings.IslandSocket,Settings.SmartIsland);
        string gameStatus=Settings.IslandVrChat && Settings.SmartIsland?
            (IslandServer?.GameAttached==true?L.T(" · Journal connecté"," · Log connected"):L.T(" · En attente du journal"," · Waiting for game log")):"";
        SettingsToggleRow("island-vrc",new RectangleF(44,508,1192,102),3,4,
            "VRChat"+gameStatus,friendResult??L.T("Boops, invitations et changements de monde. Importe ta liste d’amis dans Filtres.",
            "Boops, invitations, worlds and connection. Import friends under Filters."),
            Settings.IslandVrChat,()=>Settings.IslandVrChat=!Settings.IslandVrChat,Settings.SmartIsland);
    }

    private void DrawFaceControls()
    {
        Card(new RectangleF(367,192,881,425), Theme.SurfaceLow, 36);
        string Name(WatchFace face) => face switch {
            WatchFace.Music => L.T("Musical", "Music"),
            WatchFace.Analog => L.T("Analogique", "Analog"),
            WatchFace.Digital => L.T("Numérique", "Digital"),
            _ => L.T("Minimaliste", "Minimal")
        };
        for (int i = 0; i < 4; i++)
        {
            WatchFace face = (WatchFace)i;
            Button("face-"+i, new RectangleF(390+210*i,213,205,59),Name(face),() => Settings.Face = face,
                selected: Settings.Face == face, joinLeft: i > 0, joinRight: i < 3, restRadius: 30);
        }

        WatchLayout layout = Settings.Layout;
        Text(L.T("Sous le lecteur", "Below playback"), new RectangleF(396,289,314,49), 25, Theme.Text, true);
        Button("layout-lyrics",new RectangleF(748,289,232,49),L.T("Paroles", "Lyrics"), () => layout.Lyrics = true,
            selected: layout.Lyrics, joinRight:true, restRadius:25);
        Button("layout-pair",new RectangleF(985,289,240,49),L.T("Deux widgets", "Two widgets"), () => layout.Lyrics = false,
            selected: !layout.Lyrics, joinLeft:true, restRadius:25);
        if (layout.Lyrics)
        {
            SettingsToggleRow("face-lyrics", new RectangleF(390,358,835,106), 0, 1,
                L.T("Paroles en ligne", "Online lyrics"),
                L.T("Recherche des paroles sur LRCLIB. Touche la phrase pour l’agrandir.", "Look up lyrics on LRCLIB. Tap a synced line to expand it."),
                Settings.Lyrics, () => {
                    Settings.Lyrics = !Settings.Lyrics;
                    if (Lyrics != null) { Lyrics.Enabled = Settings.Lyrics; Lyrics.Wake(); }
                });
        }
        else
        {
            for (int row = 0; row < 2; row++)
            {
                bool left = row == 0;
                int y = 357 + row * 60;
                Text(left ? L.T("Gauche","Left") : L.T("Droite","Right"),new RectangleF(396,y,110,51),18,Theme.Muted,true);
                for (int i = 0; i < 4; i++)
                {
                    WatchWidget widget = (WatchWidget)i;
                    Button("widget-"+row+"-"+i,new RectangleF(511+180*i,y,174,51),WatchLayout.Name(widget),
                        () => layout.Choose(left,widget), selected: (left ? layout.Left : layout.Right) == widget,
                        joinLeft: i>0,joinRight:i<3,restRadius:26);
                }
            }
        }
        Text(L.T("Horloge","Clock"),new RectangleF(397,481,146,53),21,Theme.Text,true);
        for(int i=0;i<4;i++)
        {
            int style=i;
            var box=new RectangleF(509+180*i,478,175,66);
            Button("clock-"+i,box,"",()=>Settings.ClockStyle=style,selected:Settings.ClockStyle==style,
                joinLeft:i>0,joinRight:i<3,restRadius:31);
            Color ink=style==Settings.ClockStyle?Theme.OnAccent:Theme.OnSecondaryContainer;
            WristNumerals.Draw(g,"12:48",box.X+87,box.Y+21,33,.88f,ink,ink,style);
            Text(WristNumerals.Names[i],new RectangleF(box.X+24,box.Y+39,144,21),14,ink,true);
        }
        SettingsToggleRow("smart-wrist", new RectangleF(390,551,835,56),0,1,
            L.T("Réveil et veille intelligents", "Smart wake and sleep"),
            "",
            Settings.SmartWrist, () => Settings.SmartWrist = !Settings.SmartWrist);
    }
}
