using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
namespace MixMic;

internal static class WristLyricsPreview
{
    static void Main()
    {
        L.Set("fr");
        Settings.Lyrics = true;
        Settings.Face = WatchFace.Music;
        Settings.Layout.Lyrics = true;
        Settings.IslandColors = true;
        Settings.Visual = WatchVisual.Wave;
        Settings.Light = WatchLight.Day;
        Settings.ReduceMotion = false;
        Settings.LyricFlow = false;
        using var e = new Engine("Spotify", "Steam Streaming Microphone");
        e.MicFound = e.Enabled = e.SourceFound = true;
        using var m = new Media();
        using (var artwork = new Bitmap(160,160))
        {
            using var paint = Graphics.FromImage(artwork);
            paint.SmoothingMode = SmoothingMode.AntiAlias;
            using var sky = new LinearGradientBrush(new Point(0,0), new Point(50,160),
                Color.FromArgb(53,37,145), Color.FromArgb(255,154,144));
            paint.FillRectangle(sky,0,0,160,160);
            using var sun = new SolidBrush(Color.FromArgb(255,249,245));
            paint.FillEllipse(sun,60,25,78,78);
            using var hill = new SolidBrush(Color.FromArgb(67,46,142));
            paint.FillEllipse(hill,36,81,224,145);
            hill.Color = Color.FromArgb(26,22,82);
            paint.FillEllipse(hill,-138,71,244,171);
            paint.FillRectangle(hill,0,110,160,50);
            for(int j=0;j<6;j++) paint.FillRectangle(sky,70+j*4,111+j*8,67-9*j,4);
            m.SetCover(Media.Rounded(artwork));
        }
        m.Now = new NowPlaying { Title = "Les lumières du quai", Artist = "Ciel Morse", AppId = "Spotify",
            Playing = true, CanToggle = true, CanPrevious = true, CanNext = true, Duration = 208 };
        using var l = new Lyrics(m);
        l.Current = new LyricsSet { Source="LRC", Key = Lyrics.TrackKey(m.Now), State = LyricsSet.Synced,
            Lines = LyricsSet.ParseLrc(@"[01:17.00]Au bout de la nuit
[01:21.00]<01:21.00>On <01:21.30>quitte <01:21.65>le <01:21.87>der<01:22.12>nier <01:22.42>train
[01:23.00]<01:23.00>La <01:23.20>ville <01:23.50>respire <01:24.06>sous <01:24.34>nos <01:24.55>pas<01:24.94>
[01:25.00]<01:25.00>Et <01:25.19>le <01:25.32>vent <01:25.76>ramène <01:26.25>l’écho<01:26.95>
[01:27.00]<01:27.00>Les <01:27.22>lumières <01:28.30>du <01:28.50>quai<01:28.98>
[01:29.00]Au bout de la nuit") };
        l.Current.Lines[2].SecondVoice=true;
        using var face = new WristView(e,m);
        using var words = new WristView(e,m);
        face.Lyrics = words.Lyrics = l;
        face.Devices = new[] { new VrDeviceStatus("Casque", 84, isHeadset:true) };
        words.PreviewScreen("words");
        var now = new DateTime(2026,12,15,21,38,0);
        using var frame = new Bitmap(928,704);
        using var g = Graphics.FromImage(frame);
        Directory.CreateDirectory("out/lyrics");
        long renderTicks=0;
        int partial=0;
        for (int i = 0; i < 160; i++)
        {
            long tick = Stopwatch.Frequency + i * Stopwatch.Frequency / 25;
            double pos = 81.36 + i / 25.0;
            if (i == 0) { face.RenderFrame(now, tick, true,pos); words.RenderFrame(now,tick,true,pos); }
            long start = Stopwatch.GetTimestamp();
            face.RenderFrame(now,tick,false,pos);
            bool redraw=words.RenderFrame(now,tick,false,pos);
            renderTicks += Stopwatch.GetTimestamp()-start;
            if(redraw && words.DirtyPixels.Height<200)partial++;
            g.Clear(Color.FromArgb(10,9,18));
            g.DrawImageUnscaled(face.Image,32,32);
            g.DrawImageUnscaled(words.Image,480,32);
            frame.Save($"out/lyrics/{i:D3}.png", ImageFormat.Png);
        }
        if(partial<60)throw new Exception("Expected partial paints for timed syllables.");
        using(var perf=new Perf())
        using(var panel=new Panel(e,new Vr(),m,perf){Lyrics=l})
        {
            m.Now.Playing=false;
            m.Now.Position=83.94;
            typeof(Panel).GetMethod("Navigate",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)
                .Invoke(panel,new object[]{8,0});
            do{panel.Update();}while(panel.Busy);
            panel.Image.Save("out/lyrics-pc.png",ImageFormat.Png);
            var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
            foreach(string field in new[]{"lyricOptions","lyricSync","micStudio"})
            {
                if(field=="micStudio")typeof(Panel).GetMethod("Navigate",flags).Invoke(panel,new object[]{4,0});
                typeof(Panel).GetField(field,flags).SetValue(panel,true);
                do{panel.Update();}while(panel.Busy);
                panel.Image.Save("out/"+field+".png",ImageFormat.Png);
            }
            m.Now.Playing=true;
        }
        long end = 9*Stopwatch.Frequency;
        words.RenderFrame(now,end,true,82.04);
        if(words.IsAnimating || words.RenderFrame(now,end+1,true,82.08))
            throw new Exception("Reduced motion must stay still between syllables.");
        if(!words.RenderFrame(now,end+2,true,82.18))
            throw new Exception("Reduced motion must still advance to the next syllable.");
        m.Now.Playing=false;
        words.RenderFrame(now,end+3,false,82.17);
        end+=Stopwatch.Frequency;
        words.RenderFrame(now,end,false,82.17);
        if(words.IsAnimating || words.RenderFrame(now,end+1,false,82.17))
            throw new Exception("Paused lyrics should not keep rendering.");
        m.Now.Playing=true;
        foreach(int level in new[]{0,1,2})
        {
            words.RenderPressure=level;
            end+=Stopwatch.Frequency;
            int painted=0;
            long start=Stopwatch.GetTimestamp();
            for(int i=0;i<100;i++)
                if(words.RenderFrame(now,end+i*Stopwatch.Frequency/100,false,87.23+i*.01))painted++;
            double elapsed=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;
            Console.WriteLine($"Guardian {level}, sustained word: {painted} repaints/100, {elapsed:F1} ms total");
            if(level==2 && (painted>3 || words.IsAnimating))throw new Exception("Guardian should step between words under pressure");
        }
        if(!words.RenderFrame(now,end+Stopwatch.Frequency*11/10,false,88.36))
            throw new Exception("Guardian must retain the next word");
        Console.WriteLine($"160 frames, {partial} partial lyric redraws, {1000.0*renderTicks/Stopwatch.Frequency/160:F2} ms per pair.");
    }
}
