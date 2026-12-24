using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MixMic;

internal sealed partial class Panel
{
    private WristView facePreview;
    internal IslandServer IslandServer;
    internal Action DemoNotice;
    private int ParentPage=>settingsPage switch { 10=>9,9=>7,8=>7,7=>6,6=>5,4=>1,_=>0 };
    private void ReleaseFacePreview()
    {
        facePreview?.Dispose();
        facePreview = null;
    }

    internal void PreviewFaces()
    {
        Navigate(7);
        SettingsPage(5);
    }

    private void DrawWatchSettings()
    {
        DrawSettingsHeader(L.T("Cadrans et widgets", "Faces and widgets"));
        Button("wear-effects",new RectangleF(628,125,325,48),L.T("Affichage et visualiseur", "Display and visualizer"),
            () => SettingsPage(6),filled:true,glyph:"watch",restRadius:24,persist:false);
        Button("watch-restore", new RectangleF(963,125,280,48), L.T("Réinitialiser ce cadran", "Reset this face"),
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
        Navigate(7);
        SettingsPage(6);
    }

    private void DrawWearEffects()
    {
        DrawSettingsHeader(L.T("Affichage","Watch display"));
        Button("island-settings",new RectangleF(467,125,179,48),"Smart Island",()=>SettingsPage(7),
            filled:true,restRadius:24,persist:false);
        string[] hands={L.T("Arrêt","Off"),L.T("Gauche","Left"),L.T("Droite","Right")};
        Text(L.T("Poignet","Wrist"),new RectangleF(657,125,124,48),19,Theme.Muted,true);
        for(int i=0;i<3;i++)
        {
            int hand=i;
            Button("wear-hand-"+i,new RectangleF(778+157*i,125,152,48),hands[i],()=>Settings.Wrist=hand,
                selected:Settings.Wrist==hand,joinLeft:i>0,joinRight:i<2,restRadius:24);
        }
        DrawFacePreview();
        Card(new RectangleF(367,192,881,425), Theme.SurfaceLow, 36);
        SettingsToggleRow("glance",new RectangleF(390,210,835,90),0,1,"Smart Glance",
            L.T("Au réveil, la capsule s’ouvre après 0,7 s de regard ou au toucher.",
                "On wake, the capsule expands after 0.7 s of gaze or a tap."),
            Settings.SmartGlance,()=> Settings.SmartGlance=!Settings.SmartGlance);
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
        Text(L.T("L’analyse s’arrête en veille. Avec VB-Cable, activez l’envoi au micro.",
            "Analysis pauses during sleep. For VB-Cable, turn on mic send."),new RectangleF(402,555,820,32),16,Theme.Muted);
    }

    private void DrawIslandOptions()
    {
        DrawSettingsHeader("Smart Island 2.0");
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
        string auto=vr.AutoHand switch {
            1=>L.T(" · Auto gauche"," · Auto left"),2=>L.T(" · Auto droite"," · Auto right"),_=>""};
        SettingsToggleRow("avatar-osc",new RectangleF(44,544,1192,78),3,4,L.T("Montre sur l’avatar · OSC","Avatar watch · OSC")+auto,
            vr.AutoHand!=0 ? L.T("Ajustez au grip de l’autre main. Micro coupé, musique selon le profil, alerte anonyme, charge et réveil sont publics.",
            "Adjust with the opposite grip. Shares mute, music if supported, anonymous alerts, charging and wake.") :
            L.T("Détecte Auto, sinon utilise le calage manuel. Partage pose Live, micro coupé, niveau, teinte, alerte anonyme et charge.",
            "Detects Auto, otherwise uses manual placement. Shares Live pose, mute, level, color, anonymous alert and charge."),
            Settings.AvatarOsc,()=>Settings.AvatarOsc=!Settings.AvatarOsc);
    }

    private void DrawWatchOptions()
    {
        DrawSettingsHeader(L.T("Préférences de la montre","Watch preferences"));
        Button("island2",new RectangleF(909,123,329,52),"Smart Island 2.0",()=>SettingsPage(10),persist:false,restRadius:26);
        Card(new RectangleF(44,190,1192,100),Theme.SurfaceLow,32);
        Slider("wrist-light",new RectangleF(66,206,1146,68),L.T("Luminosité au poignet","Wrist brightness"),
            (Settings.WristBrightness-.2f)/.8f,v=>Settings.WristBrightness=.2f+v*.8f,
            display:Math.Round(Settings.WristBrightness*100)+" %",step:1f/80);
        SettingsToggleRow("smart-dnd",new RectangleF(44,302,1192,96),0,2,
            L.T("Ne pas déranger en VRChat","Smart DND in VRChat"),
            L.T("Pendant l’envoi de musique en VR, seuls les appels, les erreurs, les batteries faibles et les pertes de suivi restent audibles.",
            "While sending music in VR, only calls, errors, low battery and tracking losses can sound."),
            Settings.SmartDnd,()=>Settings.SmartDnd=!Settings.SmartDnd);
        SettingsToggleRow("group-messages",new RectangleF(44,402,1192,96),1,2,
            L.T("Regrouper les messages Discord","Group Discord messages"),
            L.T("Même expéditeur et même salon pendant six secondes. Une seule sonnerie, le compteur et le dernier message.",
            "Same sender and channel within six seconds. One sound, a count and the latest message."),
            Settings.GroupMessages,()=>Settings.GroupMessages=!Settings.GroupMessages);
        Card(new RectangleF(44,512,1192,96),Theme.SurfaceLow,32);
        Text(L.T("Amis VRChat","VRChat friends"),new RectangleF(68,522,700,34),23,Theme.Text,true);
        Text(friendResult??L.T("Utiliser une liste locale pour les arrivées et les départs.","Use a local list for arrivals and departures."),
            new RectangleF(68,556,780,35),17,Theme.Muted);
        Button("friends",new RectangleF(912,532,296,56),L.T("Importer mes amis","Import friends"),()=>SelectFile(true),persist:false,restRadius:28);
    }

    private void DrawIslandSettings()
    {
        DrawSettingsHeader("Smart Island");
        Button("watch-options",new RectangleF(416,123,238,52),L.T("Préférences","Preferences"),()=>SettingsPage(9),persist:false,restRadius:26);
        Button("chimes",new RectangleF(662,123,229,52),L.T("Sons et vibrations","Sounds and vibration"),OpenSounds,persist:false,restRadius:26);
        Button("island-test",new RectangleF(899,123,340,52),L.T("Tester au poignet","Send to watch"),
            DemoNotice,filled:true,glyph:"watch",enabled:DemoNotice!=null && Settings.SmartIsland && Settings.Wrist!=0 && vr.Connected,
            persist:false);
        SettingsToggleRow("island-on",new RectangleF(44,186,1192,70),0,6,
            L.T("Notifications au poignet","Wrist notifications"),
            L.T("La capsule annonce le morceau. Sur le cadran ouvert, les alertes occupent le haut de la montre.",
            "The capsule announces tracks. On the open watch, notifications appear at the top."),
            Settings.SmartIsland,()=>Settings.SmartIsland=!Settings.SmartIsland);
        SettingsToggleRow("island-colors",new RectangleF(44,260,1192,70),1,6,
            L.T("Couleurs de la pochette","Album colors"),
            L.T("La pochette colore les accents. Smart Island garde son fond noir AMOLED, même en mode nuit.",
            "Artwork sets the accents. Smart Island stays AMOLED black, even in night mode."),
            Settings.IslandColors,()=>Settings.IslandColors=!Settings.IslandColors);
        SettingsToggleRow("island-trackers",new RectangleF(44,334,1192,70),2,6,
            L.T("Alertes des appareils VR","VR device notifications"),
            L.T("Connexion, suivi, charge et batterie faible du casque, des manettes et des trackers.",
            "Connection, tracking, charging and low battery for your headset, controllers and trackers."),
            Settings.IslandTrackers,()=>Settings.IslandTrackers=!Settings.IslandTrackers,Settings.SmartIsland);
        string status=IslandServer?.Failed==true ? L.T("Port occupé · nouvelle tentative automatique","Port busy · retrying automatically") :
            IslandServer?.Connections>0 ? L.T("Client connecté · port 42071","Client connected · port 42071") :
            IslandServer?.Running==true ? L.T("En écoute · port 42071","Listening · port 42071") :
            L.T("Dans Equicord, règle XSOverlay sur le port 42071 et désactive Prefer UDP.",
                "In Equicord, set XSOverlay to port 42071 and turn off Prefer UDP.");
        SettingsToggleRow("island-ws",new RectangleF(44,408,1192,70),3,6,
            L.T("Discord via XSOverlay","Discord via XSOverlay"),status,Settings.IslandSocket && Settings.SmartIsland,
            ()=>Settings.IslandSocket=!Settings.IslandSocket,Settings.SmartIsland);
        string gameStatus=Settings.IslandVrChat && Settings.SmartIsland?
            (IslandServer?.GameAttached==true?L.T(" · Journal connecté"," · Log connected"):L.T(" · En attente du journal"," · Waiting for game log")):"";
        SettingsToggleRow("island-vrc",new RectangleF(44,482,1192,70),4,6,
            "VRChat"+gameStatus,friendResult??L.T("Boops, invitations, mondes et connexion. Amis via TXT, un pseudo ou ID par ligne.",
            "Boops, invitations, worlds and connection. Friends via TXT, one name or ID per line."),
            Settings.IslandVrChat,()=>Settings.IslandVrChat=!Settings.IslandVrChat,Settings.SmartIsland);
        SettingsToggleRow("island-streamer",new RectangleF(44,556,1192,70),5,6,
            L.T("Mode streamer","Streamer mode"),L.T("Masque une partie des pseudos et des mentions, et cache les avatars. Le texte des messages reste visible.",
            "Partially hides usernames and mentions, and hides avatars. Message text stays visible."),
            Settings.Streamer,()=>Settings.Streamer=!Settings.Streamer);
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
                L.T("Recherche des paroles sur LRCLIB. Touchez la phrase pour l’agrandir.", "Look up lyrics on LRCLIB. Tap a synced line to expand it."),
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
