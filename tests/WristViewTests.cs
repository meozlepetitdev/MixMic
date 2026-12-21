using System;
using System.Drawing;
namespace MixMic;

internal static class WristViewTests
{
    private sealed class TestSession : ISimpleAudioVolume
    {
        public float Level = .72f;
        public int Writes;
        public bool Muted, Closed;
        public void SetMasterVolume(float v, ref Guid context)
        {
            if (Closed) throw new System.Runtime.InteropServices.COMException();
            Writes++;
            Level = v;
        }
        public void GetMasterVolume(out float v) => v = Level;
        public void SetMute(int mute, ref Guid context) => throw new Exception("Unexpected mute change");
        public void GetMute(out int mute) => mute = Muted ? 1 : 0;
    }

    static int Main()
    {
        Settings.Dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MixMicTests-" + Guid.NewGuid().ToString("N"));
        L.Set("fr");
        Settings.ReduceMotion = true;
        Settings.Lyrics = true;
        Settings.Wrist = 1;
        using var engine = new Engine("Spotify", "Steam Streaming Microphone");
        engine.MicFound = true;
        using var media = new Media();
        var song = new NowPlaying { Title = "Test", Artist = "Test", CanToggle = true,
            CanPrevious = true, CanNext = true, Duration = 120, Position = 12 };
        media.Now = song;
        using var lyrics = new Lyrics(media);
        lyrics.Current = new LyricsSet { Key = Lyrics.TrackKey(song), State = LyricsSet.Synced,
            Lines = LyricsSet.ParseLrc("[00:10.00]First line\n[00:20.00]Next line") };
        using var view = new WristView(engine, media) { Lyrics = lyrics };
        var devices = new VrDeviceStatus[6];
        for (int i = 0; i < devices.Length; i++)
            devices[i] = new VrDeviceStatus("Device " + i, 80 - 14 * i, isHeadset: i == 0);
        view.Devices = devices;
        int checks = 0;
        void Hit(int x, int y, string expected, bool click = false)
        {
            string id = view.At(new PointF(x, y));
            if (id != expected) throw new Exception($"At {x},{y}: {id} instead of {expected}");
            if (click) { view.Click(id); view.Render(); }
            checks++;
        }
        view.Render();
        Hit(208,360,"play"); Hit(65,360,"prev"); Hit(349,360,"next");
        Hit(110,575,"mic"); Hit(305,575,"send"); Hit(208,410,"");
        Hit(220,455,"words",true);
        Hit(110,575,"mic"); Hit(305,575,"send"); Hit(208,360,"");
        Hit(357,70,"back",true);
        Hit(274,71,"batteries",true);
        Hit(61,590,""); Hit(355,590,"battery-next",true);
        Hit(355,590,""); Hit(61,590,"battery-prev",true);
        Hit(357,70,"back",true);
        Hit(357,70,"adjust",true);
        Hit(208,160,"fit"); Hit(315,160,"align"); Hit(100,445,"minus"); Hit(310,445,"plus");
        view.Click("fit");
        Check(view.RecenterRequested && view.Alignment == WristAlignment.Waiting, "one step wrist fit");
        view.CompleteHeadAlignment(WristPlacement.Default);
        var savedLeft = Settings.WristLeft.Copy();
        var baseHand = Pose.RotX(0,0,0,0);
        var faceRay = Pose.RotX(0,0,0,.2f);
        var grabHead = Pose.RotX(0,0,.45f,.2f);
        long gripTick = 0;
        bool Grip(bool down, float dx = 0, float depth = .2f, float trigger = 0, uint device = 2) =>
            view.UpdateGrab(1,device,baseHand,Pose.RotX(0,dx,0,depth),faceRay,1,0,0,true,
                new WristControllerState { Buttons = down ? 4UL : 0, Trigger = trigger }, grabHead,
                gripTick += System.Diagnostics.Stopwatch.Frequency / 4);
        Check(!Grip(true) && !view.Grabbing, "existing hold ignored");
        Check(!Grip(false) && Grip(true) && view.Grabbing, "fresh grip starts a drag");
        Check(Grip(true,.02f) && Math.Abs(view.CalibrationPlacement.X-.02f)<.0001f, "move draft");
        Hit(205,580,"");
        Check(Grip(true,.02f,.2f,1) && Grip(true,.02f,.1f,1) &&
            Math.Abs(view.CalibrationPlacement.Scale-1.3f)<.001f, "push to enlarge");
        Check(Grip(true,.02f,.1f) && Grip(true,.03f,.1f) &&
            Math.Abs(view.CalibrationPlacement.Z-.11f)<.001f && Math.Abs(view.CalibrationPlacement.X-.03f)<.001f,
            "release trigger without position jump");
        Check(Grip(false) && !view.Grabbing && savedLeft.Matches(Settings.WristLeft), "release only previews");
        var lastDraft = view.CalibrationPlacement.Copy();
        Grip(false); Grip(true); Grip(true,.04f); Grip(true,device:3);
        Check(!view.Grabbing && view.CalibrationPlacement.Matches(lastDraft), "controller swap rolls back drag");
        Hit(208,585,"done"); Hit(357,70,"cancel",true);
        Check(!view.Adjusting && savedLeft.Matches(Settings.WristLeft) && !Grip(true), "cancel and lock");
        Hit(220,455,"words",true);
        media.Now = new NowPlaying { Title = "Other", Artist = "Test" };
        view.Render();
        Hit(220,455,""); Hit(357,70,"adjust"); Hit(208,360,"");
        media.Now = null;
        view.Render();
        Hit(220,455,"batteries");
        view.Devices = Array.Empty<VrDeviceStatus>();
        view.Render();
        Hit(220,455,"");
        if (view.IsAnimating || view.Render()) throw new Exception("Idle frame");
        media.Now = song;
        view.Render();
        var input = new WristPointer();
        void Check(bool ok, string description)
        {
            if (!ok) throw new Exception(description);
            checks++;
        }
        var ray = Pose.RotX(0, 0, -.01f, .32f);
        string Aim(float pressure, uint hand = 2, bool valid = true, ulong buttons = 0)
        {
            var state = new WristControllerState { Trigger = pressure, Buttons = buttons };
            return input.Update(view, hand, ray, 1, valid, state, out _);
        }
        Check(Aim(1) == "" && Aim(1) == "", "held on entry");
        Check(Aim(0) == "" && view.CursorPoint.HasValue, "cursor");
        Check(Aim(.83f) == "play" && Aim(.95f) == "", "single trigger edge");
        Check(Aim(.5f) == "" && Aim(.81f) == "", "hysteresis");
        Check(Aim(0) == "" && Aim(0, buttons: 1UL << 33) == "play", "digital click");
        Check(Aim(0) == "" && Aim(1,1) == "", "swapping hands");
        Check(Aim(0,1) == "" && Aim(1,1,false) == "" && Aim(1,1) == "", "tracking lost");
        ray[3] = .2f;
        Check(Aim(0) == "" && Aim(1) == "" && !view.CursorPoint.HasValue, "miss");
        ray[3] = 0;
        Check(Aim(1) == "", "held across boundary");
        Check(Aim(0) == "" && Aim(.9f) == "play", "rearmed");
        ray[11] = .062f;
        Check(Aim(1) == "", "no repeated click at contact");
        ray[11] = .13f;
        Aim(0,valid:false);
        ray[11] = .062f;
        Check(Aim(0,valid:false) == "play" && Aim(0,valid:false) == "", "physical touch without trigger data");
        Check(!WristPointer.Project(Pose.RotX(180,0,0,.4f),1,out _), "ray pointing away");
        Check(!WristPointer.Project(Pose.RotX(0,0,0,-.4f),1,out _), "behind");
        Check(!WristPointer.Project(Pose.RotX(0,0,0,2),1,out _), "out of reach");
        Check(WristPointer.Project(Pose.RotX(0,.06f,0,.25f),1.5f,out var p) && p.X > 360, "scaled face");
        var correction = new WristAim();
        var reference = new PointF(189, 291);
        var origin = Pose.RotX(4, .005f, -.012f, .34f);
        var optical = Pose.Mul(origin, Pose.RotX(-3, -.012f, .014f, -.016f));
        for (int i = 0; i < 4; i++) correction.Observe(optical, reference, 1.2f);
        Check(WristPointer.Project(optical,1.2f,out var projected,correction.X,correction.Y) &&
            Math.Abs(projected.X-reference.X)<.001f && Math.Abs(projected.Y-reference.Y)<.001f, "dashboard match");
        var prior = correction.X;
        correction.Observe(optical,new PointF(float.NaN,22),1);
        correction.Observe(optical,new PointF(13,580),1);
        Check(correction.X == prior, "ignore invalid or isolated events");
        correction.Reset();
        Check(correction.X == 0 && correction.Y == 0, "controller reset");
        var scratch = new float[12];
        Check(ReferenceEquals(scratch,Pose.Mul(origin,Pose.Inverse(origin),scratch)) &&
            Math.Abs(scratch[11]) < .00001f && Pose.IsRigid(scratch), "reused pose buffer");
        view.UpdateVersion = "1.8.3";
        bool opened = false;
        view.ShowUpdate = () => opened = true;
        view.Render();
        view.Image.Save(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "watch-notification.png"));
        Hit(98,102,"update",true);
        Check(opened, "watch update action");
        view.UpdateVersion = "";
        view.Render();
        Hit(98,102,"tools");
        var now = new DateTime(2026,12,15,21,38,0);
        long tick = System.Diagnostics.Stopwatch.Frequency;
        bool Frame(int ms, double pos, bool reduced = false) =>
            view.RenderFrame(now, tick + ms * tick / 1000, reduced, pos);
        view.CursorPoint = null;
        view.PreviewScreen("words");
        Frame(0,19.99);
        Frame(25,20.015);
        Check(view.IsAnimating, "line entry");
        Check(Frame(95,20.085), "intermediate frame");
        Frame(110,11);
        Check(!view.IsAnimating, "seek snaps");
        Frame(120,19.99,true);
        Frame(140,20.01,true);
        Check(!view.IsAnimating && !Frame(150,20.01,true), "reduced motion");
        view.PreviewScreen("player");
        view.Render();
        Hit(205,102,"tools",true);
        Hit(208,402,"gain");
        ray = Pose.RotX(0,0,-.02f,.35f);
        input.Reset();
        Aim(0);
        string hit = Aim(1);
        Check(hit == "gain", "gain via ray");
        float previous = 0;
        for (int i = 0; i <= 100; ++i)
        {
            float gain = MusicLevel.Gain(i / 100f);
            Check(MusicLevel.Percent(gain) == i, "volume round trip " + i);
            Check(i == 0 ? gain == 0 : gain > previous && gain <= 1, "volume monotonic " + i);
            if (i > 5)
                Check(Math.Abs(20 * Math.Log10(gain / MusicLevel.Gain((i - 5) / 100f)) - 2) < .00001,
                    "2 dB per 5 points " + i);
            previous = gain;
        }
        Check(MusicLevel.Gain(1.2f) == 1 && MusicLevel.Gain(-.2f) == 0, "gain limits");
        engine.Volume = .35f;
        Settings.Save(engine);
        engine.Volume = 0;
        Settings.Load(engine);
        Check(engine.Volume == .35f && MusicLevel.Percent(engine.Volume) == 77, "legacy gain unchanged");
        view.Click(hit);
        Check(view.Sliding && engine.Volume == .1f,"drag start");
        ray[3] = .045f;
        Aim(1);
        Check(engine.Volume == 1, "slider clamps high");
        Aim(0);
        Check(!view.Sliding, "trigger release");
        ray = Pose.RotX(0,-.045f,-.02f,.062f);
        hit = Aim(0);
        Check(hit == "gain", "touch gain");
        view.Click(hit);
        Check(engine.Volume == 0, "slider clamps low");
        ray[3] = 0;
        Aim(0);
        Check(engine.Volume == .1f, "touch drag");
        ray[11] = .15f;
        Aim(0);
        Check(!view.Sliding, "touch release");
        Hit(300,510,"louder",true);
        Check(Math.Abs(engine.Volume - .12589254f) < .000001f,"fine up");
        Hit(110,510,"quieter",true);
        Check(engine.Volume == .1f,"fine down");
        var spotify = engine.Spotify;
        var unrelated = new TestSession();
        var session = new TestSession();
        spotify.BeginScan();
        spotify.Consider("SpotifyHelper", 1, unrelated);
        spotify.Consider("chrome", 1, unrelated);
        spotify.Consider("Spotify", 2, unrelated);
        spotify.Sync(true);
        Hit(305,245,"spotify-choice",true);
        Hit(208,402,"");
        Hit(300,510,"");
        Check(spotify.Percent == -1, "no fallback to browser or other apps");
        spotify.Consider("Spotify", 0, unrelated);
        spotify.Consider("SPOTIFY", 1, session);
        spotify.Consider("Spotify", 0, unrelated);
        spotify.Sync(true);
        Check(spotify.Percent == 93 && session.Writes == 0 && session.Level == .72f, "discovery only reads");
        view.CursorPoint = null;
        view.Render();
        view.Image.Save(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "spotify-watch.png"));
        Hit(300,510,"louder",true);
        Check(spotify.Percent == 98 && engine.Volume == .1f, "wrist Spotify step isolated");
        view.CursorPoint = new Point(208,402);
        view.Click("gain");
        view.Slide(127);
        view.EndSlide();
        view.CursorPoint = null;
        spotify.Sync(false);
        Check(Math.Abs(session.Level - .03162278f) < .000001f && spotify.Percent == 25 &&
            session.Writes == 1 && unrelated.Writes == 0,
            "coalesced Spotify input and active session only");
        session.Muted = true;
        session.Level = .4f;
        spotify.Sync(true);
        Check(spotify.Muted && spotify.Percent == 80 && view.Render(), "external mixer change");
        spotify.Request(.33f);
        spotify.Sync(false);
        Check(spotify.Muted && spotify.Percent == 33 && Math.Abs(session.Level - .04570882f) < .000001f,
            "leave Windows mute intact");
        session.Muted = false;
        session.Level = .4f;
        spotify.Sync(true);
        using (var perf = new Perf())
        using (var panel = new Panel(engine, new Vr(), media, perf))
        {
            panel.Update();
            panel.Image.Save(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "spotify-pc.png"));
            panel.Pointer(new Point(1201,235),true);
            spotify.Sync(false);
            panel.CancelPointer();
            spotify.Sync(false);
            Check(session.Level == .4f, "restore exact external gain between UI steps");
            panel.Pointer(new Point(1113,235),true);
            panel.Up();
            spotify.Sync(false);
            Check(Math.Abs(session.Level - .31622776f) < .000001f && engine.Volume == .1f, "desktop slider");
            panel.Update();
            panel.Pointer(new Point(1201,235),true);
            panel.CancelPointer();
            spotify.Sync(false);
            Check(spotify.Percent == 75, "desktop drag cancel");
            panel.Pointer(new Point(1113,389),true);
            panel.Up();
            Check(engine.Volume == session.Level, "same curve on desktop and watch for both controls");
            panel.Pointer(new Point(1025,389),true);
            panel.Up();
            Check(engine.Volume == .1f, "desktop send midpoint");
        }
        session.Closed = true;
        spotify.Request(.9f);
        spotify.Sync(false);
        Check(spotify.Percent == -1 && engine.Volume == .1f, "session closed during input");
        spotify.BeginScan();
        session.Closed = false;
        session.Level = .11f;
        spotify.Consider("Spotify",0,session);
        spotify.Sync(true);
        Check(spotify.Percent == 52 && session.Level == .11f, "reopen paused without replaying old volume");
        Hit(110,245,"send-choice",true);
        Hit(204,166,"alerts-tab",true);
        Hit(270,446,"limit2",true);
        Check(Settings.BatteryAlert == 20, "threshold");
        Hit(325,264,"alerts-switch",true);
        Settings.BatteryAlertsEnabled = true;
        Settings.BatteryAlert = 10;
        Settings.Load(engine);
        Check(!Settings.BatteryAlertsEnabled && Settings.BatteryAlert == 20 && engine.Volume == .1f, "preferences");
        Hit(203,552,"pulse",true);
        Check(view.TestVibration, "pulse request");
        Hit(337,156,"timer-tab",true);
        Hit(107,519,"run",true);
        Hit(308,514,"");
        Hit(80,144,"volume-tab",true);
        var before = view.TimerElapsed;
        System.Threading.Thread.Sleep(35);
        Hit(337,156,"timer-tab",true);
        Hit(107,519,"run",true);
        var paused = view.TimerElapsed;
        Check(paused > before && paused == view.TimerElapsed, "background timing and pause");
        Hit(308,514,"clear",true);
        Check(view.TimerElapsed == TimeSpan.Zero, "timer reset");
        Hit(350,70,"back",true);
        var low = new BatteryAlerts();
        var battery = new VrDeviceStatus("tracker",16) { Index = 6 };
        var pack = new[] { battery, new VrDeviceStatus("other", -1) { Index = 7 } };
        low.Observe(pack,15,tick);
        Check(!low.Pulse(tick,0),"above threshold");
        battery.Battery = 15;
        low.Observe(pack,15,tick);
        Check(low.Pulse(tick,0) && !low.Pulse(tick,tick) && low.Pulse(tick+tick/4,tick),"exactly two pulses");
        battery.Battery = 14;
        low.Observe(pack,15,tick*2);
        Check(!low.Pulse(tick*2,0), "no repeated alert");
        battery.Charging = true;
        low.Observe(pack,15,tick*3);
        Check(!low.Pulse(tick*3,0),"charging");
        battery.Charging = false;
        low.Observe(pack,15,tick*4);
        Check(low.Pulse(tick*4,0),"rearmed");
        low.Observe(pack,0,tick*5);
        Check(!low.Pulse(tick*5,0),"disabled");
        Check(TrackerMap.Parse("TrackerRole_LeftFoot") == BodySlot.LeftFoot, "left foot");
        Check(TrackerMap.Parse("TrackerRole_Handed,TrackerRole_RightHand") == BodySlot.None, "unknown role");
        Check(TrackerMap.Parse("TrackerRole_Chest") == BodySlot.Chest, "chest");
        var tracker = new VrDeviceStatus("Tracker 1",14) { Tracker = true, Serial = "demo:1", Slot = BodySlot.LeftFoot };
        view.Devices = new[] { tracker, new VrDeviceStatus("Tracker 2") { Tracker = true } };
        Hit(274,71,"batteries",true);
        Hit(63,215,"");
        Hit(310,140,"list",true);
        Hit(65,288,"");
        Hit(65,215,"assign0",true);
        Hit(313,487,"role9",true);
        Check(TrackerMap.Resolve(tracker) == BodySlot.RightFoot,"override");
        TrackerMap.Load("");
        Settings.Load(engine);
        Check(TrackerMap.Resolve(tracker) == BodySlot.RightFoot,"saved role");
        Hit(65,215,"assign0",true);
        Hit(201,574,"role10",true);
        Check(TrackerMap.Resolve(tracker) == BodySlot.LeftFoot,"restore SteamVR");
        Hit(64,215,"assign0",true);
        view.Devices = Array.Empty<VrDeviceStatus>();
        view.Render();
        Hit(313,487,"");
        Hit(355,66,"back",true);
        Hit(355,66,"back",true);
        Check(!view.IsAnimating && !view.Render(), "idle after disconnect");
        view.PreviewScreen("player");
        view.OnVisible(341, true, tick, false);
        Check(Frame(0,12) && view.Starting && view.IsAnimating, "first VRChat glance starts intro");
        Hit(208,360,"");
        Hit(208,560,"");
        Hit(110,575,"");
        Hit(305,575,"");
        bool mutedBefore = engine.VoiceMuted;
        view.Click("mic");
        Check(engine.VoiceMuted == mutedBefore, "intro blocks underlying actions");
        Check(Frame(3000,12) && view.Starting, "intro in progress");
        view.OnVisible(341, true, tick*5, false);
        Check(Frame(4000,12) && Frame(5300,12) && Frame(6200,12) && view.Starting, "clock sweep and settle");
        var early = WristView.ClockAngles(now, 3.35f);
        var late = WristView.ClockAngles(now, 4.5f);
        Check(late.Hour > early.Hour && late.Minute - early.Minute > Math.PI &&
            late.Second > early.Second, "hands wind forward at different speeds");
        var precise = WristView.ClockAngles(now.AddMilliseconds(15500), 6.2f);
        bool Aligned(double angle, double turns) =>
            Math.Abs(Math.IEEERemainder(angle - turns * 2 * Math.PI, 2 * Math.PI)) < .000001;
        Check(Aligned(precise.Hour, (9 + (38 + 15.5 / 60) / 60) / 12) &&
            Aligned(precise.Minute, (38 + 15.5 / 60) / 60) && Aligned(precise.Second, 15.5 / 60),
            "hands settle on local time including fractional seconds");
        var midnight = now.Date.AddDays(1);
        var preMidnight = WristView.ClockAngles(midnight.AddMilliseconds(-1), 6.4f);
        var postMidnight = WristView.ClockAngles(midnight.AddMilliseconds(1), 6.402f);
        Check(Aligned(postMidnight.Hour - preMidnight.Hour, .002 / 43200) &&
            Aligned(postMidnight.Minute - preMidnight.Minute, .002 / 3600) &&
            Aligned(postMidnight.Second - preMidnight.Second, .002 / 60), "midnight rollover is continuous");
        Check(Frame(7500,12) && Frame(7900,12) && view.Starting, "clock folds back into logo");
        Check(Frame(9450,12) && Frame(9999,12) && view.Starting, "tracking return keeps original timeline");
        Check(Frame(10000,12) && !view.Starting && !view.Waking, "10 s handoff");
        Check(!Frame(10050,12) && !view.IsAnimating, "no idle draws after intro");
        view.OnVisible(341, true, tick*12, false);
        Check(Frame(11000,12) && view.Waking && !view.Starting, "wake without replay");
        Hit(205,360,"");
        int bg = ExpressiveTheme.Wrist.Background.ToArgb();
        Check(view.Image.GetPixel(210,330).ToArgb() == bg, "wake begins on the original background");
        Check(Frame(11270,12) && view.Image.GetPixel(210,330).ToArgb() == bg &&
            view.Image.GetPixel(208,220).ToArgb() != bg, "song tile appears before playback");
        Hit(100,60,"tools");
        Hit(205,360,"");
        Check(Frame(11450,12) && view.Image.GetPixel(210,330).ToArgb() != bg &&
            view.Image.GetPixel(305,580).ToArgb() == bg, "playback reveals before the status chips");
        for (int y = 110; y < 510; y += 40)
            Check(view.Image.GetPixel(9,y).ToArgb() == bg, "no wake tint outside the tiles");
        Hit(205,316,"");
        Hit(205,360,"play");
        Hit(305,580,"");
        Check(Frame(11500,12) && view.Waking, "old endpoint is still mid-wake");
        Hit(305,580,"");
        Check(Frame(11630,12), "status chips appear");
        Hit(305,580,"send");
        Check(Frame(11899,12) && view.Waking, "wake still active at 899 ms");
        int settled = view.Image.GetPixel(205,322).ToArgb();
        Check(Frame(11900,12) && !view.Waking && !Frame(11950,12), "wake settles at 900 ms");
        Check(view.Image.GetPixel(205,322).ToArgb() == settled, "no flash on wake handoff");
        view.OnVisible(342, false, tick*13, false);
        Check(Frame(12000,12) && view.Starting, "new VRChat process");
        view.Click("play");
        view.OnVisible(342, false, tick*13, false);
        Check(Frame(12010,12) && view.Starting, "input cannot interrupt startup");
        view.OnVisible(343, true, tick*14, true);
        Check(!view.Starting && !view.Waking, "reduced motion bypass");
        view.OnVisible(343, true, tick*15, false);
        Check(view.Waking && !view.Starting, "no delayed intro after preference change");
        Check(Frame(14010,12,true) && !view.Waking, "stop motion immediately");
        view.OnVisible(0, true, tick*16, false);
        Check(!view.Starting && view.Waking, "no VRChat, no intro");
        Frame(15900,12);
        view.PreviewScreen("adjust");
        view.OnVisible(350,true,tick*17,false);
        Check(!view.Waking && !view.Starting, "placement stays usable");
        Settings.WristAmoled = true;
        Settings.Save(engine);
        Settings.WristAmoled = false;
        Settings.Load(engine);
        Check(Settings.WristAmoled && ExpressiveTheme.Wrist.Background.ToArgb() == Color.Black.ToArgb() &&
            ExpressiveTheme.Wrist.Accent == ExpressiveTheme.Current.Accent, "AMOLED persists with palette");
        System.IO.File.Delete(System.IO.Path.Combine(Settings.Dir, "settings.txt"));
        System.IO.Directory.Delete(Settings.Dir);
        Console.WriteLine($"{checks} checks and idle frame passed.");
        return 0;
    }
}
