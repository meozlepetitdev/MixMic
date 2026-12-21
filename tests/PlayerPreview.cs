using System;
using System.Drawing;
using System.Diagnostics;
using System.Threading;
using System.IO;
namespace MixMic;

internal static class PlayerPreview
{
    static int Main()
    {
        L.Set("fr");
        using var e = new Engine("Spotify", "Steam Streaming Microphone");
        e.MicFound = e.SourceFound = e.Enabled = e.Duck = true;
        e.Volume = .64f;
        e.DuckAmount = .35f;
        using var m = new Media();
        var song = new NowPlaying {
            Title = "Les lumières du quai", Artist = "Ciel Morse", AppId = "Spotify",
            CanSeek = true, CanPrevious = true, CanNext = true, CanToggle = true,
            Duration = 208, Position = 84, At = DateTime.UtcNow
        };
        m.Now = song;
        using var perf = new Perf();
        using var panel = new Panel(e, new Vr(), m, perf);
        using var wrist = new WristView(e, m);
        Settings.ReduceMotion = true;
        panel.Update();
        wrist.Render();
        if (panel.Busy || wrist.Render()) return 1;
        song.Playing = true;
        panel.Update();
        wrist.Render();
        if (panel.Busy || wrist.Render()) return 2;
        song.Playing = false;
        panel.Update();
        wrist.Render();
        Settings.ReduceMotion = false;
        Directory.CreateDirectory("out/frames");
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < 110; i++)
        {
            long wait = 40 * i - clock.ElapsedMilliseconds;
            if (wait > 0) Thread.Sleep((int)wait);
            if (i == 9 || i == 98) song.Playing = !song.Playing;
            if (i == 25 || i == 42) e.Duck = !e.Duck;
            if (i == 56) song.Title = "Bleu satellite";
            if (i == 82) song.Title = "Les lumières du quai";
            song.At = DateTime.UtcNow;
            e.Peak = song.Playing ? .54f + .2f * (float)Math.Sin(i * .6) : 0;
            panel.Update();
            wrist.Render();
            if (i == 9 && !panel.Busy) return 3;
            using var frame = new Bitmap(1060, 450);
            using (var g = Graphics.FromImage(frame))
            {
                g.Clear(Color.FromArgb(21,22,34));
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(panel.Image, 0, 0, 800, 450);
                g.DrawImage(wrist.Image, 800, 25, 260, 400);
            }
            frame.Save("out/frames/" + i.ToString("D3") + ".png", System.Drawing.Imaging.ImageFormat.Png);
        }
        Console.WriteLine("Reduced motion and playback transitions passed.");
        return 0;
    }
}
