using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace MixMic;

internal static class IslandPreview
{


    private static void Main()
    {
        L.Set("fr");
        Settings.Wrist=1;
        Settings.IslandSound=false;
        Settings.Theme="orchid";
        Settings.WristAmoled=false;
        Settings.SmartGlance=Settings.SmartIsland=Settings.IslandTrackers=Settings.IslandColors=true;
        Settings.BatteryAlertsEnabled=true;
        Settings.BatteryAlert=15;
        Settings.Light=WatchLight.Day;
        Settings.Face=WatchFace.Music;
        Settings.Visual=WatchVisual.Wave;
        Settings.ReduceMotion=false;
        using var engine=new Engine("Spotify",Engine.DefaultDevice);
        using var media=new Media();
        var feed=new IslandFeed();
        using var view=new WristView(engine,media){Inbox=feed};
        var dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"island");
        Directory.CreateDirectory(dir);
        var date=new DateTime(2026,12,22,21,38,0);
        const int fps=36;
        long At(double t)=>(long)Math.Round((360+t)*Stopwatch.Frequency);
        void Play(int i)
        {
            using var cover=Fixtures.DemoSleeves.Sleeve(i);
            cover.Save(Path.Combine(dir,"art"+i+".png"),ImageFormat.Png);
            media.SetCover(Media.Rounded(cover));
            media.Now=new NowPlaying { At=DateTime.UtcNow,Position=64,Title=new[]{"Sillage","Soleil rouge","Après la pluie"}[i],
                Artist=new[]{"Onde Lunaire","Mira Sol","Nami Bleu"}[i],AppId="Spotify",Playing=true,Duration=221,CanToggle=true };
        }
        void Devices(int level,TrackerState state)
        {
            view.Devices=new[] {
                new VrDeviceStatus("Casque",87,isHeadset:true),
                new VrDeviceStatus("Tracker 1",level){Tracker=true,Index=3,Serial="preview-A",Slot=BodySlot.LeftFoot,MinutesLeft=23},
                new VrDeviceStatus("Tracker 2",54){Tracker=true,Index=4,Serial="preview-B",Slot=BodySlot.Waist,Signal=state}
            };
        }
        Play(0);
        Devices(19,TrackerState.Normal);
        view.SetExpanded(false,At(0),true);
        using var html=new StreamWriter(Path.Combine(dir,"frames.txt"));
        using var crop=new Bitmap(416,224);
        using var canvas=Graphics.FromImage(crop);
        canvas.CompositingMode=CompositingMode.SourceCopy;
        var samples=new float[2048];
        double cost=0;
        int renders=0;
        int[] posters={13,74,225,412,603,780,930};
        for(int i=0;i<fps*28;i++)
        {
            double sec=i/(double)fps;
            long now=At(sec);
            if(i==fps)Play(1);
            if(i==fps*3)feed.Extend(now);
            if(i==fps*5)Play(2);
            if(i==fps*9)Devices(12,TrackerState.Normal);
            if(i==fps*15)Devices(12,TrackerState.Lost);
            if(i==fps*20)Devices(12,TrackerState.Normal);
            if(i==fps*23)feed.Post(IslandNotice.Parse("{\"target\":\"xsoverlay\",\"command\":\"SendNotification\",\"jsonData\":{\"title\":\"Minuteur terminé\",\"content\":\"Pause de 5 minutes\",\"timeout\":3.5}}","STUDIO"),now);
            for(int j=0;j<1024;j++)
            {
                double amp=0;
                for(int k=0;k<4;k++)
                    amp+=.085*(1+Math.Sin(sec*6.2+k*2.7))*Math.Sin(2*Math.PI*j*(int)Math.Pow(3,k)/1024);
                samples[j*2]=samples[j*2+1]=(float)amp;
            }
            engine.WatchAudio.Request();
            engine.WatchAudio.Push(samples,samples.Length);
            view.ObserveIsland(now);
            long start=Stopwatch.GetTimestamp();
            bool drew;
            try { drew=view.RenderFrame(date.AddSeconds(sec),now,false,73+sec); }
            catch(Exception e)
            {
                Console.Error.WriteLine($"Frame {i}, t={sec:F3}s. {e}");
                throw;
            }
            cost+=1000.0*(Stopwatch.GetTimestamp()-start)/Stopwatch.Frequency;
            if(drew)
            {
                renders++;
                canvas.DrawImageUnscaled(view.Image,0,-208);
                using var bytes=new MemoryStream();
                crop.Save(bytes,ImageFormat.Png);
                html.WriteLine(Convert.ToBase64String(bytes.GetBuffer(),0,(int)bytes.Length));
            }
            else html.WriteLine("-");
            int poster=Array.IndexOf(posters,i);
            if(poster>=0)crop.Save(Path.Combine(dir,"state"+poster+".png"),ImageFormat.Png);
        }
        Console.WriteLine($"{renders} renders in {fps*28} frames, {cost/renders:F2} ms per render.");
        view.SetExpanded(true,At(29),true);
        Devices(9,TrackerState.Lost);
        view.ObserveIsland(At(29));
        view.RenderFrame(date,At(29),true,86);
        view.Image.Save(Path.Combine(dir,"open.png"),ImageFormat.Png);
        using(var sheet=new Bitmap(920,786))
        using(var g=Graphics.FromImage(sheet))
        using(var label=new SolidBrush(Color.FromArgb(195,194,214)))
        {
            g.Clear(Color.FromArgb(36,36,47));
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            string[] captions={"Au repos","Nouveau titre","Autre pochette","Batterie faible","Suivi perdu","Suivi rétabli"};
            for(int i=0;i<6;i++)
            {
                int x=18+450*(i%2),y=10+258*(i/2);
                using var card=new Bitmap(Path.Combine(dir,"state"+i+".png"));
                g.DrawImageUnscaled(card,x+9,y-7);
                g.DrawString(captions[i],Panel.GetFont(17,2),label,new RectangleF(x,216+y,434,25),
                    new StringFormat{Alignment=StringAlignment.Center});
            }
            sheet.Save(Path.Combine(dir,"..","Smart-Island-apercu.png"),ImageFormat.Png);
        }
        using var perf=new Perf();
        using var panel=new Panel(engine,new Vr(),media,perf);
        Settings.ReduceMotion=true;
        panel.PreviewEffects();
        do {panel.Update();}while(panel.Busy);
        panel.Image.Save(Path.Combine(dir,"display.png"),ImageFormat.Png);
        panel.Pointer(new Point(540,148),true);
        panel.Up();
        do {panel.Update();}while(panel.Busy);
        panel.Image.Save(Path.Combine(dir,"settings.png"),ImageFormat.Png);
        media.SetCover(null);
    }
}
