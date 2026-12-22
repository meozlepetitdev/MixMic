using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MixMic;

internal sealed partial class Panel
{
    private WristView facePreview;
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
        DrawSettingsHeader(L.T("Affichage de la montre","Watch display"));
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
            L.T("Une capsule s’ouvre après 0,7 s. Touchez l’heure du lecteur pour la replier.",
                "A compact clock opens after 0.7 s. Tap the music clock to fold it back."),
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
        SettingsToggleRow("smart-wrist", new RectangleF(390,491,835,100),0,1,
            L.T("Réveil et veille intelligents", "Smart wake and sleep"),
            L.T("Levez le poignet et regardez le cadran. Détournez la tête pour le masquer.",
                "Raise your wrist and face the watch. Turn your head away to hide it."),
            Settings.SmartWrist, () => Settings.SmartWrist = !Settings.SmartWrist);
    }
}
