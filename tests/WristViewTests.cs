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
        int checks = 0;
        Settings.Dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MixMicTests-" + Guid.NewGuid().ToString("N"));
        {
            long frequency = System.Diagnostics.Stopwatch.Frequency;
            var detector = new WristSleepDetector();
            float[] resting = { 1,0,0,0, 0,0,-1,0, 0,1,0,0 };
            float[] upright = { 1,0,0,0, 0,1,0,0, 0,0,1,0 };
            detector.Step(resting,0,true);
            for (int i=50;i<95;i++)
                Check(!detector.Step(resting,i*frequency,true),"sleep needs continuous tilt");
            Check(detector.Step(resting,95*frequency,true),"sleep after 45 seconds");
            Check(detector.Step(null,96*frequency,true),"invalid pose does not wake");
            Check(detector.Step(upright,97*frequency,true),"brief motion does not wake");
            Check(!detector.Step(upright,98*frequency,true),"upright wakes");
            for (int i=99;i<=144;i++) detector.Step(resting,i*frequency,true);
            Check(detector.Active,"sleep rearmed");
            detector.Dismiss();
            for (int i=145;i<=200;i++)
                Check(!detector.Step(resting,i*frequency,true),"manual wake persists while resting");
            Check(!detector.Step(resting,201*frequency,false),"disabled sleep");
        }
        L.Set("fr");
        Settings.ReduceMotion = true;
        Settings.Lyrics = true;
        Settings.Wrist = 1;
        Settings.SmartGlance = false; // Keep exercising the alternative direct wake.
        Settings.Light = WatchLight.Day;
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
        void Hit(int x, int y, string expected, bool click = false)
        {
            string id = view.At(new PointF(x, y));
            if (id != expected) throw new Exception($"At {x},{y}: {id} instead of {expected}");
            if (click) { view.Click(id); view.Render(); }
            checks++;
        }
        view.Render();
        using(var shell=new WristCase())
        {
            Rectangle dirty=new Rectangle(0,0,WristView.W,WristView.H);
            Bitmap texture=shell.Compose(view.Image,ref dirty);
            Check(texture.Width*WristView.H==texture.Height*WristView.W &&
                dirty==new Rectangle(WristCase.X,WristCase.Y,WristView.W,WristView.H),"one pixel pitch across case and glass");
            Check(texture.GetPixel(0,0).A==0 && texture.GetPixel(WristCase.X-10,WristCase.Height/2).A==255,
                "transparent outer corners and solid bezel");
            foreach(var pos in new[]{new Point(208,360),new Point(65,360),new Point(110,575),new Point(357,70)})
            {
                var mouse=WristCase.ScreenPoint(new PointF((pos.X+WristCase.X)/WristCase.Ratio,
                    (pos.Y+WristCase.Y)/WristCase.Ratio));
                Check(Math.Abs(mouse.X-pos.X)<.001f && Math.Abs(mouse.Y-pos.Y)<.001f && view.At(mouse)==view.At(pos),
                    "SteamVR dashboard and direct pointer agree");
                Check(texture.GetPixel(pos.X+WristCase.X,pos.Y+WristCase.Y)==view.Image.GetPixel(pos.X,pos.Y),"glass pixel preserved");
            }
            if(Environment.GetEnvironmentVariable("MIXMIC_CASE_PREVIEW")=="1")
                texture.Save("out/Auto-v3.png",System.Drawing.Imaging.ImageFormat.Png);
            dirty=new Rectangle(120,260,50,45);
            Check(ReferenceEquals(texture,shell.Compose(view.Image,ref dirty)) &&
                dirty==new Rectangle(120+WristCase.X,260+WristCase.Y,50,45),"partial upload is offset once");
        }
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
        bool Direct(bool down, int ms, bool aim=true, bool touch=false, bool valid=true) =>
            view.QuickGrab(1,1,2,baseHand,faceRay,touch?Pose.RotX(0,0,0,.06f):faceRay,
                aim?faceRay:null,1,0,0,valid,new WristControllerState{Buttons=down?4UL:0},grabHead,
                gripTick+=System.Diagnostics.Stopwatch.Frequency*ms/1000);
        Check(!Direct(true,10) && !view.Adjusting,"existing grip cannot start quick placement");
        Direct(false,10);
        Check(Direct(true,10) && Direct(true,80) && Direct(false,10) && !view.Adjusting,"brief grip ignored");
        Check(Direct(true,10) && Direct(true,175,false) && view.Grabbing,"squeeze stays captured when aim slips");
        Grip(false);view.FinishPlacement(1,false);
        Direct(false,10,false);
        Check(!Direct(true,130,false) && !Direct(true,500) && !view.Adjusting,"grip held away cannot start drag");
        Direct(false,10);
        Check(Direct(true,10) && Direct(true,430) && view.Grabbing && view.Adjusting,"direct opposite grip");
        Check(Grip(false) && !view.Grabbing && view.Adjusting,"release leaves editable preview");
        view.FinishPlacement(1,false);
        Direct(false,10);
        Check(Direct(true,10,false,true) && Direct(true,430,false,true) && view.Grabbing,"direct contact without ray");
        view.ResetGrab(true);
        view.FinishPlacement(1,false);
        Check(savedLeft.Matches(Settings.WristLeft),"direct placement remains reversible");
        {
            string marker="MMW3_L_"+new string('A',48);
            var autoCorrection=Settings.AutoTrim(marker);
            view.BindAuto(1,autoCorrection);
            Direct(false,10);
            Check(Direct(true,10) && Direct(true,200) && view.Grabbing &&
                view.CalibrationPlacement.Matches(WristPlacement.Neutral),"Auto starts from the estimated face");
            Check(Grip(true,-.035f) && Grip(false),"move Auto face toward elbow");
            view.Click("plus");
            Check(Math.Abs(view.CalibrationPlacement.X+.034f)<.0001f,"one mm Auto trim");
            view.Click("axis-prev");view.Click("plus");
            view.Click("axis-prev");view.Click("plus");
            view.Click("done");
            Check(!view.Adjusting && Math.Abs(autoCorrection.X+.034f)<.0001f && autoCorrection.Roll==1 &&
                Math.Abs(autoCorrection.Scale-1.01f)<.0001f && savedLeft.Matches(Settings.WristLeft),"only Auto correction saved");
            view.BeginPlacement(1);
            view.Click("fit");view.Click("align");
            Check(view.CalibrationPlacement.X==0 && view.CalibrationPlacement.Roll==0 &&
                view.CalibrationPlacement.Scale==autoCorrection.Scale,"Auto recenter and angle resets keep size");
            view.BindAuto(2,WristPlacement.Neutral);
            Check(!view.Adjusting && autoCorrection.Roll==1,"profile switch discards draft");
            view.BindAuto(0,null);
            Settings.Load(engine);
            Check(Settings.AutoTrim(marker).Matches(autoCorrection) &&
                Settings.AutoTrim("MMW2_L_"+new string('B',48)).Matches(WristPlacement.Neutral),"Auto corrections persist separately");
        }
        foreach(int hand in new[]{1,2})
        {
            uint source=(uint)(3-hand);
            bool Squeeze(float pressure,int ms,float x=0,bool hit=true,bool valid=true)=>
                view.QuickGrab(hand,(uint)hand,source,baseHand,Pose.RotX(0,x,0,.2f),faceRay,hit?faceRay:null,
                    1,0,0,valid,new WristControllerState{GripPressure=pressure,Trigger=.38f},grabHead,
                    gripTick+=System.Diagnostics.Stopwatch.Frequency*ms/1000);
            view.SetExpanded(false,gripTick,true);
            Check(!Squeeze(.1f,20) && Squeeze(.72f,40,0,false) && Squeeze(.48f,170,.027f,false) &&
                view.Grabbing && view.CalibrationHand==hand,"analog squeeze from capsule on wrist "+hand);
            Check(Math.Abs(view.CalibrationPlacement.X-.027f)<.002f,"first movement retained on wrist "+hand);
            bool Continue(float pressure,bool valid=true)=>view.UpdateGrab((uint)hand,source,baseHand,faceRay,null,
                1,0,0,valid,new WristControllerState{GripPressure=pressure},grabHead,gripTick+=1000);
            Check(Continue(.32f) && view.Grabbing && Continue(.12f) && !view.Grabbing,"analog hysteresis and release");
            view.FinishPlacement(hand,false);
            Squeeze(.1f,30);
            Check(Squeeze(.8f,20) && !Squeeze(1,100,valid:false) && !Squeeze(1,210) && !view.Adjusting,
                "tracking loss cancels pending capture");
        }
        view.ResetGrab();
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
        {
            using var demo=new WristView(engine,media);
            long hz=System.Diagnostics.Stopwatch.Frequency;
            var oldFace=Settings.Face;
            Settings.Face=WatchFace.Music;
            Settings.WristAlwaysOn=true;
            Settings.WristGestures=true;
            var t=new DateTime(2026,1,1,5,20,0);
            Check(demo.Peripheral(.2f,.25f,.6f,.2f) && demo.DrawAmbient(t) && !demo.DrawAmbient(t.AddSeconds(55)) &&
                demo.DrawAmbient(t.AddMinutes(1)) && !demo.IsAnimating,"AMOLED idle clock updates once per minute");
            Check(demo.At(new PointF(200,340))=="","idle display never accepts commands");
            Settings.WristAlwaysOn=false;
            Check(!demo.Peripheral(.2f,.25f,.6f,.2f),"disabled ambient mode");
            Settings.WristPeek=true;
            Check(demo.Peripheral(.46f,.75f,.6f,.2f) && demo.DrawAmbient(t) && !demo.DrawAmbient(t.AddMilliseconds(450)) &&
                demo.DrawAmbient(t.AddSeconds(1)),"peek uses second timer");
            demo.EndAmbient();
            var touch=new WristPointer();
            string Finger(int x,int y,int ms,float z=.062f)
            {
                var local=Pose.RotX(0,(x/416f-.5f)*WristView.WidthMeters,(.5f-y/640f)*WristView.HeightMeters,z);
                return touch.Update(demo,1,local,1,true,default,out _,sample:ms*hz/1000);
            }
            Finger(250,190,0,.10f);
            Check(Finger(250,190,50)=="" && Finger(212,192,140)=="" && Finger(100,190,220)=="next" &&
                Finger(94,190,260)=="","track swipe once after deliberate movement");
            Finger(80,185,300,.10f);
            Check(Finger(80,185,340)=="" && Finger(83,188,600)=="" && Finger(81,185,910)=="mini-open","cover dwell opens player");
            demo.Click("mini-open");
            demo.Render();
            Check(demo.MiniPlayer && demo.At(new PointF(209,370))=="mini-play","mini player hit target");
            demo.Click("mini-close");
            Check(!demo.MiniPlayer,"mini player closes");
            Finger(80,185,920,.10f);
            Check(Finger(80,185,930)=="" && Finger(80,185,1510)=="","stalled tracking cannot trigger a hold");
            Finger(220,190,1540,.10f);
            Check(Finger(220,190,1600)=="" && Finger(80,316,1820)=="","diagonal rejected");
            Finger(220,190,1860,.1f);
            Check(Finger(220,190,1900)=="" && Finger(220,320,2120)=="batteries","vertical gesture");
            demo.Click("batteries");
            Finger(77,65,2150,.10f);
            Check(Finger(77,65,2220)=="" && Finger(202,65,2350)=="back","header returns");
            demo.Click("back");
            Settings.WristGestures=false;
            Finger(245,190,2410,.10f);
            Check(Finger(245,190,2470)=="" && Finger(60,190,2650)=="","gesture opt out");
            Settings.WristGestures=true;
            Settings.Face=oldFace;
            Check(Vr.WristFeedback("back")<Vr.WristFeedback("next") && Vr.WristFeedback("send")>Vr.WristFeedback("play"),"haptic signatures");
        }
        void Check(bool ok, string description)
        {
            if (!ok) throw new Exception(description);
            checks++;
        }
        {
            Settings.SleepMode = true;
            using var sleeper = new WristView(engine,media) { Inbox = new IslandFeed() };
            long second = System.Diagnostics.Stopwatch.Frequency;
            var reclined = Pose.RotX(80,0,0,0);
            for(int i=0;i<=45;i++) sleeper.UpdateSleep(reclined,i*second);
            Check(sleeper.Sleeping && sleeper.Inbox.Quiet(new IslandNotice{Kind=IslandKind.Message}) &&
                !sleeper.Inbox.Quiet(new IslandNotice{Kind=IslandKind.Battery}), "sleep keeps battery alerts");
            var localTime = new DateTime(2026,1,1,1,2,3);
            Check(sleeper.RenderFrame(localTime,45*second,true) &&
                !sleeper.RenderFrame(localTime.AddSeconds(1),46*second,true),"sleep reuses unchanged image");
            Check(sleeper.At(new PointF(208,320))=="wake" && sleeper.At(new PointF(208,100))=="","sleep tap bounds");
            sleeper.Click("wake");
            Check(!sleeper.Sleeping && !sleeper.Inbox.Sleeping,"tap wakes and restores notifications");
            Settings.SleepMode = false;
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
        var original=Settings.WristLeft.Copy();
        Check(Settings.SelectModel(1,"Index") && Settings.WristLeft.Matches(original),"first model inherits existing settings");
        Settings.WristLeft.X=.09f;
        Check(Settings.SelectModel(1,"Touch") && Settings.WristLeft.Matches(WristPlacement.Default),"second controller starts fresh");
        Settings.WristLeft.Z=.18f;
        Settings.SmartDnd=true;Settings.WristBrightness=.62f;Settings.GroupMessages=false;
        Settings.Save(engine);
        Settings.Load(engine);
        Check(Settings.Model(1)=="Touch" && Settings.WristLeft.Z==.18f && Settings.SelectModel(1,"Index") &&
            Settings.WristLeft.X==.09f && Settings.Model(2)=="","profiles survive restart per hand");
        Check(Settings.SmartDnd && !Settings.GroupMessages && Settings.WristBrightness==.62f,"preferences saved");
        Settings.SmartDnd=false;Settings.GroupMessages=true;Settings.WristBrightness=1;Settings.WristLeft=original;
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
        Hit(270,350,"limit2",true);
        Hit(270,446,"signal-switch",true);
        Check(Settings.TrackingAlerts, "tracking loss switch independent of battery alert");
        Check(Settings.BatteryAlert == 20, "threshold");
        Hit(325,264,"alerts-switch",true);
        Settings.TrackingAlerts = false;
        Settings.BatteryAlertsEnabled = true;
        Settings.BatteryAlert = 10;
        Settings.Load(engine);
        Check(Settings.TrackingAlerts && !Settings.BatteryAlertsEnabled && Settings.BatteryAlert == 20 && engine.Volume == .1f, "preferences");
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
        var presence = new WristPresence();
        bool Probe(int ms, bool tracked, bool facing) => presence.Update(tracked, facing, tick * ms / 1000, true);
        Check(presence.InView(.8f,.9f,.4f,.3f,true), "normal reading pose");
        Check(!presence.InView(.8f,.9f,.7f,.65f,true), "arm at rest");
        Check(!presence.InView(.9f,.6f,.4f,.3f,true) && presence.InView(.9f,.6f,.4f,.3f,false), "smart or classic");
        Check(!Probe(0,true,true) && !Probe(100,true,false) && !Probe(130,true,true), "ignore passing hand");
        Check(Probe(260,true,true) && presence.InView(.4f,.6f,.9f,.6f,true), "wake and hold on edge");
        Check(Probe(550,false,false) && Probe(580,true,true), "short tracking dropout");
        Check(Probe(610,true,false) && Probe(900,true,true), "brief turn away");
        Check(Probe(930,true,false) && !Probe(1260,true,false), "intentional sleep");
        Check(!Probe(1300,true,true) && Probe(1430,true,true), "wake after sleep");
        Check(Probe(1800,false,false) && !Probe(2140,false,false), "sustained tracking loss");
        presence.Reset();
        Check(!presence.Visible && !Probe(2200,false,true), "no wake on invalid pose");

        var runtime = new TrackerRuntime();
        int Estimate(int minute, int battery, string serial = "waist", bool charging = false) =>
            runtime.Observe(serial, battery, charging, tick * minute * 60);
        for (int i=0;i<15;i++) Check(Estimate(i,75-i/5) < 0, "wait for reliable drops");
        Check(Estimate(15,72) == 360, "estimate from observed discharge");
        Check(Estimate(16,73) == 360, "tolerate one point wobble");
        Check(Estimate(17,72, "foot") < 0, "do not inherit another tracker");
        Check(Estimate(18,71,"foot",true) < 0 && Estimate(19,-1,"foot") < 0, "charging or no reading");
        for (int i=0;i<=15;i++) Estimate(20+i,95-i/5);
        Check(Estimate(38,91) < 0 && Estimate(39,90,"") < 0, "discard stale or anonymous data");
        var stats = new TrackerHistory(Settings.Dir);
        var firstTracker = new TrackerRuntime(stats);
        var secondTracker = new TrackerRuntime(stats);
        for (int i=0;i<=30;i++)
        {
            firstTracker.Observe("hip", 90-i/5, false, i*60*tick);
            secondTracker.Observe("ankle", 75-i/10, false, i*60*tick);
        }
        stats.Flush();
        var loaded = new TrackerHistory(Settings.Dir);
        var again = new TrackerRuntime(loaded);
        Check(again.Observe("hip",60,false,0)==300 && again.Observe("ankle",60,false,tick)==600, "learn per serial across sessions");
        Check(again.Observe("hip",60,true,2*tick)<0 && again.Observe("hip",61,false,3*tick)==305, "charging pauses prediction");
        Check(again.Observe("other",60,false,4*tick)<0, "no estimate for new device");
        loaded.Learn("hip",10);
        loaded.Flush();
        Check(new TrackerHistory(Settings.Dir).Rate("hip")==6.5, "persist weighted update");
        string rates = System.IO.Path.Combine(Settings.Dir,"tracker-rates.txt");
        System.IO.File.WriteAllText(rates,"!?:32\nbroken\naGlw:900000");
        Check(new TrackerHistory(Settings.Dir).Rate("hip")==0,"ignore invalid rate file");
        System.IO.File.Delete(rates);
        Check(WristView.EndLabel(now,145).StartsWith("00:03 +1") && WristView.EndLabel(now,10)=="21:48","local end time with rollover");
        var signal = new TrackerSignal("hip");
        int alerts = 0, samples = 0;
        void Sample(bool valid,int n,bool connected=true)
        {
            for(int i=0;i<n;i++) if(signal.Sample(connected,valid,samples++*tick/5)) alerts++;
        }
        Sample(false,15);
        Check(alerts==0, "no haptic before acquisition");
        Sample(true,6); Sample(false,9); Sample(true,6);
        Check(alerts==0 && signal.State==TrackerState.Normal, "brief occlusion ignored");
        Sample(false,30);
        Check(alerts==1 && signal.State==TrackerState.Lost, "one warning on sustained loss");
        Sample(true,2); Sample(false,15);
        Check(alerts==1, "unstable recovery doesn't rearm");
        Sample(true,7); Sample(false,16);
        Check(alerts==2, "re-arm after stable tracking");
        Sample(true,7); Sample(false,20,false);
        Check(alerts==2 && signal.State==TrackerState.Disconnected, "distinguish disconnect");
        var savedDevices = view.Devices;
        view.Devices = new VrDeviceStatus[6];
        for(int i=0;i<6;i++) view.Devices[i]=new VrDeviceStatus("D"+i,50) {Tracker=i>=3, Serial="x"+i};
        view.Devices[5].Signal = TrackerState.Disconnected;
        view.PreviewScreen("player");
        view.Click("batteries");
        view.Render(now);
        Hit(61,590,"battery-prev");
        Hit(202,222,"");
        view.Devices[5] = view.Devices[5].WithSignal(TrackerState.Lost);
        Hit(202,222,"assign0");
        view.Devices = savedDevices;

        view.PreviewScreen("player");
        media.Now = song;
        Settings.Face = WatchFace.Analog;
        view.TrimIdleBuffers();
        Frame(20000,12,true);
        Hit(150,160,"tools"); Hit(353,71,"batteries"); Hit(353,163,"adjust"); Hit(353,250,"tools");
        Hit(100,467,"session"); Hit(302,467,"trackers",true); Hit(357,70,"back",true);
        view.UpdateVersion = "1.12";
        Hit(353,250,"update");
        view.UpdateVersion = "";
        Settings.Layout.Choose(true, WatchWidget.Trackers);
        Check(Settings.Layout.Right == WatchWidget.Session, "swap duplicate widgets");
        Settings.Face = WatchFace.Digital;
        Check(Frame(21000,12,true), "switch face");
        Hit(100,467,"tools"); Hit(302,467,"trackers");
        Settings.Face = WatchFace.Minimal;
        Check(Frame(22000,12,true), "minimal");
        Hit(302,467,"batteries");
        int redraws = 0;
        for (int i=1;i<=600;i++) if (Frame(22000 + i * 1000 / 60,12+i/60.0,true)) redraws++;
        Check(redraws == 0, "no texture updates on a static dial when playback advances");
        Console.WriteLine("Static dial redraws in 600 simulated frames: " + redraws);
        Settings.Layout.Lyrics = true;
        Settings.SmartWrist = false;
        Settings.Save(engine);
        Settings.Face = WatchFace.Music;
        Settings.SmartWrist = true;
        Array.Clear(Settings.Faces,0,Settings.Faces.Length);
        Settings.Load(engine);
        Check(!Settings.SmartWrist && Settings.Face == WatchFace.Minimal && Settings.Layout.Lyrics, "restore smart and face");
        Check(Settings.Faces[1].Left == WatchWidget.Trackers && Settings.Faces[0].Lyrics, "independent layouts");
        Check(WatchLayout.Parse(WatchFace.Music,"99").Lyrics && WatchLayout.Parse(WatchFace.Analog,"5").Left == WatchWidget.Session,
            "malformed and duplicate widget fallback");
        view.OnVisible(351,true,tick*34,true);
        view.OnVisible(351,true,tick*35,false);
        Check(Frame(34250,12) && view.Waking && Frame(34901,12) && !view.Waking, "wake rebuilds transient buffers");
        Settings.ReduceMotion = true;
        using (var perf = new Perf())
        using (var panel = new Panel(engine, new Vr(), media, perf) { Tab = 7, Lyrics = lyrics })
        {
            void TapPanel(int x, int y)
            {
                panel.Update();
                panel.Pointer(new Point(x,y), true);
                panel.Up();
            }
            TapPanel(230,366);
            TapPanel(880,245);
            Check(Settings.Face == WatchFace.Digital, "desktop face picker");
            TapPanel(951,380);
            Check(Settings.Layout.Left == WatchWidget.Controllers, "desktop widget picker");
            void BeginWidgetDrag(int x,int y,int destX,int destY)
            {
                panel.Update();
                panel.Pointer(new Point(x,y),true);
                panel.Pointer(new Point(destX,destY),false);
                panel.Update();
            }
            int beforeDrag=Settings.Layout.Code;
            BeginWidgetDrag(482,380,251,493);
            Check(Settings.Layout.Code==beforeDrag,"widget drag does not change live layout until dropped");
            panel.Up();
            Check(Settings.Layout.Right==WatchWidget.Session && Settings.Layout.Left==WatchWidget.Controllers,"drop onto preview");
            BeginWidgetDrag(244,490,138,492);
            panel.Up();
            Check(Settings.Layout.Left==WatchWidget.Session && Settings.Layout.Right==WatchWidget.Controllers,"swap by dragging preview widgets");
            beforeDrag=Settings.Layout.Code;
            BeginWidgetDrag(681,380,140,498);
            panel.Key(System.Windows.Forms.Keys.Escape,false);
            panel.Up();
            Check(Settings.Layout.Code==beforeDrag,"escape discards drag");
            BeginWidgetDrag(681,380,699,307);
            panel.Up();
            Check(Settings.Layout.Code==beforeDrag,"drop outside both slots does nothing");
            TapPanel(1168,441);
            TapPanel(681,380);
            Check(Settings.Layout.Right==WatchWidget.Trackers && Settings.Layout.Left==WatchWidget.Session,"keyboard-friendly right-side picker");
            Settings.Load(engine);
            Check(Settings.Layout.Right==WatchWidget.Trackers && Settings.Layout.Left==WatchWidget.Session,"persist dropped and picked widgets");
            TapPanel(850,316);
            Check(Settings.Layout.Lyrics, "desktop lyrics switch");
            TapPanel(1100,150);
            Check(!Settings.Layout.Lyrics && Settings.Layout.Left == WatchWidget.Song, "reset only this face");
            TapPanel(1190,580);
            Check(Settings.SmartWrist, "desktop smart wake");
            TapPanel(490,151);
            bool aod=Settings.WristAlwaysOn, gestures=Settings.WristGestures, peek=Settings.WristPeek;
            TapPanel(1142,411);
            TapPanel(1142,495);
            TapPanel(492,493);
            Check(Settings.WristAlwaysOn!=aod && Settings.WristGestures!=gestures &&
                Settings.WristPeek!=peek,"island display and touch toggles");
            Settings.Load(engine);
            Check(Settings.WristAlwaysOn!=aod && Settings.WristGestures!=gestures &&
                Settings.WristPeek!=peek,"persist island controls");
            TapPanel(1142,411);
            TapPanel(1142,495);
            TapPanel(492,493);
            TapPanel(58,150);
            panel.Update();
            Settings.Load(engine);
            Check(Settings.SmartWrist && Settings.Face == WatchFace.Digital && Settings.Faces[3].Lyrics, "save on desktop click");
        }
        // Exercise the real render path independently of SteamVR and WASAPI.
        Settings.ReduceMotion=false;
        Settings.Light=WatchLight.Auto;
        Settings.SmartGlance=true;
        using(var angleWatch=new WristView(engine,media))
        {
            bool originalSmartWrist=Settings.SmartWrist;
            Settings.SmartWrist=true;
            angleWatch.OnVisible(0,true,0,true);
            angleWatch.ReadingAngle(.41f,.68f);
            angleWatch.ReadingPose(true,tick);
            angleWatch.RenderFrame(now,tick,true,0);
            Check(angleWatch.Capsule,"peripheral glance stays compact");
            angleWatch.ReadingAngle(.81f,.94f);
            angleWatch.ReadingPose(true,tick*2);
            angleWatch.RenderFrame(now,tick*2,true,0);
            Check(!angleWatch.Capsule,"centered glance unfolds");
            Settings.SmartWrist=originalSmartWrist;
        }
        Settings.Face=WatchFace.Music;
        Settings.Visual=WatchVisual.Wave;
        Settings.Layout.Lyrics=false;
        Check(!Settings.NightAt(now.Date.AddHours(7)) && !Settings.NightAt(now.Date.AddHours(22).AddTicks(-1)) &&
              Settings.NightAt(now.Date.AddHours(22)) && Settings.NightAt(now.Date.AddHours(7).AddTicks(-1)), "night boundaries");
        var dayPalette = ExpressiveTheme.Current;
        Check(ExpressiveTheme.AtWrist(now).Accent != ExpressiveTheme.AtWrist(now.AddHours(1)).Accent &&
              ExpressiveTheme.Current==dayPalette, "night affects only the watch");
        using (var watch = new WristView(engine,media))
        {
            song.Playing=true;
            media.Now=song;
            long glanceOrigin=50*tick;
            bool Draw(int ms,bool reduced=false) => watch.RenderFrame(now,glanceOrigin+tick*ms/1000,reduced,42);
            watch.OnVisible(0,true,glanceOrigin,false);
            Check(Draw(0)&&watch.Capsule && watch.WatchBounds==new RectangleF(72,278,272,84),"capsule centered");
            Check(watch.Image.GetPixel(100,50).A==0 && watch.At(new PointF(200,40))=="" &&
                watch.At(new PointF(208,320))=="expand", "transparent noninteractive margin");
            Check(!Draw(650), "stable capsule without audio has no redraws");
            watch.ReadingPose(false,glanceOrigin+tick*66/100);
            Check(!Draw(1100)&&watch.WatchBounds.Height==84,"turning away cancels the dwell");
            watch.ReadingPose(true,glanceOrigin+tick*11/10);
            Draw(1361);
            Draw(1570);
            Check(watch.Capsule && watch.WatchBounds.Height>84 && watch.WatchBounds.Height<638 &&
                watch.At(new PointF(208,360))=="","no early press on moving transport");
            Draw(2900);
            Check(!watch.Capsule && watch.At(new PointF(80,52))=="tools" && watch.At(new PointF(203,101))=="tools",
                "open clock always leads to tools, never to capsule");
            Draw(3000);
            int transportPixel=watch.Image.GetPixel(208,362).ToArgb();
            float[] tone = new float[2048];
            for(int j=0;j<1024;j++)
            {
                tone[2*j]=(float)Math.Sin(j*2*Math.PI*20/1024);
                tone[2*j+1]=-tone[2*j];
            }
            engine.WatchAudio.Request();
            engine.WatchAudio.Push(tone,tone.Length);
            Check(Draw(3050) && watch.MeterActive && watch.DirtyPixels.Height<200 &&
                watch.Image.GetPixel(208,362).ToArgb()==transportPixel, "meter-only dirty region without transport changes");
            Check(!Draw(3060),"meter capped");
            engine.WatchAudio.Push(tone,tone.Length);
            Settings.Visual=WatchVisual.Spectrum;
            Check(Draw(3100),"spectrum");
            Settings.Visual=WatchVisual.Orbit;
            Check(Draw(3200),"orbit");
            song.AppId="other.player";
            engine.WatchAudio.Push(tone,tone.Length);
            Check(Draw(3250) && !watch.MeterActive,"ignore a different Windows media session");
            song.AppId="SpotifyAB.SpotifyMusic";
            Settings.Visual=WatchVisual.Off;
            Check(Draw(3300)&&!watch.MeterActive,"stop visualization");
            watch.SetExpanded(false,glanceOrigin+tick*4,false);
            Draw(4300);
            Check(watch.Capsule && watch.WatchBounds.Height<630,"fold back");
            Draw(5500);
            Check(watch.WatchBounds.Width==272 && watch.Image.GetPixel(90,70).A==0,"fold clears the entire previous image");
            watch.SetExpanded(true,glanceOrigin+tick*6,false);
            Draw(6100,true);
            Check(!watch.Capsule && !watch.IsAnimating,"reduce motion settles");
            var audio=new WatchAudio();
            float[] bands=new float[WatchAudio.Bands];
            audio.Push(tone,tone.Length);
            Check(!audio.Read(bands),"hidden analyzer ignores capture");
            audio.Request();
            audio.Push(tone,tone.Length);
            Check(audio.Read(bands)&&bands[21]>.7f&&bands[40]<.1f,"opposite phase stereo preserves 937 Hz");
            Check(!audio.Read(bands),"do not transform the same samples twice");
            Array.Clear(tone,0,tone.Length);
            audio.Push(tone,tone.Length);
            Check(audio.Read(bands)&&Array.TrueForAll(bands,v=>v==0),"digital silence");
            song.Playing=false;
        }
        foreach (WatchFace face in new[]{WatchFace.Analog, WatchFace.Digital, WatchFace.Minimal})
        {
            Settings.Face=face;
            using var dial=new WristView(engine,media);
            dial.OnVisible(0,true,50*tick,false);
            for(int ms=675;ms<=1500;ms+=25)
            {
                dial.RenderFrame(now,50*tick+ms*tick/1000,false,42);
                int lit=0;
                for(int y=30;y<354 && lit<10;y+=5)
                    for(int x=46;x<288;x+=5)
                    {
                        Color c=dial.Image.GetPixel(x,y);
                        if(c.A>160 && c.R>90) lit++;
                    }
                Check(lit>=10,"continuous Smart Glance content "+face+" "+ms);
            }
        }
        Settings.Face=WatchFace.Music;
        var update=new Updater();
        bool reportedUnavailable=false;
        try { update.ReadRelease("",404); } catch(Exception error){reportedUnavailable=error.Message.Contains("404");}
        Check(reportedUnavailable && !update.ReadRelease("{\"tag_name\":\"v1.0.0\"}",200), "missing release differs from old release");
        DateTime utc=DateTime.UtcNow;
        Check(Updater.CheckDue(utc.AddDays(1).ToString("o"),utc) && !Updater.CheckDue(utc.ToString("o"),utc), "recover after PC clock rollback");
        Settings.ReduceMotion=true;
        using (var perf = new Perf())
        using (var screen = new Panel(engine,new Vr(),media,perf))
        {
            screen.PreviewFaces();
            void PressAt(int x,int y){screen.Update();screen.Pointer(new Point(x,y),true);screen.Up();}
            PressAt(85,147);   // Placement
            PressAt(394,432);  // Right wrist
            PressAt(498,147);  // Smart Island
            PressAt(440,335);  // Smart Glance
            PressAt(365,147);  // Display
            PressAt(1110,345);
            PressAt(911,470);
            Settings.Load(engine);
            Check(Settings.Wrist==2 && !Settings.SmartGlance && Settings.Light==WatchLight.Night &&
                Settings.Visual==WatchVisual.Spectrum,"display controls saved");
        }
        System.IO.File.Delete(System.IO.Path.Combine(Settings.Dir, "settings.txt"));
        System.IO.Directory.Delete(Settings.Dir);
        Console.WriteLine($"{checks} checks and idle frame passed.");
        return 0;
    }
}
