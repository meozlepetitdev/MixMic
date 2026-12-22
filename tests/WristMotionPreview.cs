using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;

namespace MixMic;

// Offscreen preview of actual watch frames. Does not start audio or SteamVR.
internal static class WristMotionPreview
{
    static void Main()
    {
        L.Set("fr");
        Settings.WristAmoled = true;
        Settings.Wrist = 1;
        Settings.SmartGlance = false;
        Settings.Light = WatchLight.Day;
        Settings.ReduceMotion = false;
        using var e = new Engine("Spotify", Engine.DefaultDevice);
        e.MicFound = e.SourceFound = e.Enabled = true;
        using var m = new Media();
        m.Now = new NowPlaying { Title = "Les lumières du quai", Artist = "Ciel Morse",
            AppId = "Spotify", Playing = true, Duration = 208, CanNext = true, CanPrevious = true, CanToggle = true };
        Settings.Lyrics = true;
        using var lyrics = new Lyrics(m);
        lyrics.Current = new LyricsSet { Key = Lyrics.TrackKey(m.Now), State = LyricsSet.Synced,
            Lines = LyricsSet.ParseLrc("[01:21.00]Les fenêtres éteintes\n[01:23.00]<01:23.00>La ville <01:24.50>respire <01:25.80>sous nos pas\n[01:27.00]Et le vent ramène l’écho\n[01:30.00]Les lumières du quai") };
        using var view = new WristView(e, m) { Lyrics = lyrics };
        view.Devices = new[] { new VrDeviceStatus("Casque", 84, isHeadset:true),
            new VrDeviceStatus("Gauche", 62) { Slot = BodySlot.LeftHand },
            new VrDeviceStatus("Droite", 77) { Slot = BodySlot.RightHand },
            new VrDeviceStatus("Tracker 1", 42) { Tracker = true, Serial = "demo:1", Slot = BodySlot.Waist, MinutesLeft = 145 },
            new VrDeviceStatus("Tracker 2", 73) { Tracker = true, Serial = "demo:2", Slot = BodySlot.LeftFoot, MinutesLeft = 260 } };
        var date = new DateTime(2026,12,21,21,38,0);
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        using var html = new StreamWriter(Path.Combine(dir, "Montre-1.11.0.html"));
        html.Write(File.ReadAllText("tests/WristMotionPreview.html"));
        long start = Stopwatch.Frequency * 5400;
        view.SessionStart = start - 4920 * Stopwatch.Frequency;
        long At(double t) => start + (long)Math.Round(t * Stopwatch.Frequency);
        double cost = 0;
        int frameCount = 0;
        var opacity = new MotionSpring(0);
        void Frame(double t, string save = null, double position = 84)
        {
            long before = Stopwatch.GetTimestamp();
            view.RenderFrame(date.AddSeconds(t), At(t), false, position);
            cost += (Stopwatch.GetTimestamp()-before)*1000.0/Stopwatch.Frequency;
            frameCount++;
            if(save != null) view.Image.Save(Path.Combine(dir, save + ".png"), ImageFormat.Png);
            using var png = new MemoryStream();
            view.Image.Save(png, ImageFormat.Png);
            opacity.Advance(At(t));
            int alpha = Math.Min(100, Math.Max(0, (int)Math.Round(opacity.Value * 100)));
            html.WriteLine("[" + alpha + ",'data:image/png;base64," + Convert.ToBase64String(png.GetBuffer(),0,(int)png.Length) + "'],");
        }
        view.OnVisible(341,true,start,false);
        opacity.Retarget(1,MotionTokens.WearEffectsDefault,start);
        for(int i=0;i<=300;i++) Frame(i/30.0, i==186 ? "dial" : i==240 ? "intro" : i==300 ? "amoled" : null);
        view.OnVisible(341,true,At(11),false);
        opacity.Snap(0);
        opacity.Retarget(1,MotionTokens.WearEffectsDefault,At(11));
        int wakeFrames = (int)Math.Round(WristView.WakeSeconds * 60);
        for(int i=0;i<=wakeFrames;i++) Frame(11+i/60.0);
        for(int i=0;i<=120;i++)
        {
            view.Hover = i >= 8 && i < 32 ? "mic" : i >= 48 && i < 78 ? "play" : i >= 88 && i < 113 ? "send" : "";
            view.Pressed = (i >= 14 && i < 18) || (i >= 55 && i < 59) || (i >= 94 && i < 98) ? view.Hover : "";
            e.VoiceMuted = i >= 14;
            m.Now.Playing = i < 55;
            e.Enabled = i < 94;
            Frame(12+i/30.0, null, 84 + Math.Min(i,55)/30.0);
        }
        using var perf = new Perf();
        var vr = new Vr { Devices = view.Devices };
        using var panel = new Panel(e, vr, m, perf) { Lyrics = lyrics };
        m.Now.Playing = true;
        e.VoiceMuted = false;
        e.Enabled = true;
        view.Hover = view.Pressed = "";
        using var sheet = new Bitmap(1248, 564);
        using var canvas = Graphics.FromImage(sheet);
        canvas.Clear(Color.FromArgb(22,22,32));
        canvas.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        canvas.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var font = new Font("Segoe UI", 22, FontStyle.Bold, GraphicsUnit.Pixel);
        using var center = new StringFormat { Alignment = StringAlignment.Center };
        string[] labels = { "Musical", "Analogique", "Numérique", "Minimaliste" };
        foreach (WatchFace face in Enum.GetValues(typeof(WatchFace)))
        {
            Settings.Face = face;
            int index = (int)face;
            double time = 18 + index * 2;
            if (index > 0)
            {
                view.OnVisible(341,true,At(time),false);
                opacity.Snap(0);
                opacity.Retarget(1,MotionTokens.WearEffectsDefault,At(time));
                for(int i=0;i<=wakeFrames;i++) Frame(time+i/60.0);
            }
            view.RenderFrame(date, At(time+1), true, 84);
            view.Image.Save(Path.Combine(dir,"face-" + face + ".png"), ImageFormat.Png);
            canvas.DrawImage(view.Image, 13 + index * 312, 28, 286, 440);
            canvas.DrawString(labels[index], font, Brushes.White, 156 + index * 312, 491, center);
        }
        sheet.Save(Path.Combine(dir,"Cadrans-1.11.0.png"), ImageFormat.Png);
        Settings.Face=WatchFace.Music;
        Settings.SmartGlance=true;
        view.OnVisible(341,true,At(30),false);
        opacity.Snap(1);
        int firstGlance=frameCount;
        var stereo=new float[3200];
        for(int i=0;i<=240;i++)
        {
            double sec=i/30.0;
            Settings.Visual=i<100 ? WatchVisual.Wave : i<157 ? WatchVisual.Spectrum : WatchVisual.Orbit;
            Settings.Light=i>=157 ? WatchLight.Night : WatchLight.Day;
            // Drive the real stereo analyzer with known tones in the preview only.
            for(int j=0;j<stereo.Length/2;j++)
            {
                double phase=j*2*Math.PI/48000, sample=0;
                for(int k=0;k<16;k++)
                    sample+=Math.Sin(phase*100*Math.Pow(1.37,k))*(.03+.029*Math.Sin(8*sec+.65*k));
                stereo[j*2]=stereo[j*2+1]=(float)sample;
            }
            e.WatchAudio.Request();
            e.WatchAudio.Push(stereo,stereo.Length);
            if(i==203)view.SetExpanded(false,At(30+sec),false);
            Frame(30+sec,i switch { 10=>"vr-capsule",28=>"vr-opening",36=>"vr-arrival",80=>"vr-wave",
                134=>"vr-spectrum",188=>"vr-orbit",240=>"vr-closed",_=>null },84+sec);
        }
        html.WriteLine("]; init(" + wakeFrames + ","+firstGlance+");</script>");
        canvas.Clear(Color.FromArgb(22,22,32));
        string[] nativeCaptions={"Smart Glance","Onde","Spectre","Orbite · Nuit"};
        string[] nativeShots={"vr-capsule","vr-wave","vr-spectrum","vr-orbit"};
        for(int j=0;j<4;j++)
        {
            using var shot=new Bitmap(Path.Combine(dir,nativeShots[j]+".png"));
            canvas.DrawImage(shot,13+j*312,28,286,440);
            canvas.DrawString(nativeCaptions[j],font,Brushes.White,156+j*312,491,center);
        }
        sheet.Save(Path.Combine(dir,"Montre-VR.png"),ImageFormat.Png);
        Settings.Visual=WatchVisual.Wave;
        Settings.Light=WatchLight.Day;
        Console.WriteLine(frameCount + " frames, average raster time " + (cost/frameCount).ToString("F2") + " ms");
        view.PreviewScreen("batteries");
        view.Render(date);
        view.Image.Save(Path.Combine(dir,"tracker-runtime.png"), ImageFormat.Png);
        var normal = view.Devices;
        view.Devices = (VrDeviceStatus[])normal.Clone();
        view.Devices[3] = normal[3].WithSignal(TrackerState.Lost);
        view.Devices[4] = normal[4].WithSignal(TrackerState.Disconnected);
        view.Render(date);
        view.Image.Save(Path.Combine(dir,"tracker-signal.png"), ImageFormat.Png);
        view.PreviewScreen("body");
        view.Render(date);
        view.Image.Save(Path.Combine(dir,"tracker-body.png"), ImageFormat.Png);
        view.PreviewScreen("alerts");
        view.Render(date);
        view.Image.Save(Path.Combine(dir,"tracker-alerts.png"), ImageFormat.Png);
        view.Devices = normal;
        Settings.Face = WatchFace.Digital;
        panel.PreviewFaces();
        do { panel.Update(); } while (panel.Busy);
        panel.Image.Save(Path.Combine(dir, "faces-settings.png"), ImageFormat.Png);
        Settings.Face = WatchFace.Music;
        m.Now.At = DateTime.UtcNow;
        m.Now.Position = 84;
        panel.PreviewEffects();
        do { panel.Update(); } while (panel.Busy);
        panel.Image.Save(Path.Combine(dir,"vr-effects.png"),ImageFormat.Png);
        panel.PreviewAppearance(false);
        do { panel.Update(); } while (panel.Busy);
        panel.Image.Save(Path.Combine(dir, "amoled-settings.png"), ImageFormat.Png);
        panel.PreviewAppearance(true);
        do { panel.Update(); } while (panel.Busy);
        panel.Image.Save(Path.Combine(dir, "placement-pc.png"), ImageFormat.Png);
        view.Hover = view.Pressed = "";
        view.PreviewScreen("adjust");
        view.Render(date);
        view.Image.Save(Path.Combine(dir, "placement-vr.png"), ImageFormat.Png);
        L.Set("en");
        view.PreviewScreen("adjust");
        view.Render(date);
        view.Image.Save(Path.Combine(dir, "placement-vr-en.png"), ImageFormat.Png);
    }
}
