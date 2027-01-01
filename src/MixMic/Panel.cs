using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace MixMic;

internal sealed partial class Panel : IDisposable
{
	public const int Width = 1280;
	public const int Height = 720;
	private static readonly Rectangle Canvas = new Rectangle(0, 0, Width, Height);
	private static readonly Rectangle Content = new Rectangle(24, 114, 1232, 513);
	private static readonly Rectangle[] Changed = { Canvas };
	private static readonly Rectangle[] Unchanged = Array.Empty<Rectangle>();
	private const int WatchTab = 11;
	private static readonly (int Page, string Fr, string En, string Glyph)[] Destinations =
	{
		(0, "Lecteur", "Player", "music"),
		(1, "Mixage", "Mixer", "mix"),
		(8, "Paroles", "Lyrics", "lyrics"),
		(4, "Micro", "Mic", "mic"),
		(WatchTab, "Montre", "Watch", "watch"),
		(7, "Réglages", "Settings", "settings")
	};

	private sealed class Target
	{
		public string Id;
		public RectangleF Area;
		public Action Activate;
		public Action<float> Change;
		public Action Finish;
		public Action Cancel;
		public float Value;
		public float Step;
		public bool Persist;
		public float TrackLeft;
		public float TrackRight;
		public WatchWidget? Widget;
	}

	private readonly Engine engine;
	private readonly Vr vr;
	private readonly Media media;
	private readonly Perf perf;
	private readonly List<Target> targets = new List<Target>();
	private Graphics g;
	private Target drag;
	private string hover = "";
	private string focus = "";
	private string pressed = "";
	private Target held;
	private Point pointer;
	private bool pointerInside;
	private long pressReleaseAt;
	private MotionSpring railMotion = new MotionSpring(0);
	private MotionSpring entrySpatial = new MotionSpring(1);
	private MotionSpring mixerEntry = new MotionSpring(1);
	private long mixerEntryAt;
	private MotionSpring entryEffects = new MotionSpring(1);
	private MotionSpring exitEffects = new MotionSpring(0);
	private MotionSpring pressMotion = new MotionSpring(0);
	private readonly Dictionary<string, (MotionSpring Thumb, MotionSpring Ink)> switchMotion =
		new Dictionary<string, (MotionSpring, MotionSpring)>();
	private readonly Dictionary<string, (MotionSpring Shape, MotionSpring Color)> connectedMotion =
		new Dictionary<string, (MotionSpring, MotionSpring)>();
	private Bitmap outgoing;
	private readonly ColorMatrix fadeMatrix = new ColorMatrix();
	private readonly ImageAttributes fadeAttributes = new ImageAttributes();
	private bool controlsMoving;
	private readonly Dictionary<string, MotionSpring> sliderMotion = new Dictionary<string, MotionSpring>();
	private long frameTime;
	private int page;
	private int settingsPage;
	private int signature;
	private bool invalid = true;
	private bool moving;
	private float scale;

	public event Action Hovered;
	public Lyrics Lyrics;
	public Action<int> CalibrateWrist;
	public Action<int> AlignWrist;
	public Action<int> FitWrist;
	public Action<int> CancelWristAlignment;
	public Action<int, bool> FinishWristPlacement;
	public Func<int, WristPlacement> PreviewWristPlacement;
	public Func<int, WristAlignment> WristAlignmentStatus;
	public Action<bool> SetStartup;
	public Action<string> SetLanguage;
	public Updater Updater;
	public Action DismissUpdate;
	public string PendingVersion => Updater?.State == Updater.Available &&
		Updater.Latest != Settings.DismissedVersion ? Updater.Latest : "";
	public bool StartWithWindows;
	public bool AskStartup;
	public bool Auto;
	public bool NoiseSuppression;
	public bool RoundCorners;
	public bool OutputBluetooth;
	public string OutputName = "";
	public int CableBuffer;
	public Bitmap Image { get; private set; }
	public bool Busy => moving || invalid || controlsMoving;
	public ExpressiveTheme Theme => ExpressiveTheme.Current;
	public int Tab { get => page; set => Navigate(value); }

	public Panel(Engine engine, Vr vr, Media media, Perf perf)
	{
		this.engine = engine;
		this.vr = vr;
		this.media = media;
		this.perf = perf;
		try { friendCount=VrChatLog.LoadFriends().Count; }
		catch(Exception) { friendResult=L.T("Liste illisible. Colle un nouvel export VRCX.","Unreadable list. Paste a fresh VRCX export."); }
		SetScale(1);
	}

	public void Dispose()
	{
		ReleaseFacePreview();
		outgoing?.Dispose();
		fadeAttributes.Dispose();
		landscape.Dispose();
		Image?.Dispose();
	}

	public void SetScale(float factor)
	{
		if (Image != null && scale == factor) return;
		outgoing?.Dispose();
		outgoing = null;
		exitEffects.Snap(0);
		scale = factor;
		Image?.Dispose();
		Image = new Bitmap((int)(Width * scale), (int)(Height * scale), PixelFormat.Format32bppArgb);
		invalid = true;
	}

	public Rectangle Pixels(Rectangle area) => Rectangle.FromLTRB((int)Math.Floor(area.Left * scale),
		(int)Math.Floor(area.Top * scale), (int)Math.Ceiling(area.Right * scale), (int)Math.Ceiling(area.Bottom * scale));

	public void Paint(Graphics target, Rectangle area)
	{
		if (area.Width <= 0 || area.Height <= 0) return;
		target.InterpolationMode = InterpolationMode.Bilinear;
		target.DrawImage(Image, area);
	}

	public void Redraw() => invalid = true;

	private static int Group(int tab) => tab switch
	{
		1 or 2 or 3 => 1,
		8 => 2,
		4 or 5 or 10 => 3,
		WatchTab => 4,
		6 or 7 or 9 => 5,
		_ => 0
	};

	private void Navigate(int target, int section = 0)
	{
		if (page == target && settingsPage == section) return;
		LeaveSection();
		lyricOptions=false;
		lyricSync=false;
		lyricImportStatus="";linkRequestKey=null;
		long now = Stopwatch.GetTimestamp();
		BeginMotion(now, delayMixer: target == 0);
		Move(ref railMotion, Group(target), MotionTokens.DesktopSpatialDefault, now);
		page = target;
		ReleaseFacePreview();
		settingsPage = section;
		focus = hover = "";
		invalid = true;
	}

	private static void Move(ref MotionSpring spring, float target, SpringSpec spec, long now)
	{
		if (MotionPreferences.Reduced) spring.Snap(target);
		else if (spring.Target != target) spring.Retarget(target, spec, now);
	}

	private void BeginMotion(long now, bool delayMixer = false)
	{
		outgoing?.Dispose();
		outgoing = null;
		if (MotionPreferences.Reduced || Image == null) return;
		outgoing = Image.Clone(Pixels(Content), PixelFormat.Format32bppPArgb);
		// Keep any velocity when navigating again before entry has settled.
		entrySpatial.Advance(now);
		if (!entrySpatial.IsActive) entrySpatial.Snap(0);
		entrySpatial.Retarget(1, MotionTokens.DesktopSpatialDefault, now);
		entryEffects.Snap(0);
		entryEffects.Retarget(1, MotionTokens.DesktopEffectsDefault, now);
		exitEffects.Snap(1);
		exitEffects.Retarget(0, MotionTokens.DesktopEffectsFast, now);
		if (delayMixer)
		{
			mixerEntry.Snap(0);
			mixerEntryAt = now + Stopwatch.Frequency * 40 / 1000;
		}
		else
		{
			mixerEntry.Snap(1);
			mixerEntryAt = 0;
		}
	}

	public IReadOnlyList<Rectangle> Update()
	{
		frameTime = Stopwatch.GetTimestamp();
		int next = Fingerprint();
		bool wasMoving = moving;
		if (pressReleaseAt != 0 && frameTime >= pressReleaseAt)
		{
			pressReleaseAt = 0;
			Move(ref pressMotion, 0, MotionTokens.DesktopSpatialDefault, frameTime);
		}
		railMotion.Advance(frameTime);
		entrySpatial.Advance(frameTime);
		if (mixerEntryAt != 0 && frameTime >= mixerEntryAt)
		{
			mixerEntry.Retarget(1, MotionTokens.DesktopSpatialFast, mixerEntryAt);
			mixerEntryAt = 0;
		}
		mixerEntry.Advance(frameTime);
		entryEffects.Advance(frameTime);
		exitEffects.Advance(frameTime);
		pressMotion.Advance(frameTime);
		if (MotionPreferences.Reduced)
		{
			railMotion.Snap(Group(page));
			entrySpatial.Snap(1); entryEffects.Snap(1); exitEffects.Snap(0);
			mixerEntry.Snap(1);
			mixerEntryAt = 0;
			pressMotion.Snap(0);
		}
		if (outgoing != null && !exitEffects.IsActive)
		{
			outgoing.Dispose();
			outgoing = null;
		}
		moving = railMotion.IsActive || entrySpatial.IsActive || mixerEntryAt != 0 ||
			mixerEntry.IsActive || entryEffects.IsActive ||
			exitEffects.IsActive || pressMotion.IsActive || pressReleaseAt != 0 || controlsMoving;
		if (!invalid && signature == next && !moving && !wasMoving) return Unchanged;
		signature = next;
		invalid = false;
		Draw();
		return Changed;
	}

	private int Fingerprint()
	{
		int state = 17;
		void Mix<T>(T value) => state = unchecked(state * 31 + EqualityComparer<T>.Default.GetHashCode(value));
		Mix(PendingVersion); Mix(Wallpaper.Revision); Mix(Settings.BackgroundDim); Mix(Settings.CardOpacity); Mix(Settings.WristImage);
		Mix(Theme); Mix(Settings.ReduceMotion); Mix(page); Mix(settingsPage); Mix(AskStartup); Mix(vr.Connected);
		Mix(engine.Enabled); Mix(engine.SourceFound); Mix(engine.MicFound); Mix(engine.VoiceMuted);
		Mix(engine.SourceApp); Mix(engine.Error);
		switch (page)
		{
		case 0:
		case 8:
			NowPlaying track = media.Now;
			Mix(track?.Title); Mix(track?.Artist); Mix(track?.Playing); Mix(track?.Duration);
			double position = track?.Current ?? 0;
			musicPulse=!MotionPreferences.Reduced && perf.Frames.Level==0 && LyricAmbience.Matches(engine,track)
				&& (page==0 || Settings.Lyrics && Lyrics?.Current?.State==LyricsSet.Synced) ? engine.BeatPulse : 0;
			Mix((int)(musicPulse*10));Mix(perf.Frames.Level);
			Mix((int)(position * (page == 0 ? 3 : 1)));
			Mix(track?.CanPrevious); Mix(track?.CanNext); Mix(track?.CanToggle); Mix(track?.CanSeek);
			if (page == 0)
			{
				Mix(media.Cover); Mix(engine.Volume); Mix(engine.Duck); Mix(engine.DuckAmount);
				Mix(engine.Spotify.Gain); Mix(engine.Spotify.Muted);
				Mix((int)(engine.Peak * 16));
			}
			else
			{
				LyricsSet set = LyricsForTrack(track);
				Mix(media.Cover);
				Mix(Settings.LyricFlow);Mix(Settings.LyricsOnline);Mix(lyricOptions);Mix(lyricImportStatus);
				Mix(lyricSync);Mix(Settings.LyricOffsetMs);Mix(Settings.IslandColors);
				Mix(set); Mix(Settings.Lyrics); Mix(Settings.Wrist); Mix(Settings.Layout.Lyrics);
				if (set?.State == LyricsSet.Synced)
				{
					position=LyricsSet.CaptionTime(position);
					int line = set.LineAt(position);
					Mix(set.Interlude(line,position)>=0);
					Mix(line);
					Mix(set.VisualWord(line, position, MotionPreferences.Reduced));
					if(perf.Frames.Level<2)Mix(LyricsWordProgress(set, position, line));
				}
			}
			break;
		case 1:
			Mix(engine.Sources); Mix(engine.CablePresent); Mix(engine.SourceConflict);
			Mix((int)(engine.Peak * 16));
			break;
		case 2:
			Mix(engine.Eq.Enabled); Mix((int)(engine.LimiterDb * 3));
			foreach (float value in engine.Eq.Gains) Mix(value);
			break;
		case 3:
			Mix(engine.Duck); Mix(engine.DuckAmount); Mix(engine.DuckSensitivity); Mix(engine.DuckRecovery);
			Mix(engine.SmartGain); Mix(engine.GainStrength); Mix(engine.VoiceThroughApp); Mix(engine.VoiceMuted);
			Mix((int)(engine.DuckReduction*100)); Mix((int)(engine.SmartGainDb*10)); Mix((int)(engine.LimiterDb*10));
			break;
		case 4:
		case 5:
			Mix(micStudio);Mix(engine.VoiceLevel);Mix(engine.VoiceClean);Mix(engine.RememberMics);
			Mix(engine.SmartGate);
			if(micStudio)
			{
				if(engine.SmartGate)Mix((int)engine.VoiceDsp.GateDb);
				Mix(engine.VoiceDsp.Attenuating);Mix(engine.VoiceDsp.Overloaded);
				Mix((int)(engine.VoiceDsp.GainDb*10));Mix(engine.VoiceThroughApp);
			}
			Mix(engine.VoiceEffectActive);
			Mix(engine.Mics); Mix(engine.MicId); Mix(engine.HeadsetPresent); Mix(engine.DenoiseActive);
			Mix(engine.DenoiseError); Mix(engine.Denoise); Mix(engine.VoiceVolume); Mix((int)(engine.VoicePeak * 18));
			Mix(engine.Cable); Mix(engine.CablePresent); Mix(engine.LowLatency); Mix(engine.FastBroken);
			Mix((int)engine.VoiceDelayMs); Mix(engine.Underruns); Mix(CableBuffer); Mix(OutputBluetooth); Mix(OutputName);
			break;
		case 10:
			Mix(engine.VoiceChange); Mix(engine.VoicePitch); Mix(engine.VoiceTone); Mix(engine.VoiceEffectActive);
			Mix(engine.CanChangeVoice); Mix(NoiseSuppression); Mix(engine.DenoiseActive);
			if (!MotionPreferences.Reduced) Mix((int)(engine.VoicePeak * 18));
			break;
		case 6:
			Mix(perf.Frames.VrSample);Mix(perf.Frames.Level);Mix(perf.Frames.VrLevel);
			Mix(perf.Version);
			break;
		case 7:
		case WatchTab:
			if (page == WatchTab)
			{
				Mix(Settings.FreeWrist); Mix(Settings.AvatarOsc); Mix(vr.AutoHand); Mix(vr.ContactState);
				Mix(vr.Stereo.Saved); Mix(vr.Stereo.Active); Mix(vr.Stereo.Ready);
				if (settingsPage == 0)
				{
					Mix(vr.StereoWatchRecognized); Mix(vr.StereoAvailable); Mix(vr.Stereo.Status); Mix(vr.Stereo.Count);
					Mix(vr.Stereo.WidthMm); Mix(vr.Stereo.ErrorPixels); Mix(vr.Stereo.CaptureMs);
					Mix(vr.Dev.Open); Mix(EditingHand);
				}
			}
			if (settingsPage == 11)
			{
				Mix(Stopwatch.GetTimestamp() / (Stopwatch.Frequency / 8));
				Mix(vr.Dev.Open); Mix(vr.Dev.Lead); Mix(vr.Dev.Bypass); Mix(vr.Dev.Recording);
				Mix(vr.Dev.Sync); Mix(vr.Dev.Smoothing); Mix(vr.Dev.Unsaved);
				Mix(vr.Dev.Automatic);
			}
			Mix(Auto); Mix(NoiseSuppression); Mix(StartWithWindows); Mix(Settings.CloseToTray); Mix(Settings.WristAmoled);
			Mix(Settings.CustomColor); Mix(Settings.Updates); Mix(Settings.Wrist); Mix(Settings.Lyrics); Mix(Settings.Lang);
			if(settingsPage==12){Mix(Settings.SignalAlerts);Mix(IslandServer?.Signals.Status);Mix(IslandServer?.Signals.Cooldown??0);Mix(IslandServer?.GameAttached==true);Mix(Settings.HideProfile);Mix(IslandServer?.Hides.Status);Mix(IslandServer?.Hides.Profile);Mix(IslandServer?.Local.Revision??0);Mix(Settings.SignalTrusted);Mix(Settings.Streamer);Mix(signalTab);Mix(signalPage);Mix(signalFeedback);}
			if (settingsPage >= 7 && settingsPage<=10)
			{
				Mix(Settings.IslandSize); Mix(Settings.SleepMode); Mix(Settings.LiveGlance); Mix(Settings.SmartGlance);
				Mix(Settings.WristAlwaysOn); Mix(Settings.WristGestures); Mix(Settings.WristPeek); Mix(Settings.SmartWrist);
				Mix(Settings.WristBrightness);Mix(Settings.SmartDnd);Mix(Settings.GroupMessages);
				Mix(Settings.Streamer); Mix(Settings.SoundDevice); Mix(Settings.SilentSounds); Mix(Settings.CustomSounds); Mix(friendResult); Mix(friendCount);
				Mix(Settings.SoundPulse); Mix(Settings.QuietNight); Mix(Settings.IslandGain); Mix(NotificationSound.Status); Mix(tone);
				Mix(Settings.SmartIsland); Mix(Settings.IslandColors); Mix(Settings.IslandTrackers);
				Mix(Settings.IslandSocket); Mix(IslandServer?.Running==true); Mix(IslandServer?.Failed==true);
				Mix(Settings.IslandVrChat); Mix(Settings.IslandSound); Mix(IslandServer?.Connections>0); Mix(IslandServer?.GameAttached==true);
			}
			if (settingsPage == 5 || settingsPage == 6)
			{
				Mix(Settings.Visual); Mix(Settings.Light); Mix(Settings.WristBrightness);
				Mix(Settings.Face); Mix(Settings.Layout.Code); Mix(Settings.SmartWrist); Mix(Settings.ClockStyle); Mix(editRight);
				Mix(vr.Devices); Mix(DateTime.Now.Ticks / TimeSpan.TicksPerMinute);
				var preview = media.Now;
				Mix(preview?.Title); Mix(preview?.Artist); Mix(preview?.Playing);
				if (Settings.Face == WatchFace.Music) Mix(media.Cover);
				if (Settings.Layout.Lyrics) Mix(Lyrics?.Current);
				if (Settings.Face == WatchFace.Music || Settings.Layout.Lyrics)
					Mix((int)(preview?.Current ?? 0));
				if (Settings.Layout.HasSession && vr.Connected)
					Mix((Stopwatch.GetTimestamp() - vr.WatchSessionStart) / (60 * Stopwatch.Frequency));
			}
			if (settingsPage == 2)
			{
				Mix(Settings.Model(placementHand)); Mix(vr.AutoHand); Mix(vr.AutoWidth);
				WristPlacement preview = PreviewWristPlacement?.Invoke(placementHand);
				WristPlacement placement = preview ?? (vr.AutoHand==placementHand ? vr.AutoTrim : placementHand == 1 ? Settings.WristLeft : Settings.WristRight);
				Mix(placementHand); Mix(preview != null); Mix(WristAlignmentStatus?.Invoke(placementHand));
				Mix(placement.X); Mix(placement.Y); Mix(placement.Z); Mix(placement.Scale);
				Mix(placement.Pitch); Mix(placement.Yaw); Mix(placement.Roll);
			}
			break;
		case 9:
			Mix(Updater?.State); Mix((int)((Updater?.Progress ?? 0) * 100)); Mix(Updater?.Latest);
			Mix(Updater?.Error); Mix(Settings.Updates);
			break;
		}
		return state;
	}

	private void Draw()
	{
		using Graphics graphics = Graphics.FromImage(Image);
		g = graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
		g.PixelOffsetMode = PixelOffsetMode.HighQuality;
		g.ScaleTransform(scale, scale);
		g.Clear(Color.Transparent);
		targets.Clear();
		controlsMoving = false;
		if (RoundCorners)
			Card(Canvas, Theme.Background, 23);
		else g.Clear(Theme.Background);
		if (Wallpaper.Active)
		{
			var saved = g.Save();
			if (RoundCorners)
			{
				using var mask = RoundPath(Canvas, 23);
				g.SetClip(mask, CombineMode.Intersect);
			}
			Wallpaper.Current.DrawPanel(g, Theme, scale);
			g.Restore(saved);
		}
		DrawTop();
		GraphicsState content = g.Save();
		g.SetClip(Content, CombineMode.Intersect);
		float enter = Clamp(entryEffects.Value);
		// The paint moves slightly while hit targets stay at their final positions.
		g.TranslateTransform(0, MotionPreferences.Reduced ? 0 : (1 - entrySpatial.Value) * 12);
		switch (page)
		{
		case 1: DrawSource(); break;
		case 2: DrawEqualizer(); break;
		case 3: DrawDynamics(); break;
		case 4: DrawMicrophone(); break;
		case 5: DrawLatency(); break;
		case 10: DrawVoiceChanger(); break;
		case 6: DrawPerformance(); break;
		case 7: DrawSettings(); break;
		case WatchTab: DrawWatch(); break;
		case 8: DrawLyrics(); break;
		case 9: DrawAbout(); break;
		default: DrawPlayer(); break;
		}
		g.Restore(content);
		if (enter < 1)
			Card(Content, Color.FromArgb((int)(160 * (1 - enter)), Theme.Background), 0);
		if (outgoing != null && exitEffects.Value > 0 && !MotionPreferences.Reduced)
		{
			fadeMatrix.Matrix33 = Clamp(exitEffects.Value);
			fadeAttributes.SetColorMatrix(fadeMatrix);
			g.DrawImage(outgoing, Content, 0, 0, outgoing.Width, outgoing.Height, GraphicsUnit.Pixel, fadeAttributes);
		}
		DrawNavigation();
		if (!AskStartup && draggingWidget && held?.Widget!=null && pointerInside) DrawWidgetGhost(held.Widget.Value);
		if (AskStartup) DrawStartup();
		g = null;
	}

	private void DrawTop()
	{
		string version = PendingVersion;
		if (page != 9 && version != "")
		{
			Button("new-version", new RectangleF(418, 36, 380, 53),
				L.F("MixMic {0} disponible", "MixMic {0} available", version),
				() => Navigate(9), filled: true, glyph: "arrow", restRadius: 27, persist: false);
			Button("later", new RectangleF(804, 36, 53, 53), "", DismissUpdate,
				glyph: "close", restRadius: 27, persist: false);
		}
		RectangleF mark = new RectangleF(32, 34, 57, 57);
		Card(mark, Theme.Accent, 21);
		Glyph(g, "wave", mark.X + 28, mark.Y + 28, 34, Theme.OnAccent);
		Text("MixMic", new RectangleF(103, 28, 190, 39), 32, Theme.Text, true);
		string caption = page switch
		{
			1 => L.T("Source audio", "Audio source"),
			2 => L.T("Égaliseur", "Equalizer"),
			3 => L.T("Dynamique", "Dynamics"),
			4 => L.T("Microphone", "Microphone"),
			10 => L.T("Voix", "Voice"),
			5 => L.T("Routage et latence", "Routing and latency"),
			6 => L.T("Performances", "Performance"),
			7 => L.T("Réglages", "Settings"),
			8 => L.T("Paroles", "Lyrics"),
			9 => L.T("Mises à jour", "Updates"),
			WatchTab => WatchCaption(),
			_ => L.T("En lecture", "Now playing")
		};
		Text(caption, new RectangleF(104, 67, 230, 23), 16, Theme.Muted);
		StatusPill(new RectangleF(913, 42, 154, 43), "mic", engine.VoiceMuted ? L.T("Micro coupé", "Mic muted")
			: engine.MicFound ? L.T("Micro ouvert", "Mic on") : L.T("Micro absent", "Mic missing"),
			engine.MicFound && !engine.VoiceMuted ? Theme.Alternate : Theme.Warning);
		StatusPill(new RectangleF(1078, 42, 170, 43), "headset", vr.Connected ? L.T("SteamVR actif", "SteamVR active")
			: L.T("SteamVR arrêté", "SteamVR off"), vr.Connected ? Theme.Accent : Theme.Muted);
	}

	private void StatusPill(RectangleF r, string glyph, string title, Color ink)
	{
		Card(r, Theme.Surface, r.Height / 2);
		Glyph(g, glyph, r.X + 23, r.Y + r.Height / 2, 21, ink);
		Text(title, new RectangleF(r.X + 39, r.Y, r.Width - 46, r.Height), 15, ink, true);
	}

	private void DrawNavigation()
	{
		RectangleF around = new RectangleF(220, 632, 840, 78);
		Card(around, Theme.SurfaceHigh, 30);
		float step = around.Width / Destinations.Length;
		float indicatorX = around.X + step * Math.Max(-.1f, Math.Min(Destinations.Length - .9f, railMotion.Value)) + step / 2;
		float stretch = Math.Min(18, Math.Abs(railMotion.Velocity) * .85f);
		RectangleF indicator = new RectangleF(indicatorX - 37 - stretch, around.Y + 8, 74 + 2 * stretch, 34);
		Card(indicator, Theme.Accent, 17);
		using GraphicsPath accent = RoundPath(indicator, 17);
		int selected = Group(page);
		for (int i = 0; i < Destinations.Length; i++)
		{
			var nav = Destinations[i];
			var box = new RectangleF(around.Left + step * i + 6, around.Top + 4, step - 12, around.Height - 8);
			string id = "destination-" + nav.Page;
			Add(id, box, () => Navigate(nav.Page), persist: false);
			float x = box.X + box.Width / 2;
			float y = around.Y + 25;
			if (hover == id && selected != i)
				Card(new RectangleF(x - 37, y - 17, 74, 34), ExpressiveTheme.Blend(Theme.SurfaceHigh, Theme.Text, .08f), 17);
			if (focus == id)
				MaterialPaint.Stroke(g, box, 20, Theme.Focus, 2);
			if (i == selected && !railMotion.IsActive)
				Glyph(g, nav.Glyph, x, y, 23, Theme.OnAccent);
			else
			{
				Glyph(g, nav.Glyph, x, y, 23, Theme.Muted);
				if (indicator.IntersectsWith(box))
				{
					GraphicsState clip = g.Save();
					g.SetClip(accent, CombineMode.Intersect);
					Glyph(g, nav.Glyph, x, y, 23, Theme.OnAccent);
					g.Restore(clip);
				}
			}
			Text(L.T(nav.Fr, nav.En), new RectangleF(box.X, around.Y + 44, box.Width, 24), 15,
				i == selected ? Theme.Text : Theme.Muted, i == selected, StringAlignment.Center);
		}
	}

	private Target Add(string id, RectangleF r, Action click, bool persist = true)
	{
		var item = new Target { Id = id, Area = r, Activate = click, Persist = persist };
		targets.Add(item);
		return item;
	}

	public void Pointer(Point point, bool down)
	{
		pointer = point;
		pointerInside = true;
		Target target = drag ?? targets.FindLast(t => t.Area.Contains(point));
		string next = target?.Id ?? "";
		if (hover != next)
		{
			hover = next;
			invalid = true;
			if (next.Length > 0) Hovered?.Invoke();
		}
		if (down)
		{
			focus = "";
			if (target == null) { invalid = true; return; }
			BeginPress(target.Id);
			invalid = true;
			if (target.Change != null) drag = target;
			else
			{
				held = target;
				if (held.Widget.HasValue) widgetOrigin=point;
			}
		}
		if (held?.Widget!=null && !down)
		{
			if(Math.Abs(point.X-widgetOrigin.X)>=6 || Math.Abs(point.Y-widgetOrigin.Y)>=6) draggingWidget=true;
			if(draggingWidget) invalid=true;
		}
		if (held != null)
			Move(ref pressMotion, held.Area.Contains(point) ? 1 : 0, MotionTokens.DesktopSpatialFast, Stopwatch.GetTimestamp());
		if (drag != null)
		{
			float v = Clamp((point.X - drag.TrackLeft) / (drag.TrackRight - drag.TrackLeft));
			drag.Change(v);
			invalid = true;
		}
	}

	public void Up()
	{
		Target released = drag;
		drag = null;
		Target clicked = held;
		held = null;
		ReleasePress();
		if (draggingWidget)
		{
			draggingWidget=false;
			if(!AskStartup && clicked?.Widget!=null && pointerInside && WidgetDropSide(pointer) is bool right)
				PlaceWidget(clicked.Widget.Value,right);
		}
		else if (released != null)
		{
			released.Finish?.Invoke();
			if (released.Persist) Persist();
		}
		else if (clicked != null && pointerInside && clicked.Area.Contains(pointer))
			Activate(clicked);
		invalid = true;
	}

	public void Leave()
	{
		pointerInside = false;
		if (draggingWidget) invalid=true;
		if (held != null)
			Move(ref pressMotion, 0, MotionTokens.DesktopSpatialDefault, Stopwatch.GetTimestamp());
		hover = "";
		invalid = true;
	}

	public void CancelPointer()
	{
		draggingWidget=false;
		if (drag == null && held == null) return;
		if (drag != null)
		{
			if (drag.Cancel != null) drag.Cancel();
			else drag.Change(drag.Value);
		}
		drag = held = null;
		pointerInside = false;
		hover = "";
		ReleasePress();
		invalid = true;
	}

	private void BeginPress(string id)
	{
		if (pressed != id) pressMotion.Snap(0);
		pressed = id;
		pressReleaseAt = 0;
		Move(ref pressMotion, 1, MotionTokens.DesktopSpatialFast, Stopwatch.GetTimestamp());
	}

	private void ReleasePress()
	{
		pressReleaseAt = 0;
		Move(ref pressMotion, 0, MotionTokens.DesktopSpatialDefault, Stopwatch.GetTimestamp());
	}

	private void Activate(Target target)
	{
		target.Activate?.Invoke();
		if (target.Persist) Persist();
	}

	private void Persist()
	{
		engine.Dirty = true;
		Settings.Save(engine);
	}

	public bool Key(Keys key, bool reverse)
	{
		if (key == Keys.Tab && targets.Count > 0)
		{
			int current = targets.FindIndex(target => target.Id == focus);
			int step = reverse ? -1 : 1;
			if (current < 0 && reverse) current = 0;
			focus = targets[(current + step + targets.Count) % targets.Count].Id;
			invalid = true;
			return true;
		}
		if (key == Keys.Escape && (drag != null || held != null))
		{
			CancelPointer();
			return true;
		}
		if (key == Keys.Escape && page == WatchTab && settingsPage == 0 && (forgetStereo || vr.Stereo.Active))
		{
			if (forgetStereo) forgetStereo = false;
			else vr.CancelStereo();
			invalid = true;
			return true;
		}
		if (key == Keys.Escape && settingsPage != 0)
		{
			SettingsPage(ParentPage);
			return true;
		}
		Target active = targets.Find(t => t.Id == focus);
		if (active == null) return false;
		if (key == Keys.Enter || key == Keys.Space)
		{
			if (active.Activate == null) return false;
			BeginPress(active.Id);
			pressReleaseAt = Stopwatch.GetTimestamp() + (long)(Stopwatch.Frequency * .09);
			Activate(active);
			invalid = true;
			return true;
		}
		if (active.Change != null && (key == Keys.Left || key == Keys.Right))
		{
			active.Change(Clamp(active.Value + (key == Keys.Left ? -active.Step : active.Step)));
			active.Finish?.Invoke();
			if (active.Persist) Persist();
			invalid = true;
			return true;
		}
		return false;
	}

	private void Card(RectangleF r, Color? color = null, float radius = 28)
	{
		Color fill = color ?? Theme.Surface;
		if (Wallpaper.Active && r.Height >= 100 && r.Width >= 255 && fill.A == 255 &&
			(fill == Theme.Surface || fill == Theme.SurfaceLow || fill == Theme.Container || fill == Theme.TertiaryContainer))
			fill = Glass(fill);
		MaterialPaint.Fill(g, r, radius, fill);
	}

	private Color Glass(Color surface)
	{
		// Cap the light contribution of a white photo under body text.
		float minimum = Math.Max(0, 1 - .25f / Math.Max(.01f, 1 - Settings.BackgroundDim));
		return Color.FromArgb((int)(255 * (minimum + (1 - minimum) * Settings.CardOpacity)), surface);
	}

	private void Text(string text, RectangleF r, int size, Color? color = null, bool strong = false,
		StringAlignment align = StringAlignment.Near, bool wrap = false)
		=> MaterialPaint.Text(g, text, r, size, color ?? Theme.Text, strong, align, wrap);

	private RectangleF ControlShape(string id, RectangleF bounds, bool selected, out float radius, bool pill,
		float? restRadius = null)
	{
		float progress = PressLevel(id);
		float inset = Math.Min(bounds.Width, bounds.Height) * .035f * progress;
		float rest = restRadius ?? (selected && !pill ? 15 : pill ? bounds.Height / 2 : 23);
		radius = Math.Max(8, rest * (1 - .38f * progress));
		return RectangleF.Inflate(bounds, -inset, -inset);
	}

	private float PressLevel(string id) => pressed == id ? Math.Max(-.12f, Math.Min(1.12f, pressMotion.Value)) : 0;

	private void Button(string id, RectangleF r, string label, Action click, bool filled = false,
		string glyph = null, bool enabled = true, bool selected = false, float? restRadius = null,
		bool joinLeft = false, bool joinRight = false, float? innerRadius = null, bool persist = true)
	{
		if (enabled && click != null) Add(id, r, click, persist);
		RectangleF box = ControlShape(id, r, selected, out float radius, pill: filled && !selected, restRadius);
		float selection = selected ? 1 : 0, selectionColor = selection;
		if (joinLeft || joinRight)
		{
			if (!connectedMotion.TryGetValue(id, out var motion))
				motion = (new MotionSpring(selection), new MotionSpring(selection));
			AdvanceControl(ref motion.Shape, selection, MotionTokens.DesktopSpatialFast);
			AdvanceControl(ref motion.Color, selection, MotionTokens.DesktopEffectsFast);
			connectedMotion[id] = motion;
			selection = Clamp(motion.Shape.Value);
			selectionColor = Clamp(motion.Color.Value);
		}
		Color background = filled ? Theme.Accent : ExpressiveTheme.Blend(Theme.SecondaryContainer, Theme.Accent, selectionColor);
		Color ink = filled ? Theme.OnAccent : ExpressiveTheme.Blend(Theme.OnSecondaryContainer, Theme.OnAccent, selectionColor);
		if (!enabled)
		{
			background = ExpressiveTheme.Blend(Theme.SurfaceHigh, Theme.Text, .12f);
			ink = ExpressiveTheme.Blend(background, Theme.Text, .40f);
		}
		else
		{
			float state = Math.Max(hover == id ? .08f : 0, Math.Max(focus == id ? .10f : 0, .12f * Clamp(PressLevel(id))));
			if (state > 0) background = ExpressiveTheme.Blend(background, ink, state);
		}
		float inside = innerRadius ?? (8 + 8 * selection + 3 * Clamp(PressLevel(id)));
		float left = joinLeft ? inside : radius;
		float right = joinRight ? inside : radius;
		MaterialPaint.Fill(g, box, left, right, background);
		if (focus == id)
			MaterialPaint.Stroke(g, RectangleF.Inflate(box, -2, -2), left, right, right, left, Theme.Focus, 2);
		if (glyph != null && string.IsNullOrEmpty(label))
		{
			if (id == "track-play")
				MaterialPaint.TransportIcon(g, r.X + r.Width / 2, r.Y + r.Height / 2, 58 - 6 * PressLevel(id), ink, playbackShape.Value);
			else Glyph(g, glyph, r.X + r.Width / 2, r.Y + r.Height / 2, Math.Min(r.Height > 90 ? 48 : 35, r.Height - 12), ink);
			return;
		}
		if (glyph != null)
		{
			Glyph(g, glyph, r.X + 26, r.Y + r.Height / 2, 22, ink);
			r.X += 42;
			r.Width -= 52;
		}
		Text(label, r, r.Height >= 56 ? 19 : 17, ink, true, glyph == null ? StringAlignment.Center : StringAlignment.Near);
	}

	private void Toggle(string id, RectangleF r, string title, string detail, bool on, Action flip, bool enabled = true)
	{
		if (enabled) Add(id, r, flip);
		float cy = r.Y + r.Height * .5f;
		bool described = !string.IsNullOrWhiteSpace(detail);
		RectangleF label = new RectangleF(r.X + 15, cy - (described ? 24 : 14), r.Width - 96, 27);
		Text(title, label, 19, enabled ? Theme.Text : Theme.Muted, true);
		if (described) Text(detail, new RectangleF(label.X, cy + 2, label.Width, 23), 14, Theme.Muted);
		var track = new RectangleF(r.Right - 67, cy - 16, 52, 32);
		float target = on ? 1 : 0;
		if (!switchMotion.TryGetValue(id, out var motion))
			motion = (new MotionSpring(target), new MotionSpring(target));
		AdvanceControl(ref motion.Thumb, target, MotionTokens.DesktopSpatialFast);
		AdvanceControl(ref motion.Ink, target, MotionTokens.DesktopEffectsFast);
		switchMotion[id] = motion;
		float ink = Clamp(motion.Ink.Value);
		float pressedShape = Clamp(PressLevel(id));
		float cx = track.Left + 16 + 20 * Clamp(motion.Thumb.Value);
		if (hover == id && enabled)
			Card(new RectangleF(cx - 22, cy - 22, 44, 44), Color.FromArgb(25 + (int)(12 * pressedShape), Theme.Text), 22);
		Color fill = ExpressiveTheme.Blend(Theme.SurfaceHigh, Theme.Accent, ink);
		Color border = ExpressiveTheme.Blend(Theme.Outline, Theme.Accent, ink);
		Color thumb = ExpressiveTheme.Blend(Theme.Outline, Theme.OnAccent, ink);
		if (!enabled)
		{
			fill = ExpressiveTheme.Blend(Theme.Surface, fill, .35f);
			border = ExpressiveTheme.Blend(fill, border, .55f);
			thumb = ExpressiveTheme.Blend(Theme.Surface, Theme.Text, .42f);
		}
		Card(track, border, 16);
		Card(RectangleF.Inflate(track, -2, -2), fill, 14);
		float diameter = 16 + 8 * Clamp(motion.Thumb.Value);
		diameter += (28 - diameter) * pressedShape;
		Card(new RectangleF(cx - diameter / 2, cy - diameter / 2, diameter, diameter), thumb, diameter / 2);
		if (ink > .05f)
			Glyph(g, "check", cx, cy, 15, Color.FromArgb((int)(255 * ink), enabled ? Theme.Accent : fill));
		if (focus == id) MaterialPaint.Stroke(g, RectangleF.Inflate(track, 4, 4), 20, Theme.Focus, 2);
	}

	private void AdvanceControl(ref MotionSpring motion, float target, SpringSpec spec)
	{
		Move(ref motion, target, spec, frameTime);
		motion.Advance(frameTime);
		controlsMoving |= motion.IsActive;
	}

	private void Slider(string id, RectangleF r, string label, float value, Action<float> changed,
		bool enabled = true, string display = null, Action cancel = null, bool centered = false, bool persist = true,
		float step = .05f)
	{
		Color labelInk = enabled ? Theme.Text : Theme.Muted;
		bool emphasized = enabled && (focus == id || drag?.Id == id);
		sliderMotion.TryGetValue(id, out MotionSpring spring);
		AdvanceControl(ref spring, emphasized ? 1 : 0, MotionTokens.DesktopSpatialFast);
		sliderMotion[id] = spring;
		float amount = Clamp(spring.Value);
		Color idleInk = enabled && hover == id ? Theme.Accent : Theme.Muted;
		Text(label, new RectangleF(r.X + 2, r.Y, r.Width - 90, 25), 17, labelInk, true);
		string caption = display ?? Percent(value);
		float width = Math.Min(86, g.MeasureString(caption, GetFont(16, 2)).Width + 18);
		var valueArea = new RectangleF(r.Right - width, r.Y - 2 * spring.Value, width, 25);
		if (amount > 0)
			Card(valueArea, Color.FromArgb((int)(255 * amount), Theme.InverseSurface), 12);
		valueArea.Width -= 2 + 5 * amount;
		Text(caption, valueArea, 16, amount >= .46f ? Theme.InverseOnSurface : idleInk, true, StringAlignment.Far);
		float growth = 2 * spring.Value;
		RectangleF bar = new RectangleF(r.X + 4, r.Y + 35 - growth, r.Width - 8, 14 + 2 * growth);
		Track(id, bar, value, changed, enabled, persist: persist, cancel: cancel, centered: centered, step: step);
	}

	private void Track(string id, RectangleF bar, float value, Action<float> change, bool enabled,
		Action finish = null, bool persist = true, Action cancel = null, bool centered = false, float step = .05f)
	{
		float amount = Clamp(value);
		if (enabled)
		{
			var zone = Add(id, RectangleF.Inflate(bar, 10, 20 - bar.Height / 2), null, persist);
			zone.Change = change;
			zone.Finish = finish;
			zone.Cancel = cancel;
			zone.Value = amount;
			zone.Step = step;
			zone.TrackLeft = bar.X;
			zone.TrackRight = bar.Right;
		}
		float cx = bar.X + amount * bar.Width;
		float cy = bar.Y + bar.Height / 2;
		float thumbWidth = 5 - 2 * Clamp(PressLevel(id));
		float gap = 6 + thumbWidth / 2;
		float leftEnd = cx - gap, rightStart = cx + gap, mid = bar.X + bar.Width / 2;
		float outer = bar.Height / 2;
		Color active = enabled ? Theme.Accent : Theme.Outline;
		Color inactive = enabled ? Theme.SecondaryContainer : Theme.SurfaceLow;
		if (id == "track-seek")
		{
			active = Wallpaper.Active ? Theme.Text : Theme.OnAccent;
			inactive = Wallpaper.Active ? Theme.SecondaryContainer : ExpressiveTheme.Blend(Theme.Accent, active, .22f);
		}
		if (hover == id && enabled) inactive = ExpressiveTheme.Blend(inactive, Theme.Text, .08f);
		void Segment(float from, float to, float leftRadius, float rightRadius, Color color)
		{
			if (to > from)
				MaterialPaint.Fill(g, new RectangleF(from, bar.Y, to - from, bar.Height), leftRadius, rightRadius, color);
		}
		if (id == "track-seek" && media.Now?.Playing == true)
		{
			MaterialPaint.Wave(g, bar.Left + 3, leftEnd - 3, cy, 1, active);
			if (rightStart < bar.Right)
				Card(new RectangleF(rightStart, cy - 3, bar.Right - rightStart, 6), inactive, 3);
		}
		else
		{
			Segment(bar.Left, leftEnd, outer, 2, centered ? inactive : active);
			Segment(rightStart, bar.Right, 2, outer, inactive);
		}
		if (centered)
		{
			Segment(mid, leftEnd, 2, 2, active);
			Segment(rightStart, mid, 2, 2, active);
			if (bar.Left + 12 < leftEnd)
				Card(new RectangleF(bar.Left + 6, cy - 2, 4, 4), Theme.Muted, 2);
		}
		if (rightStart < bar.Right - 12)
			Card(new RectangleF(bar.Right - 10, cy - 2, 4, 4), id == "track-seek" ? active : Theme.Muted, 2);
		Card(new RectangleF(cx - thumbWidth / 2, cy - 17, thumbWidth, 34), active, thumbWidth / 2);
		if (focus == id)
			MaterialPaint.Stroke(g, new RectangleF(cx - 10, cy - 23, 20, 46), 10, id == "track-seek" ? active : Theme.Focus, 2);
	}

	private void Bar(RectangleF r, float progress, Color? color = null)
	{
		Card(r, Theme.Container, r.Height / 2);
		float width = Clamp(progress) * r.Width;
		if (width > 0)
			Card(new RectangleF(r.X, r.Y, width, r.Height), color ?? Theme.Accent, r.Height / 2);
	}

	// Section links stay visually distinct from segmented value selectors and actions.
	private void SectionLink(string id, RectangleF area, string label, bool selected, Action open)
	{
		Add(id, area, open, persist: false);
		if (!connectedMotion.TryGetValue(id, out var motion))
			motion = (new MotionSpring(selected ? 1 : 0), new MotionSpring(selected ? 1 : 0));
		AdvanceControl(ref motion.Shape, selected ? 1 : 0, MotionTokens.DesktopSpatialFast);
		AdvanceControl(ref motion.Color, selected ? 1 : 0, MotionTokens.DesktopEffectsFast);
		connectedMotion[id] = motion;
		float pulse = Clamp(PressLevel(id));
		var box = RectangleF.Inflate(area, -3, -3);
		if (hover == id || pulse > 0) Card(box, Color.FromArgb(20 + (int)(18 * pulse), Theme.Text), 19);
		if (focus == id) MaterialPaint.Stroke(g, box, 19, Theme.Focus, 2);
		Color ink = ExpressiveTheme.Blend(Theme.Muted, Theme.Accent, Clamp(motion.Color.Value));
		Text(label, area, 17, ink, true, StringAlignment.Center);
		float width = Math.Min(area.Width - 32, 76) * motion.Shape.Value;
		if (width > .5f) Card(new RectangleF(area.X + (area.Width - width) / 2, area.Bottom - 5, width, 4), Theme.Accent, 2);
	}

	private void SectionTabs(RectangleF r, params (int Page, string Label)[] tabs)
	{
		Card(r, Theme.SurfaceLow, 25);
		float w = r.Width / tabs.Length;
		for (int i = 0; i < tabs.Length; i++)
		{
			var tab = tabs[i];
			SectionLink("page-" + tab.Page, new RectangleF(r.X + w * i, r.Y, w, r.Height),
				tab.Label, page == tab.Page, () => Navigate(tab.Page));
		}
	}

	private static float Clamp(float value) => Math.Max(0, Math.Min(1, value));
	private static string Percent(float value) => (int)Math.Round(Clamp(value) * 100) + " %";

	internal static GraphicsPath RoundPath(RectangleF area, float radius) => MaterialPaint.Round(area, radius);
	internal static Font GetFont(int px, int face) => MaterialPaint.Font(px, face >= 2);
	internal static void Glyph(Graphics g, string icon, float x, float y, float size, Color color)
		=> MaterialPaint.Icon(g, icon, x, y, size, color);
	internal static string Time(double seconds)
	{
		int time = (int)Math.Max(0, seconds);
		return time < 3600 ? (time / 60) + ":" + (time % 60).ToString("00")
			: (time / 3600) + ":" + (time / 60 % 60).ToString("00") + ":" + (time % 60).ToString("00");
	}

	public static Bitmap Icon(int size, bool bar)
	{
		var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
		using var graphics = Graphics.FromImage(bitmap);
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		ExpressiveTheme palette = ExpressiveTheme.Current;
		if (!bar) MaterialPaint.Fill(graphics, new RectangleF(0, 0, size, size), size * .29f, palette.Accent);
		MaterialPaint.Icon(graphics, "wave", size / 2f, size / 2f, size * .66f, bar ? palette.Accent : palette.OnAccent);
		return bitmap;
	}
}
