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
            new VrDeviceStatus("Gauche", 62), new VrDeviceStatus("Droite", 77) };
        var date = new DateTime(2026,12,21,21,38,0);
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        using var html = new StreamWriter(Path.Combine(dir, "Montre-1.10.0.html"));
        html.Write(File.ReadAllText("tests/WristMotionPreview.html"));
        long start = Stopwatch.Frequency;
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
        html.WriteLine("]; init(" + wakeFrames + ");</script>");
        Console.WriteLine(frameCount + " frames, average raster time " + (cost/frameCount).ToString("F2") + " ms");
        using var perf = new Perf();
        using var panel = new Panel(e, new Vr(), m, perf);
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
