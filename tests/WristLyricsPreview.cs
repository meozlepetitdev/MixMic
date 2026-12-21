using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
namespace MixMic;

internal static class WristLyricsPreview
{
    static void Main()
    {
        L.Set("fr");
        Settings.Lyrics = true;
        using var e = new Engine("Spotify", "Steam Streaming Microphone");
        e.MicFound = e.Enabled = e.SourceFound = true;
        using var m = new Media();
        m.Now = new NowPlaying { Title = "Les lumières du quai", Artist = "Ciel Morse", AppId = "Spotify",
            Playing = true, CanToggle = true, CanPrevious = true, CanNext = true, Duration = 208 };
        using var l = new Lyrics(m);
        l.Current = new LyricsSet { Key = Lyrics.TrackKey(m.Now), State = LyricsSet.Synced,
            Lines = LyricsSet.ParseLrc(@"[01:17.00]Au bout de la nuit
[01:21.00]<01:21.00>On quitte <01:21.60>le dernier <01:22.40>train
[01:23.00]<01:23.00>La ville <01:23.60>respire <01:24.28>sous nos pas
[01:25.00]<01:25.00>Et le vent <01:25.60>ramène <01:26.32>l’écho
[01:27.00]Les lumières du quai
[01:29.00]Au bout de la nuit") };
        using var face = new WristView(e,m);
        using var words = new WristView(e,m);
        face.Lyrics = words.Lyrics = l;
        face.Devices = new[] { new VrDeviceStatus("Casque", 84, isHeadset:true) };
        words.PreviewScreen("words");
        var pointer = new WristPointer();
        var now = new DateTime(2026,12,15,21,38,0);
        using var frame = new Bitmap(852,640);
        using var g = Graphics.FromImage(frame);
        Directory.CreateDirectory("out/lyrics");
        for (int i = 0; i < 160; i++)
        {
            long tick = Stopwatch.Frequency + i * Stopwatch.Frequency / 25;
            double pos = 81.36 + i / 25.0;
            if (i == 0) { face.RenderFrame(now, tick, true,pos); words.RenderFrame(now,tick,true,pos); }
            var ray = Pose.RotX(0, .018f, -.009f, .3f);
            pointer.Update(face, 2, ray, 1, true, default, out face.Hover);
            face.RenderFrame(now,tick,false,pos);
            words.RenderFrame(now,tick,false,pos);
            g.Clear(Color.FromArgb(8,9,16));
            g.DrawImageUnscaled(face.Image,0,0);
            g.DrawImageUnscaled(words.Image,436,0);
            frame.Save($"out/lyrics/{i:D3}.png", ImageFormat.Png);
        }
    }
}
