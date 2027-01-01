using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;

namespace MixMic;

internal enum WristAlignment { None, Waiting, Aligned, Unavailable, Moving, Scaling }

internal sealed partial class WristView : IDisposable
{
	public const int W = 416;
	public const int H = 640;
	public const float WidthMeters = 0.102f;
	public const float HeightMeters = WidthMeters * H / W;

	private enum Screen { Player, Batteries, Placement, Words, Volume, Alerts, Timer }

	private static readonly Rectangle HeaderAction = new Rectangle(324, 37, 68, 68);
	private static readonly Rectangle ClockTile = new Rectangle(20, 15, 208, 108);
	private static readonly Rectangle MediaTile = new Rectangle(20, 132, 376, 174);
	private static readonly Rectangle Previous = new Rectangle(20, 320, 98, 80);
	private static readonly Rectangle Playback = new Rectangle(124, 315, 168, 90);
	private static readonly Rectangle Next = new Rectangle(298, 320, 98, 80);
	private static readonly Rectangle Microphone = new Rectangle(24, 542, 181, 72);
	private static readonly Rectangle Sending = new Rectangle(211, 542, 181, 72);
	private static readonly Rectangle BatterySummary = new Rectangle(232, 27, 86, 88);
	private static readonly Rectangle LeftPage = new Rectangle(24, 565, 78, 57);
	private static readonly Rectangle RightPage = new Rectangle(314, 565, 78, 57);
	private static readonly Rectangle AutoFit = new Rectangle(24, 133, 222, 58);
	private static readonly Rectangle Align = new Rectangle(252, 133, 140, 58);
	private static readonly Rectangle LeftAxis = new Rectangle(24, 244, 78, 61);
	private static readonly Rectangle RightAxis = new Rectangle(314, 244, 78, 61);
	private static readonly Rectangle Minus = new Rectangle(24, 421, 182, 54);
	private static readonly Rectangle Plus = new Rectangle(210, 421, 182, 54);
	private static readonly Rectangle Reset = new Rectangle(24, 484, 368, 52);
	private static readonly Rectangle Done = new Rectangle(24, 547, 368, 73);
	private static readonly RectangleF LyricCard = new RectangleF(20, 414, 376, 116);
	private static readonly RectangleF CurrentLyric = new RectangleF(34, 419, 322, 69);
	private static readonly RectangleF NextLyric = new RectangleF(34, 490, 337, 30);
	private static readonly (string Id, Rectangle Area)[] PlayerButtons =
	{
		("tools", ClockTile), ("words", Rectangle.Round(LyricCard)), ("adjust", HeaderAction), ("prev", Previous), ("play", Playback), ("next", Next),
		("mic", Microphone), ("send", Sending), ("batteries", BatterySummary)
	};
	private static readonly (string Id, Rectangle Area)[] WordButtons =
	{
		("back", HeaderAction),
		("mic", Microphone), ("send", Sending)
	};
	private bool MusicPage => screen == Screen.Player || screen == Screen.Words;
	private bool CanExpand => last.Lyrics?.State == LyricsSet.Synced && last.Lyrics.Lines.Length > 0;
	private static readonly (string Id, Rectangle Area)[] BatteryButtons =
	{
		("back", HeaderAction), ("battery-prev", LeftPage), ("battery-next", RightPage)
	};
	private static readonly (string Id, Rectangle Area)[] PlacementButtons =
	{
		("cancel", HeaderAction), ("fit", AutoFit), ("align", Align), ("axis-prev", LeftAxis), ("axis-next", RightAxis),
		("minus", Minus), ("plus", Plus), ("reset", Reset), ("done", Done)
	};
	private const int DevicesPerPage = 5;
	private const float OuterCorner = 38;
	private const float JoinedCorner = 10;

	private static readonly StringFormat Left = Format(StringAlignment.Near);
	private static readonly StringFormat Right = Format(StringAlignment.Far);
	private static readonly StringFormat Center = Format(StringAlignment.Center);
	internal Rectangle DirtyPixels { get; private set; } = new Rectangle(0,0,W,H);
	// Match a 60 Hz sweep even when a long note lasts 1.6 seconds.
	private const int WordFadeSteps = 100;
	private float lyricRest=-1;
	internal int RenderPressure;
	private int lastPressure;
	private float lyricPulse;
	private readonly LyricAmbience sky=new LyricAmbience();

	private static StringFormat Format(StringAlignment alignment) => new StringFormat(StringFormat.GenericTypographic)
	{
		Alignment = alignment,
		LineAlignment = StringAlignment.Center,
		Trimming = StringTrimming.EllipsisCharacter,
		FormatFlags = StringFormatFlags.NoWrap
	};
	private static readonly StringFormat Wrapped = new StringFormat(StringFormat.GenericTypographic)
	{
		LineAlignment = StringAlignment.Center,
		Trimming = StringTrimming.EllipsisWord,
		FormatFlags = StringFormatFlags.LineLimit
	};

	private static readonly StringFormat CenteredWrap = new StringFormat(Wrapped) { Alignment = StringAlignment.Center };

	private readonly Engine engine;
	private readonly Media media;
	private (LyricsSet Set, NowPlaying Track, bool Matches) lyricMatch;
	private string lastTitle;
	private int titleSize = 27;
	private bool hasImage;
	private Screen screen;
	private int batteryPage;
	private int axis;
	private int editingHand;
	private WristPlacement draftPlacement;
	private string pressedId = "";
	private string lastPress = "";
	private MotionSpring morphMotion = new MotionSpring(0);
	private MotionSpring screenMotion = new MotionSpring(0);
	private MotionSpring pressMotion = new MotionSpring(0);
	private MotionSpring pressEffects = new MotionSpring(0);
	private MotionSpring opticalMotion = new MotionSpring(1);
	private MotionSpring lyricMotion = new MotionSpring(-1);
	private long lyricSample;
	private double previousLyricPosition;
	private readonly LyricHighlight lyricHighlight = new LyricHighlight();
	private bool sweepingWord;
	private bool reducedLyrics, lastFlow;
	private (long Minute, string Title, string Artist, string Source, float Playing, int Position,
		int Duration, Bitmap Cover, int Controls, LyricsSet Lyrics, bool LyricsOn, int Line,
		int Word, int WordBlend, bool MicFound, bool MicMuted, bool Sending, bool SourceFound, string Hover, string Pressed,
		ExpressiveTheme Theme, Screen Screen, VrDeviceStatus[] Devices, int BatteryPage, int Axis, int Hand,
		float PlacementValue, WristAlignment Alignment, bool Reduced) last;

	public Lyrics Lyrics;
	public VrDeviceStatus[] Devices = Array.Empty<VrDeviceStatus>();
	public readonly Bitmap Image = new Bitmap(W, H, PixelFormat.Format32bppArgb);
	public Point? CursorPoint;
	public string UpdateVersion = "";
	public Action ShowUpdate;
	private string lastVersion = "";
	private static readonly RectangleF UpdateBadge = new RectangleF(24, 86, 161, 36);
	private Point? lastCursor;
	private (int Revision, bool Enabled, float Dim) lastPhoto;
	public string Hover = "";
	public string Pressed = "";
	public bool Adjusting => screen == Screen.Placement && editingHand != 0;
	public int CalibrationHand => Adjusting ? editingHand : 0;
	public WristPlacement CalibrationPlacement => Adjusting ? draftPlacement : null;
	public WristAlignment Alignment { get; private set; }
	public long AlignmentRequestedAt { get; private set; }
	public bool RecenterRequested { get; private set; }
	public bool IsAnimating => !Ambient && (MiniPlayer ? albumMorph.IsActive : Starting || Waking || Folding || IslandMoving || previouslyAnimating || sweepingWord);

	public WristView(Engine engine, Media media)
	{
		this.engine = engine;
		this.media = media;
	}

	private readonly MaterialPaint.AlbumLandscape landscape = new MaterialPaint.AlbumLandscape();

	internal void TrimIdleBuffers()
	{
		ReleaseAlbum();
		landscape.Clear();
		tileLayer?.Dispose();
		tileLayer = null;
	}

	public void Dispose()
	{
		ReleaseAlbum();
		ClearNotice();
		Inbox?.Clear();
		landscape.Dispose();
		tileLayer?.Dispose();
		Image.Dispose();
	}

	public string At(PointF point)
	{
		if(Ambient)return "";
		if (Calibrating) return CalibrationAt(point);
		if (Starting || Grabbing) return "";
		if(MiniPlayer)return MiniHit(point);
		if (Sleeping && !IslandShown) return PillContains(SleepBounds,74,point) ? "wake" : "";
		if(IslandShown && (Capsule || point.Y<Banner.Bottom))
		{
			if (islandText.Target<=0 || islandText.Value<=.7f) return "";
			if (Capsule) return PillContains(WatchBounds,WatchRadius,point) ? LiveHit(point) : "";
			return PillContains(Banner,BannerRadius,point) ? "notice" : "";
		}
		if (Capsule && screen==Screen.Player)
			return !Folding && PillContains(WatchBounds,WatchRadius,point) ? "expand" : "";
		if (Waking && screen != Screen.Player)
		{
			point.X = WakeX(point.X);
			point.Y = (point.Y - (H * .5f + 215) * (1 - WakeScale)) / WakeScale;
		}
		if (screen == Screen.Player)
		{
			if (Settings.Face != WatchFace.Music && point.Y < 313) return ClockHit(point);
			if (!Settings.Layout.Lyrics && point.Y >= 407 && point.Y < 541)
			{
				if (ContainsTile(LeftWidget, point, LeftWidget)) return WidgetAction(Settings.Layout.Left);
				if (ContainsTile(RightWidget, point, RightWidget)) return WidgetAction(Settings.Layout.Right);
				return "";
			}
			if (UpdateVersion != "" && ContainsTile(UpdateBadge, point, ClockTile)) return "update";
		}
		if (ToolsOpen) return ToolAt(point);
		if (screen == Screen.Batteries)
		{
			string hit = PowerAt(point);
			if (hit != null) return hit;
		}
		if(screen==Screen.Words && Lyrics?.Current?.Source=="lrc.red" &&
			new RectangleF(35,507,110,29).Contains(point))return "lyrics-red";
		var buttons = screen switch
		{
			Screen.Batteries => BatteryButtons,
			Screen.Words => WordButtons,
			Screen.Placement => PlacementButtons,
			_ => PlayerButtons
		};

		foreach (var target in buttons)
		{
			if (!ContainsTile(target.Area, point, target.Area)) continue;
			int required = target.Id switch { "prev" => 1, "play" => 2, "next" => 4, _ => 0 };
			if (required != 0 && (MediaControls(media.Now) & required) == 0) return "";
			return target.Id switch
			{
				"words" when media.Now == null && Devices.Length > 0 => "batteries",
				"words" when !CanExpand => "",
				"mic" when !engine.MicFound => "",
				"battery-prev" when batteryPage == 0 => "",
				"battery-next" when batteryPage >= LastBatteryPage => "",
				"fit" or "align" or "done" when Alignment == WristAlignment.Waiting => "",
				_ => target.Id
			};
		}
		return "";
	}

	private int MediaControls(NowPlaying track)
	{
		if (track == null)
			return engine.SourceFound && !engine.SourceIsCable ? 7 : 0;
		return (track.CanPrevious ? 1 : 0) | (track.CanToggle ? 2 : 0) | (track.CanNext ? 4 : 0);
	}

	public void Click(string id)
	{
		if(Ambient)return;
		if(id=="mini-open" || MiniPlayer){MiniAction(id);return;}
		if(id=="lyrics-red"){MixMic.Lyrics.OpenRed();return;}
		if (Calibrating) { CalibrationClick(id); return; }
		if (Starting || Grabbing) return;
		if (Sleeping && id == "wake")
		{
			sleep.Dismiss();
			if (Inbox != null) Inbox.Sleeping = false;
			hasImage = false;
			return;
		}
		if(HandleLive(id))return;
		if(id=="notice"){ActOnNotice();return;}
		if (screen==Screen.Player && id=="expand")
		{
			SetExpanded(true,Stopwatch.GetTimestamp(),MotionPreferences.Reduced);
			return;
		}
		if (id == "update" && screen == Screen.Player && UpdateVersion != "") { ShowUpdate?.Invoke(); return; }
		if (id == "tools" && screen == Screen.Player) { ChangeScreen(Screen.Volume); return; }
		if (id == "session" && screen == Screen.Player) { ChangeScreen(Screen.Timer); return; }
		if ((id == "trackers" || id == "batteries") && screen == Screen.Player)
		{
			selecting = null;
			int first = Array.FindIndex(Devices, d => d.Signal != TrackerState.Normal);
			bodyMode = first < 0 && id == "batteries" && Array.Exists(Devices, d => d.Tracker);
			bodySpring.Snap(bodyMode ? 1 : 0);
			if (first < 0 && id == "trackers") first = Array.FindIndex(Devices, d => d.Tracker);
			batteryPage = Math.Max(0, first) / DevicesPerPage;
			ChangeScreen(Screen.Batteries);
			return;
		}
		if (ToolsOpen) { ClickTool(id); return; }
		if (screen == Screen.Batteries && PowerClick(id)) return;
		NowPlaying track = media.Now;
		int available = MediaControls(track);
		switch (id)
		{
		case "adjust" when screen == Screen.Player && Settings.Wrist != 0:
			BeginPlacement(autoHand!=0?autoHand:Settings.Wrist);
			return;
		case "fit" when Adjusting:
			RequestWristFit(editingHand);
			return;
		case "align" when Adjusting && Alignment != WristAlignment.Waiting:
			RequestHeadAlignment(editingHand);
			return;
		case "words" when screen == Screen.Player && CanExpand:
			ChangeScreen(Screen.Words);
			return;
		case "back" when screen == Screen.Batteries || screen == Screen.Words:
			ChangeScreen(Screen.Player);
			return;
		case "battery-prev" when screen == Screen.Batteries && batteryPage > 0:
			batteryPage--;
			MoveContent();
			return;
		case "battery-next" when screen == Screen.Batteries && batteryPage < LastBatteryPage:
			batteryPage++;
			MoveContent();
			return;
		case "axis-prev" when Adjusting:
			axis = (axis + 6) % 7;
			return;
		case "axis-next" when Adjusting:
			axis = (axis + 1) % 7;
			return;
		case "minus" when Adjusting:
			Nudge(-1);
			return;
		case "plus" when Adjusting:
			Nudge(1);
			return;
		case "reset" when Adjusting:
			ClearAlignment();
			draftPlacement = EditingAuto?WristPlacement.Neutral:WristPlacement.Default;
			return;
		case "cancel" when screen == Screen.Placement:
			EndPlacement(save: false);
			return;
		case "done" when Adjusting && Alignment != WristAlignment.Waiting:
			EndPlacement(save: true);
			return;
		case "mic" when MusicPage && engine.MicFound:
			engine.VoiceMuted = !engine.VoiceMuted;
			break;
		case "send" when MusicPage:
			engine.Enabled = !engine.Enabled;
			break;
		case "prev" when screen == Screen.Player && (available & 1) != 0:
			if (track != null) media.Previous();
			else AppProcess.Command(engine.ProcessName, 12);
			return;
		case "play" when screen == Screen.Player && (available & 2) != 0:
			if (track != null) media.Toggle();
			else AppProcess.Command(engine.ProcessName, 14);
			return;
		case "next" when screen == Screen.Player && (available & 4) != 0:
			if (track != null) media.Next();
			else AppProcess.Command(engine.ProcessName, 11);
			return;
		default:
			return;
		}
		engine.Dirty = true;
		Settings.Save(engine);
	}

	private int autoHand;
	private WristPlacement autoTrim;
	private bool EditingAuto => autoTrim!=null && editingHand==autoHand;
	internal void BindAuto(int hand,WristPlacement trim)
	{
		// Never commit a draft from a different avatar or controller.
		if(Adjusting && (EditingAuto || editingHand==hand))EndPlacement(false);
		autoHand=hand;
		autoTrim=trim;
	}
	private WristPlacement Placement => draftPlacement ?? (EditingAuto?autoTrim:editingHand == 2 ? Settings.WristRight : Settings.WristLeft);
	private int LastBatteryPage => Math.Max(0, (Devices.Length - 1) / DevicesPerPage);

	private void SetPlacement(WristPlacement placement)
	{
		if(EditingAuto)
		{
			autoTrim.X=placement.X;autoTrim.Y=placement.Y;autoTrim.Z=placement.Z;
			autoTrim.Pitch=placement.Pitch;autoTrim.Yaw=placement.Yaw;autoTrim.Roll=placement.Roll;
			autoTrim.Scale=placement.Scale;
		}
		else if (editingHand == 2) Settings.WristRight = placement;
		else Settings.WristLeft = placement;
	}

	public void BeginPlacement(int hand)
	{
		if(StereoOwner?.Stereo.Applied==true || StereoOwner?.Stereo.Measuring==true)return;
		if (hand < 1 || hand > 2 || CalibrationHand == hand)
			return;
		Calibration?.Show(false);
		if (Adjusting) EndPlacement(save: false);
		editingHand = hand;
		draftPlacement = Placement.Copy();
		axis = EditingAuto?0:6;
		ClearAlignment();
		ChangeScreen(Screen.Placement);
	}

	public void RequestWristFit(int hand) => RequestAlignment(hand, true);
	public void RequestHeadAlignment(int hand) => RequestAlignment(hand, false);

	private void RequestAlignment(int hand, bool recenter)
	{
		BeginPlacement(hand);
		if (CalibrationHand != hand || !Adjusting || Alignment == WristAlignment.Waiting || Grabbing) return;
		if(EditingAuto)
		{
			ClearAlignment();
			if(recenter)draftPlacement.X=draftPlacement.Y=draftPlacement.Z=0;
			else draftPlacement.Pitch=draftPlacement.Yaw=draftPlacement.Roll=0;
			hasImage=false;
			return;
		}
		RecenterRequested = recenter;
		Alignment = WristAlignment.Waiting;
		AlignmentRequestedAt = Stopwatch.GetTimestamp();
	}

	public void CompleteHeadAlignment(WristPlacement placement)
	{
		if (!Adjusting || Alignment != WristAlignment.Waiting) return;
		if (placement != null) draftPlacement = placement;
		Alignment = placement != null ? WristAlignment.Aligned : WristAlignment.Unavailable;
		AlignmentRequestedAt = 0;
	}

	public void CancelHeadAlignment(int hand)
	{
		if (Adjusting && CalibrationHand == hand) ClearAlignment();
	}

	public void FinishPlacement(int hand, bool save)
	{
		if (!Adjusting || CalibrationHand != hand || (save && (Alignment == WristAlignment.Waiting || Grabbing))) return;
		EndPlacement(save);
	}

	private void ClearAlignment()
	{
		ResetGrab();
		RecenterRequested = false;
		Alignment = WristAlignment.None;
		AlignmentRequestedAt = 0;
	}

	private void EndPlacement(bool save)
	{
		if (save && draftPlacement != null && !Grabbing)
		{
			SetPlacement(draftPlacement.Copy());
			Settings.Save(engine);
		}
		draftPlacement = null;
		editingHand = 0;
		ClearAlignment();
		ChangeScreen(Screen.Player);
	}

	private void Nudge(int sign)
	{
		ClearAlignment();
		WristPlacement current = Placement.Copy();
		float step=EditingAuto?.001f:.005f,angle=EditingAuto?1:3;
		switch (axis)
		{
		case 0: current.X = Limit(current.X + sign * step, .2f); break;
		case 1: current.Y = Limit(current.Y + sign * step, .2f); break;
		case 2: current.Z = Limit(current.Z + sign * step, .2f); break;
		case 3: current.Pitch = Limit(current.Pitch + sign * angle, 180f); break;
		case 4: current.Yaw = Limit(current.Yaw + sign * angle, 180f); break;
		case 5: current.Roll = Limit(current.Roll + sign * angle, 180f); break;
		case 6: current.Scale = Math.Max(.75f, Math.Min(1.5f, current.Scale + sign * (EditingAuto?.01f:.05f))); break;
		}
		draftPlacement = current;
	}

	private static float Limit(float value, float range) => Math.Max(-range, Math.Min(range, value));

	private float DisplayedPlacement(WristPlacement p) => axis switch
	{
		0 => p.X,
		1 => p.Y,
		2 => p.Z,
		3 => p.Pitch,
		4 => p.Yaw,
		5 => p.Roll,
		_ => p.Scale
	};

	private void ChangeScreen(Screen next)
	{
		miniUntil=0;
		CloseReports();
		EndSlide();
		highlightedTracker=null;
		screen = next;
		MoveContent();
	}

	private void MoveContent()
	{
		long now = Stopwatch.GetTimestamp();
		if (MotionPreferences.Reduced)
		{
			screenMotion.Snap((float)screen);
			opticalMotion.Snap(1);
			return;
		}
		screenMotion.Retarget((float)screen, MotionTokens.WearSpatialDefault, now);
		opticalMotion.Advance(now);
		if (!opticalMotion.IsActive)
		{
			opticalMotion.Snap(.87f);
			opticalMotion.Retarget(1,
				MotionTokens.WearEffectsDefault, now);
		}
	}

	public void PreviewScreen(string name)
	{
		hasImage = false;
		ClearAlignment();
		draftPlacement = null;
		editingHand = 0;
		if (name == "volume") screen = Screen.Volume;
		else if (name == "alerts") screen = Screen.Alerts;
		else if (name == "chrono") screen = Screen.Timer;
		else if (name == "words") screen = Screen.Words;
		else if (name == "batteries" || name == "body")
		{
			selecting = null;
			bodyMode = name == "body";
			bodySpring.Snap(bodyMode ? 1 : 0);
			screen = Screen.Batteries;
			batteryPage = 0;
		}
		else if (name == "adjust")
		{
			screen = Screen.Placement;
			editingHand = Settings.Wrist;
			axis = 6;
		}
		else screen = Screen.Player;
		screenMotion.Snap((float)screen);
		tabSpring.Snap((int)screen - (int)Screen.Volume);
		opticalMotion.Snap(1);
		lyricMotion.Snap(-1);
		lyricSample = 0;
	}

	public bool Render(DateTime? previewTime = null) =>
		RenderFrame(previewTime ?? DateTime.Now, Stopwatch.GetTimestamp(), MotionPreferences.Reduced || previewTime.HasValue);

	internal bool RenderFrame(DateTime time, long tick, bool reduced, double? samplePosition = null)
	{
		night = Settings.NightAt(time);
		DirtyPixels = new Rectangle(0,0,W,H);
		ExpressiveTheme theme = IslandTheme(time,tick,reduced);
		if (Calibrating) return DrawCalibration(theme,tick);
		if (calibrationDrawn)
		{
			EndSlide();
			calibrationDrawn=false;
			hasImage=false;
			sleepMinute=-1;
		}
		if (toolDevVisible != (Calibration?.Available==true))
		{
			toolDevVisible=Calibration?.Available==true;
			hasImage=false;
		}
		StepIsland(tick,reduced);
		if(MiniPlayer)
		{
			if(tick<miniUntil && media.Now!=null && !IslandShown && !Sleeping && !Starting && !Waking && !Grabbing && !Capsule && MusicPage)
				return DrawMiniPlayer(time,theme);
			miniUntil=0;
			hasImage=false;
		}
		if (Sleeping && !IslandShown) return DrawSleeping(time);
		sleepMinute = -1;
		StepGlance(tick,reduced);
		if (reduced || Adjusting) FinishEntrance();
		double seconds = Starting ? (tick - introStart) / (double)Stopwatch.Frequency : 0;
		if (Starting && seconds >= IntroSeconds) FinishEntrance();
		if (Starting)
		{
			bloom.Advance(tick);
			wordmark.Advance(tick);
			clockIn.Advance(tick);
			clockOut.Advance(tick);
			reveal.Advance(tick);
			if (seconds < 9.4)
			{
				using var intro = BeginWatch(Image, theme);
				DrawIntro(intro, theme, seconds, time);
				hasImage = false;
				return true;
			}
		}
		if (Waking)
		{
			AdvanceWake(tick);
			if (tick - wakeStart >= WakeSeconds * Stopwatch.Frequency) FinishEntrance();
		}
		bool player = MusicPage;
		NowPlaying track = player ? media.Now : null;
		bool compact=Capsule && !Folding;
		StepVoice(tick,reduced,player && !Sleeping && !Folding && (!compact || !IslandShown || notice.Kind==IslandKind.Song));
		bool showWords = screen == Screen.Words || (screen == Screen.Player && !compact && Settings.Layout.Lyrics);
		LyricsSet lyrics = showWords && Settings.Lyrics && track != null ? Lyrics?.Current : null;
		if (lyricMatch.Set != lyrics || lyricMatch.Track != track)
			lyricMatch = (lyrics, track, lyrics != null && lyrics.Matches(track));
		if (!lyricMatch.Matches) lyrics = null;
		if (screen == Screen.Words && (lyrics?.State != LyricsSet.Synced || lyrics.Lines.Length == 0))
			ChangeScreen(Screen.Player);
		bool showMedia = screen == Screen.Player && Settings.Face == WatchFace.Music;
		Bitmap cover = (showMedia || screen==Screen.Words || Capsule || IslandShown) && track != null ? media.Cover : null;
		// Windows may fall back to another media session when the selected app is idle.
		string source=engine.SourceApp;
		bool matches=source=="@cable" || string.IsNullOrEmpty(source) || string.IsNullOrEmpty(track?.AppId) ||
			track.AppId.IndexOf(source,StringComparison.OrdinalIgnoreCase)>=0;
		bool usesMeter=!compact || notice==null || notice.Kind==IslandKind.Song;
		bool soundChanged=AdvanceMeter(tick,usesMeter && matches && (showMedia || Capsule) && track?.Playing==true, reduced);
		bool songNotice = IslandShown && notice.Kind == IslandKind.Song;
		bool showPosition = (showMedia && !compact) || songNotice;
		double position = showPosition || lyrics != null ? samplePosition ??
			(track?.Current ?? 0) : 0;
		float songProgress = songNotice && track?.Duration > 0 ? Unit((float)(position / track.Duration)) : -1;
		double captionTime=LyricsSet.CaptionTime(position);
		if(lastPressure!=RenderPressure){lastPressure=RenderPressure;hasImage=false;}
		lyricPulse=!DisplaySample && lyrics?.State==LyricsSet.Synced && matches && track?.Playing==true &&
			!reduced && RenderPressure==0 && !night ? engine.BeatPulse : 0;
		int line = lyrics?.State == LyricsSet.Synced ? lyrics.LineAt(captionTime) : -1;
		lyricRest=lyrics?.State==LyricsSet.Synced ? lyrics.Interlude(line,captionTime) : -1;
		int word = line >= 0 && lyricRest<0 ? lyrics.VisualWord(line, captionTime, reduced) : -1;
		UpdateLyricMotion(lyrics, line, captionTime, tick, reduced);
		// Reserve negative blend values for the three interlude dots.
		bool stepped=reduced || RenderPressure>=2;
		int wordBlend = lyricRest>=0 ? (stepped?-1:-1-(int)(lyricRest*100)) :
			word < 0 || stepped ? WordFadeSteps :
			(int)Math.Round(lyrics.WordProgress(line, word, captionTime) * WordFadeSteps);
		sweepingWord = (word >= 0 || lyricRest>=0) && !stepped && track?.Playing == true && wordBlend < WordFadeSteps;
		int controls = player ? MediaControls(track) : 0;
		batteryPage = Math.Min(batteryPage, LastBatteryPage);
		if (lastPress != Pressed)
		{
			lastPress = Pressed;
			if (Pressed != "" && Pressed != pressedId)
			{
				pressedId = Pressed;
				pressMotion.Snap(0);
				pressEffects.Snap(0);
			}
		}
		float target = player ? (track?.Playing == true ? 1 : 0) : morphMotion.Target;
		float down = Pressed == "" ? 0 : 1;
		if (reduced || (compact && !LiveActivity))
		{
			morphMotion.Snap(target);
			screenMotion.Snap((float)screen);
			pressMotion.Snap(0);
		}
		else
		{
			morphMotion.Advance(tick);
			screenMotion.Advance(tick);
			pressMotion.Advance(tick);
			if (morphMotion.Target != target) morphMotion.Retarget(target, MotionTokens.WearSpatialDefault, tick);
			if (pressMotion.Target != down)
				pressMotion.Retarget(down, down == 1 ? MotionTokens.WearSpatialFast : MotionTokens.WearSpatialDefault, tick);
		}
		pressEffects.Advance(tick);
		if (pressEffects.Target != down) pressEffects.Retarget(down, MotionTokens.WearEffectsFast, tick);
		if (reduced)
		{
			pressEffects.Snap(down);
			opticalMotion.Snap(1);
		}
		opticalMotion.Advance(tick);
		float move = screenMotion.Value - (float)screen;
		float press = pressMotion.Value;
		float morph = morphMotion.Value;
		var tools = ToolFrame(tick, reduced);
		bool detailsMoving = AdvanceDetails(tick, reduced || (compact && !LiveActivity), player, track);
		detailsMoving |= Animate(ref liveToggle,notice?.Key=="timer" ? (timer.IsRunning?1:0) : target,
			MotionTokens.WearSpatialDefault,tick,reduced || !compact || !LiveActivity);
		detailsMoving |= Animate(ref numeralWeight, Hover=="tools" ? 1 : 0,
			MotionTokens.WearSpatialDefault,tick,reduced || !player);
		if (screen != Screen.Batteries || reduced) bodySpring.Snap(bodyMode ? 1 : 0);
		else bodySpring.Advance(tick);
		bool animating = Starting || Waking || Folding || IslandMoving || detailsMoving || bodySpring.IsActive || alertSwitch.IsActive || tabSpring.IsActive || morphMotion.IsActive || screenMotion.IsActive || pressMotion.IsActive ||
			pressEffects.IsActive || opticalMotion.IsActive || lyricMotion.IsActive;
		var state = (player || screen == Screen.Batteries ? time.Ticks / TimeSpan.TicksPerMinute : 0, track?.Title, track?.Artist, track?.AppId,
			target, showPosition ? (int)position : 0, showPosition ? (int)(track?.Duration ?? 0) : 0, cover, controls, lyrics, Settings.Lyrics, line, word, wordBlend,
			player && engine.MicFound, player && engine.VoiceMuted, (player || screen == Screen.Volume) && engine.Enabled,
			player && engine.SourceFound, Hover, Pressed, theme, screen,
			screen == Screen.Placement ? null : Devices, batteryPage, axis, editingHand,
			Adjusting ? DisplayedPlacement(Placement) : 0, Alignment, reduced);
		var photo = (Wallpaper.Revision, Settings.WristImage, Settings.BackgroundDim);
		int minutes = SessionStart > 0 ? (int)Math.Max(0, (tick - SessionStart) / (60 * Stopwatch.Frequency)) : -1;
		var layout = (Settings.Face, Settings.Layout.Code, Settings.Layout.HasSession ? minutes : -1, L.Code);
		if(lastClockStyle!=Settings.ClockStyle){hasImage=false;lastClockStyle=Settings.ClockStyle;}
		if (layout != lastLayout) { lastLayout = layout; hasImage = false; }
		bool settled = hasImage && lastVersion == UpdateVersion && lastPhoto == photo && !animating &&
			!previouslyAnimating && tools == lastTools && lastCursor == CursorPoint;
		if (settled && (word >= 0 || lyricRest>=0 && line>=0) && !reduced && !soundChanged && !Capsule && !IslandShown &&
			!CursorPoint.HasValue && holdStep == 0 && opticalMotion.Value >= .999f &&
			(word != last.Word || wordBlend != last.WordBlend))
		{
			// A progressing syllable does not change the header, hardware
			// indicators, or any of the buttons. Keep their pixels untouched.
			var prior = last;
			prior.Word = word;
			prior.WordBlend = wordBlend;
			if (state.Equals(prior))
			{
				bool expanded = screen == Screen.Words;
				DirtyPixels = expanded ? new Rectangle(18, 243, 380, 130) : new Rectangle(18, 412, 380, 120);
				using var g = Graphics.FromImage(Image);
				g.SmoothingMode = SmoothingMode.AntiAlias;
				g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
				g.SetClip(DirtyPixels);
				using var erase = new SolidBrush(theme.Background);
				g.FillRectangle(erase, DirtyPixels);
				if (!night && !Settings.WristAmoled && Wallpaper.Active && Settings.WristImage)
					Wallpaper.Current.Draw(g, theme, true);
				if (expanded) DrawContext(g, theme, lyrics, line, word, wordBlend / (float)WordFadeSteps, true);
				else DrawLyricsStrip(g, theme, lyrics, line, word, wordBlend / (float)WordFadeSteps);
				last = state;
				return true;
			}
		}
		if (settled && state.Equals(last))
		{
			if (!soundChanged) return false;
			// Meter-only frame. Keep the opaque player tile isolated from the rest of the dial.
			if (showMedia && !Capsule && !songNotice && !CursorPoint.HasValue && !Starting)
			{
				using var g = Graphics.FromImage(Image);
				g.SmoothingMode = SmoothingMode.AntiAlias;
				g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
				DirtyPixels = Rectangle.Inflate(MediaTile,2,2);
				g.SetClip(DirtyPixels);
				using var erase = new SolidBrush(theme.Background);
				g.FillRectangle(erase, DirtyPixels);
				if (!night && !Settings.WristAmoled && Wallpaper.Active && Settings.WristImage) Wallpaper.Current.Draw(g,theme,true);
				DrawMedia(g,theme,track,cover,position);
				return true;
			}
		}
		using (Graphics g = BeginWatch(Image, theme))
		{
			if (!Capsule && !night && !Settings.WristAmoled && Wallpaper.Active && Settings.WristImage) Wallpaper.Current.Draw(g, theme, true);
			if ((Waking && screen != Screen.Player) || Starting)
			{
				float scale = Waking ? WakeScale : .94f + .06f * reveal.Value;
				g.TranslateTransform(W * .5f * (1 - scale), (H * .5f + 215) * (1 - scale));
				g.ScaleTransform(scale, scale);
			}
			float offset = reduced ? 0 : Math.Max(-16, Math.Min(16, move * 11));
			if (compact && IslandShown) DrawIsland(g,theme,time,cover,true,songProgress);
			else if (compact) DrawGlance(g,theme,time,cover);
			else if (player)
			{
				bool words = screen == Screen.Words;
				if (words) DrawLyricHeader(g,theme,track,cover,lyrics,line,press);
				else if (showMedia) DrawFace(g, theme, time);
				else DrawClockHome(g, theme, time, press);
				GraphicsState content = g.Save();
				g.TranslateTransform(offset, 0);
				if (words) DrawContext(g, theme, lyrics, line, word, wordBlend / (float)WordFadeSteps);
				else
				{
					if (showMedia) DrawMedia(g, theme, track, cover, position);
					if (Settings.Layout.Lyrics) DrawLyricsStrip(g, theme, lyrics, line, word, wordBlend / (float)WordFadeSteps);
					else DrawWidgets(g, theme, minutes, track, press);
				}
				g.Restore(content);
				if (!words) DrawTransport(g, theme, controls, target > 0, press, morph);
				DrawStatusChip(g, theme, Microphone, "mic", engine.VoiceMuted ? "mic-off" : "mic",
					!engine.MicFound ? L.T("Micro absent", "No mic") : engine.VoiceMuted ? L.T("Micro coupé", "Mic off") : L.T("Micro actif", "Mic on"),
					true, press);
				DrawStatusChip(g, theme, Sending, "send", "source",
					!engine.Enabled ? L.T("Envoi coupé", "Send off") : !engine.SourceFound ? L.T("Sans source", "No source") : L.T("Envoi actif", "Sending"),
					false, press);
				if (showMedia)
				{
					DrawBatteryPill(g, theme, press);
					DrawIconButton(g, HeaderAction, "adjust", "sliders", theme.SurfaceHigh, theme.Text, 34, press);
				}
				if (Capsule) DrawGlance(g,theme,time,cover);
			}
			else if (screen == Screen.Batteries) DrawPowerPage(g, theme, press, offset, time);
			else if (ToolsOpen) DrawTools(g, theme, press, tools, offset);
			else DrawFitPage(g, theme, press);
			g.ResetTransform();
			if(!Capsule && IslandShown)DrawIsland(g,theme,time,cover,false,songProgress);
			if(holdStep>0 && !Capsule)
			{
				Fill(g,new RectangleF(49,321,318,80),40,theme.Accent);
				using var arc=new Pen(theme.OnAccent,5){StartCap=LineCap.Round,EndCap=LineCap.Round};
				g.DrawArc(arc,69,341,40,40,-90,reduced?360:holdStep*14.4f);
				Panel.Glyph(g,"sliders",89,361,22,theme.OnAccent);
				Label(g,L.T("Maintenez le grip","Hold grip to move"),21,2,theme.OnAccent,new RectangleF(124,327,227,68),Left);
			}
			if (!Starting && CursorPoint is Point cursor)
			{
				int r = Pressed != "" ? 5 : 8;
				using var border = new Pen(Color.FromArgb(230, 15, 16, 23), 4);
				using var dot = new SolidBrush(Hover == "" ? Color.White : theme.Alternate);
				g.DrawEllipse(border, cursor.X - r, cursor.Y - r, r * 2, r * 2);
				g.FillEllipse(dot, cursor.X - r, cursor.Y - r, r * 2, r * 2);
			}
			float dim = 1 - Math.Max(0, Math.Min(1, opticalMotion.Value));
			if (dim > .001f)
			{
				using SolidBrush veil = new SolidBrush(Color.FromArgb((int)(dim * 255), Capsule || IslandShown ? Color.Black : theme.Background));
				g.FillRectangle(veil, 0, 0, W, H);
			}
			if (Starting) DrawIntro(g, theme, seconds, time);
		}
		lastTools = tools;
		lastVersion = UpdateVersion;
		lastPhoto = photo;
		lastCursor = CursorPoint;
		last = state;
		hasImage = true;
		previouslyAnimating = animating;
		return true;
	}

	private bool previouslyAnimating;
	private int lastClockStyle;

	private void UpdateLyricMotion(LyricsSet lyrics, int line, double position, long tick, bool reduced)
	{
		reducedLyrics = reduced;
		if(lastFlow!=Settings.LyricFlow){lastFlow=Settings.LyricFlow;hasImage=false;}
		double seconds = (tick - lyricSample) / (double)Stopwatch.Frequency;
		double advance = position - previousLyricPosition;
		bool continuous = !reduced && line >= 0 && lyricSample != 0 && last.Lyrics == lyrics &&
			seconds >= 0 && seconds < .25 && advance >= -.03 && advance < seconds + .14;
		if (!continuous || (line != lyricMotion.Target && line != lyricMotion.Target + 1))
			lyricMotion.Snap(line);
		else if (line != lyricMotion.Target)
			lyricMotion.Retarget(line, LyricHighlight.Scroll(lyrics,line), tick, .004f);
		lyricMotion.Advance(tick);
		lyricSample = lyrics == null ? 0 : tick;
		previousLyricPosition = position;
	}

	private static readonly StringFormat WrapText = new StringFormat(StringFormat.GenericTypographic)
	{
		LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord,
		FormatFlags = StringFormatFlags.LineLimit
	};

	private void DrawFace(Graphics g, ExpressiveTheme t, DateTime time)
	{
		using var tile = Lift(ref g, ClockTile);
		if (tile.Hidden) return;
		float focus=Unit(numeralWeight.Value);
		bool wallpaper=Wallpaper.Active && Settings.WristImage && !Settings.WristAmoled && !night;
		if(wallpaper || focus>.001f)
			MaterialPaint.Fill(g,ClockTile,48,25,25,34,wallpaper?t.SurfaceLow:
				ExpressiveTheme.Blend(t.Background,t.PrimaryContainer,focus*.65f));
		Panel.Glyph(g,"grid",194,101,21,t.Alternate);
		if (!Capsule)
			WristNumerals.Draw(g,time.ToString("HH':'mm",CultureInfo.InvariantCulture),129,55,70,
				(.99f-.43f*focus)*Unit(Arrival(ClockTile,WakeSpatial)),t.Accent,t.Alternate);
		if (UpdateVersion != "")
		{
			Fill(g, UpdateBadge, 18, Hover == "update" ? t.Alternate : t.Accent);
			Label(g, L.T("MAJ ", "Update ") + UpdateVersion, 18, 2, t.OnAccent, UpdateBadge, Center);
			return;
		}
		string locale = L.Code == "pt" ? "pt-BR" : L.Code == "zh" ? "zh-CN" : L.Code;
		Label(g,time.ToString("ddd d MMM",CultureInfo.GetCultureInfo(locale)),19,2,t.Text,
			new RectangleF(34,87,148,27),Left);
	}

	private void DrawMedia(Graphics g, ExpressiveTheme t, NowPlaying track, Bitmap cover, double position)
	{
		using var tile = Lift(ref g, MediaTile);
		if (tile.Hidden) return;
		Color ink = t.Text;
		Color rail = t.SecondaryContainer;
		float open = Arrival(MediaTile, WakeSpatial, 42);
		float top = 44 + 19 * (1 - open), bottom = 23 + 26 * (1 - open);
		Color surface = ExpressiveTheme.Blend(t.SurfaceLow,t.PrimaryContainer,
			(night || Settings.WristAmoled?.32f:.64f)*Unit(Arrival(MediaTile, WakeEffects, 54)));
		MaterialPaint.Fill(g,MediaTile,top,top,bottom,bottom,surface);
		int side = Settings.Visual == WatchVisual.Orbit ? 75 : 96;
		Rectangle art = new Rectangle(85-side/2,193-side/2,side,side);
		int inset = (int)Math.Round(Pulse(Unit(albumEntry.Value)) * 4);
		art.Inflate(-inset, -inset);
		float bloomAmount = Arrival(MediaTile, WakeSpatial, 78);
		if (!Capsule) DrawCover(g,t,art,cover,morphMotion.Value*bloomAmount);
		string title = string.IsNullOrWhiteSpace(track?.Title) ? L.T("Aucune lecture", "Nothing playing") : track.Title;
		if (track == null)
		{
			Label(g, title, 26, 2, ink, new RectangleF(150, 182, 232, 38), Left);
			Label(g, L.T("Ouvre ton lecteur", "Open your player"), 18, 1, ink,
				new RectangleF(150, 222, 232, 28), Left);
			return;
		}
		float left=150;
		for(int j=0;j<3;j++)
		{
			float h=4+(j==1?11:5)*Unit(morphMotion.Value)+levels[3+j*11]*6;
			Fill(g,new RectangleF(left+1+6*j,159-h*.5f,4,h),2,t.Alternate);
		}
		Label(g,SourceCaption(track),15,2,t.Alternate,new RectangleF(left+22,148,199,22),Left);
		if (Settings.Visual != WatchVisual.Off)
		{
			SongLabel(g,title,title.Length<16?27:21,2,ink,new RectangleF(left-1,167,381-left,50),WrapText);
			SongLabel(g,track.Artist,18,1,t.Muted,new RectangleF(left,212,381-left,26),Left);
			PaintMusicLevel(g,t,position,track.Duration);
			return;
		}
		RectangleF titleArea = new RectangleF(149, 169, 233, 54);
		if (lastTitle != title)
		{
			lastTitle = title;
			titleSize = 27;
			while (titleSize > 21)
			{
				g.MeasureString(title, Panel.GetFont(titleSize, 2), titleArea.Size, WrapText, out int chars, out _);
				if (chars == title.Length) break;
				titleSize--;
			}
		}
		SongLabel(g, title, titleSize, 2, ink, titleArea, WrapText);
		SongLabel(g, track.Artist, 19, 1, t.Muted, new RectangleF(150, 224, 232, 26), Left);
		float progress = track.Duration > 0 ? Unit((float)(position / track.Duration))*Unit(albumEntry.Value) : 0;
		DrawProgress(g, new RectangleF(101, 272, 214, 8), progress, t.Accent, rail);
		Label(g, Panel.Time(position), 17, 2, ink, new RectangleF(28, 261, 70, 29), Center);
		Label(g, track.Duration > 0 ? Panel.Time(track.Duration) : "—", 17, 2, t.Muted,
			new RectangleF(318, 261, 70, 29), Center);
	}

	private void DrawTransport(Graphics g, ExpressiveTheme t, int controls, bool playing, float press, float morph)
	{
		Color inactive = ExpressiveTheme.Blend(t.SurfaceHigh, t.Muted, .48f);
		bool canPrevious = (controls & 1) != 0;
		bool canPlay = (controls & 2) != 0;
		bool canNext = (controls & 4) != 0;
		DrawIconButton(g, Previous, "prev", "prev", canPrevious ? t.SecondaryContainer : t.SurfaceLow,
			canPrevious ? t.OnSecondaryContainer : inactive, OuterCorner, press, JoinedCorner);
		float radius = 44-27*Unit(morph);
		DrawIconButton(g, Playback, "play", playing ? "pause" : "play", canPlay ? t.Accent : t.SurfaceLow,
			canPlay ? t.OnAccent : inactive, radius, press, radius, 48);
		DrawIconButton(g, Next, "next", "next", canNext ? t.SecondaryContainer : t.SurfaceLow,
			canNext ? t.OnSecondaryContainer : inactive, JoinedCorner, press, OuterCorner);
	}


	private ExpressiveTheme LyricTheme(ExpressiveTheme t) =>
		Settings.IslandColors && !night ? media.CoverPalette??t : t;

	private void DrawLyricHeader(Graphics g, ExpressiveTheme theme, NowPlaying track, Bitmap cover, LyricsSet set, int line, float press)
	{
		var t=LyricTheme(theme);
		var art=new Rectangle(28,36,64,64);
		var crop=g.Save();
		using var coverShape=MaterialPaint.Round(art,19);
		g.SetClip(coverShape,CombineMode.Intersect);
		bool rendered=cover!=null && media.DrawCover(g,art,cover);
		g.Restore(crop);
		if(!rendered)
		{
			Fill(g,art,20,t.PrimaryContainer);
			Panel.Glyph(g,"music",60,68,31,t.Accent);
		}
		Label(g,track.Title,track.Title.Length>15?18:22,2,t.Text,new RectangleF(106,25,202,52),WrapText);
		Label(g,track.Artist,18,1,t.Muted,new RectangleF(106,75,198,28),Left);
		DrawIconButton(g,HeaderAction,"back","back",t.SecondaryContainer,t.OnSecondaryContainer,32,press);
		bool estimated=line>=0 && set.Lines[line].Estimated && Settings.LyricFlow && !reducedLyrics;
		string caption=set.Source+(set.Source=="lrc.red"?" ↗":"")+(estimated?L.T("  ·  Rythme estimé","  ·  Estimated timing"):"");
		Label(g,caption,16,2,t.Alternate,new RectangleF(35,507,345,29),Left);
	}

	private void DrawContext(Graphics g, ExpressiveTheme t, LyricsSet set, int line, int word, float progress,
		bool activeOnly = false)
	{
		float center = lyricMotion.Value;
		t=LyricTheme(t);
		bool black=night || Settings.WristAmoled;
		Color surface=black?Color.Black:ExpressiveTheme.Blend(t.Background,t.Accent,.16f);
		var stage=new RectangleF(18,122,380,374);
		if(!black)
		{
			using var backdrop=MaterialPaint.Round(stage,38);
			// Partial word repaints must use the same background as the rows above and below.
			sky.Paint(g,backdrop,stage,t,Settings.IslandColors?media.LyricsPalette:null,center,0,0,
				reducedLyrics || RenderPressure!=0);
		}
		GraphicsState saved = g.Save();
		g.SetClip(new RectangleF(26, 129, 364, 358), CombineMode.Intersect);
		if(lyricRest>=0)
			LyricHighlight.Dots(g,54,308,10,lyricRest,t.Alternate,reducedLyrics || RenderPressure>=2);
		else if (line < 0 || string.IsNullOrWhiteSpace(set.Lines[line].Text))
			Panel.Glyph(g, "music", 208, 308, 35, t.Alternate);
		int first = activeOnly ? Math.Max(0,line) : Math.Max(0, (int)Math.Floor(center) - 2);
		int lastRow = activeOnly ? line : Math.Min(set.Lines.Length - 1, (int)Math.Ceiling(center) + 2);
		for (int index = first; index <= lastRow; index++)
		{
			var lyric = set.Lines[index];
			if(index==line && lyricRest>=0)continue;
			if (string.IsNullOrWhiteSpace(lyric.Text)) continue;
			float distance = index - center;
			float focus = Math.Max(0, 1 - Math.Abs(distance));
			focus *= focus * (3 - 2 * focus);
			float opacity = (distance < 0 ? .34f : .49f) * Math.Max(0, Math.Min(1, (1.63f - Math.Abs(distance)) / .63f));
			if (opacity <= 0) continue;
			Color bright=ExpressiveTheme.Blend(t.Text,t.Alternate,lyric.SecondVoice?.8f:.14f);
			Color active = lyric.Animate(reducedLyrics) ? ExpressiveTheme.Blend(surface, t.Text, .43f) : bright;
			Color ink = ExpressiveTheme.Blend(ExpressiveTheme.Blend(surface, t.Text, opacity), active, focus);
			// Preserve the sung colour on the departing lyric while it recedes.
			if (index == line - 1 && set.Lines[index].Animate(reducedLyrics))
				ink = ExpressiveTheme.Blend(ink, bright, focus);
			int width=lyric.SecondVoice?310:340;
			var alignment=lyric.SecondVoice?LyricHighlight.ResponseFormat:WrapText;
			int size = lyricHighlight.Fit(g,lyric,width,122,38,20,alignment);
			float zoom = .84f + .16f * focus;
			GraphicsState row = g.Save();
			g.TranslateTransform(lyric.SecondVoice?378-width*zoom:38, 308 + LyricHighlight.Offset(distance,center) * 127);
			g.ScaleTransform(zoom, zoom);
			lyricHighlight.Draw(g, lyric, index == line ? word : -1, progress,
				new RectangleF(0, -61, width, 122), Panel.GetFont(size, 2), ink,
				ExpressiveTheme.Blend(ink, bright, index==line ? 1-(1-focus)*(1-focus) : focus), alignment,
				expressive: !reducedLyrics && RenderPressure==0,defocus:index==line?0:1-focus,pulse:lyricPulse);
			g.Restore(row);
		}
		g.Restore(saved);
	}

	private void DrawLyricsStrip(Graphics g, ExpressiveTheme t, LyricsSet lyrics, int line, int word, float wordProgress)
	{
		using var tile = Lift(ref g, LyricCard);
		if (tile.Hidden) return;
		if (media.Now == null && Devices.Length > 0)
		{
			ButtonShape(g, Rectangle.Round(LyricCard), "batteries", t.SurfaceLow, t.Text, 28, pressMotion.Value);
			int count = Math.Min(3, Devices.Length);
			float step = 334f / count;
			for (int i = 0; i < count; i++)
			{
				VrDeviceStatus device = Devices[i];
				float x = 28 + step * (i + .5f);
				Color color = device.Battery < 0 ? t.Muted : device.Charging ? t.Alternate :
					device.Battery <= 20 ? t.Warning : t.Accent;
				Gauge(g, x, 455, 28, device.Battery, color, t.SecondaryContainer);
				Label(g, device.Battery < 0 ? "?" : device.Battery + "%", 16, 2, color,
					new RectangleF(x - 28, 442, 56, 24), Center);
				Label(g, device.Name, 15, 2, t.Text, new RectangleF(x - step / 2 + 3, 484, step - 6, 43),
					CenteredWrap);
			}
			Panel.Glyph(g, "right", 373, 469, 26, t.Accent);
			return;
		}
		if (lyrics?.State == LyricsSet.Synced && lyrics.Lines.Length > 0)
		{
			ButtonShape(g, Rectangle.Round(LyricCard), "words", t.SurfaceLow, t.Text, 28, pressMotion.Value);
			Panel.Glyph(g, "right", 373, 454, 27, t.Accent);
			if(lyricRest>=0)
			{
				LyricHighlight.Dots(g,53,457,8,lyricRest,t.Alternate,reducedLyrics || RenderPressure>=2);
				if(line+1<lyrics.Lines.Length)
					Label(g,lyrics.Lines[line+1].Text,20,1,t.Muted,NextLyric,Left);
				return;
			}
		}
		if (lyrics?.State == LyricsSet.Synced && line >= 0 && line < lyrics.Lines.Length)
		{
			Color sung=LyricTheme(t).Alternate;
			float phase = Math.Max(0, Math.Min(1, 1 + lyricMotion.Value - line));
			GraphicsState clip = g.Save();
			g.SetClip(new RectangleF(33, 418, 325, 106), CombineMode.Intersect);
			if (phase < 1 && line > 0)
			{
				var leaving = CurrentLyric;
				leaving.Offset(0, -phase * 68);
				Color oldInk = lyrics.Lines[line - 1].Animate(reducedLyrics) ? t.Alternate : t.Text;
				Label(g, lyrics.Lines[line - 1].Text, 24, 2, ExpressiveTheme.Blend(oldInk, t.SurfaceLow, Math.Min(1, phase * 1.65f)), leaving, WrapText);
			}
			var lyric = lyrics.Lines[line];
			Color active = lyric.Animate(reducedLyrics) ? ExpressiveTheme.Blend(t.SurfaceLow, t.Text, .50f) : t.Text;
			Color ink = ExpressiveTheme.Blend(t.Muted, active, phase);
			GraphicsState moving = g.Save();
			float zoom = .84f + .16f * phase;
			g.TranslateTransform(34, 453.5f + (1 - phase) * 51);
			g.ScaleTransform(zoom, zoom);
			lyricHighlight.Draw(g, lyrics.Lines[line], word, wordProgress,
				new RectangleF(0, -34.5f, 322, 69), Panel.GetFont(lyricHighlight.Fit(g,lyric,322,69,26,16,WrapText), 2), ink,
				ExpressiveTheme.Blend(ink, sung, phase), WrapText, expressive: !reducedLyrics && RenderPressure==0,pulse:lyricPulse);
			g.Restore(moving);
			if (line + 1 < lyrics.Lines.Length)
			{
				var next = NextLyric;
				next.Offset(0, (1 - phase) * 34);
				Label(g, lyrics.Lines[line + 1].Text, 20, 1,
					ExpressiveTheme.Blend(t.SurfaceLow, t.Muted, Math.Max(0, 2 * phase - 1)), next, Left);
			}
			g.Restore(clip);
		}
		else
		{
			string text = lyrics?.State == LyricsSet.Plain && lyrics.Lines.Length > 0 ? lyrics.Lines[0].Text :
				lyrics?.State == LyricsSet.Synced && lyrics.Lines.Length > 0 ? lyrics.Lines[0].Text :
				lyrics?.State == LyricsSet.Instrumental ? L.T("Instrumental", "Instrumental") :
				lyrics?.State == LyricsSet.NotFound ? L.T("Paroles indisponibles", "Lyrics unavailable") :
				lyrics?.State == LyricsSet.Failed ? L.T("Paroles hors ligne", "Lyrics offline") :
				!Settings.Lyrics ? L.T("Paroles désactivées", "Lyrics off") : L.T("En attente des paroles", "Waiting for lyrics");
			Panel.Glyph(g, "lyrics", 53, 471, 27, t.Text);
			Label(g, text, 20, 1, t.Text, new RectangleF(76, 434, 294, 74), WrapText);
		}
	}

	private void DrawStatusChip(Graphics g, ExpressiveTheme t, Rectangle r, string id, string icon, string text,
		bool leading, float press)
	{
		using var tile = Lift(ref g, r);
		if (tile.Hidden) return;
		float on = Unit(leading ? micState.Value : sendState.Value);
		Color fill = ExpressiveTheme.Blend(leading ? t.ErrorContainer : t.SurfaceLow, t.ControlContainer, on);
		Color ink = ExpressiveTheme.Blend(leading ? t.Warning : t.Muted, t.ControlAccent, on);
		float inside = 9 + on * 19;
		ButtonShape(g, r, id, fill, ink, leading ? 36 : inside, press, leading ? inside : 36);
		float cy=r.Y+r.Height*.5f;
		float diameter=34+6*on;
		Fill(g,new RectangleF(r.X+29-diameter/2,cy-diameter/2,diameter,diameter),
			10+10*on,ExpressiveTheme.Blend(fill,ink,.13f+.09f*on));
		Panel.Glyph(g,icon,r.X+29,cy,22,ink);
		if(leading)DrawVoiceDot(g,r.X+43,cy+14,ink);
		Label(g,text,17,2,ink,new RectangleF(r.X+53,r.Y,r.Width-61,r.Height),Left);
	}

	private void DrawBatteryPill(Graphics g, ExpressiveTheme t, float press, int shift = 0)
	{
		Rectangle r = BatterySummary;
		r.Offset(shift, 0);
		using var tile = Lift(ref g, r);
		if (tile.Hidden) return;
		int x = 275 + shift;
		VrDeviceStatus headset = null;
		VrDeviceStatus low = null;
		bool lost = false;
		foreach (VrDeviceStatus d in Devices)
		{
			if (d.Signal != TrackerState.Normal) lost = true;
			if (d.IsHeadset) headset = d;
			if (d.Battery >= 0 && d.Battery <= Settings.BatteryAlert && !d.Charging && (low == null || d.Battery < low.Battery)) low = d;
		}
		if (lost)
		{
			ButtonShape(g, r, "batteries", t.ErrorContainer, t.Warning, 43, press);
			Label(g, "!", 30, 2, t.Warning, new RectangleF(x - 30, 35, 60, 38), Center);
			Label(g, L.T("Suivi", "Track"), 16, 2, t.Warning, new RectangleF(x - 40, 73, 80, 23), Center);
			return;
		}
		Color ink = low == null ? t.ControlAccent : t.Warning;
		int level = low?.Battery ?? headset?.Battery ?? -1;
		ButtonShape(g, r, "batteries", low == null ? t.SurfaceLow : t.ErrorContainer, ink, 43, press);
		int sweep = level > 0 ? (int)Math.Round(level * Unit(Arrival(r, WakeEffects, 20))) : level;
		Gauge(g, x, 71, 37, sweep, ink, t.SecondaryContainer);
		Panel.Glyph(g, low == null ? "headset" : "battery", x, 59, 23, ink);
		Label(g, level < 0 ? "—" : level + "%", 18, 2, ink, new RectangleF(x - 33, 69, 66, 24), Center);
	}

	private static void Gauge(Graphics g, float x, float y, float radius, int level, Color color, Color track)
	{
		using var pen = new Pen(track, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round };
		var area = new RectangleF(x - radius, y - radius, radius * 2, radius * 2);
		g.DrawArc(pen, area, 115, 310);
		pen.Color = color;
		if (level > 0) g.DrawArc(pen, area, 115, 3.1f * Math.Min(100, level));
	}

	private void DrawPageTitle(Graphics g, ExpressiveTheme t, string detail, string title, bool placement, float press)
	{
		float enter=Unit(Math.Abs(screenMotion.Value-(float)screen));
		bool caption=!string.IsNullOrEmpty(detail);
		Fill(g,new RectangleF(29,caption?25:32,54-28*enter,6),3,t.Accent);
		Label(g, title, 43, 2, t.Text, new RectangleF(26+10*enter, (caption?38:49)+6*enter, 283, 50), Left);
		if(caption)Label(g, detail, 18, 2, t.Alternate, new RectangleF(30+16*enter, 94, 290, 25), Left);
		DrawIconButton(g, HeaderAction, placement ? "cancel" : "back", placement ? "close" : "back",
			t.SecondaryContainer, t.OnSecondaryContainer, 32, press);
	}

	internal static string EndLabel(DateTime now, int minutes)
	{
		DateTime end = now.AddMinutes(minutes);
		return end.ToString("HH:mm") + (end.Date == now.Date ? "" : L.T(" +1 j", " +1d"));
	}

	private void DrawPowerPage(Graphics g, ExpressiveTheme t, float press, float offset, DateTime local)
	{
		if (selecting != null) { DrawAssignment(g, t, press); return; }
		DrawPageTitle(g, t, null, L.T("Batteries", "Batteries"), false, press);
		DrawPowerTabs(g, t, press);
		if (Devices.Length == 0)
		{
			Panel.Glyph(g, "battery", 208, 295, 64, t.Alternate);
			Label(g, L.T("Aucun appareil détecté", "No devices detected"), 22, 2, t.Text, new RectangleF(35, 348, 346, 55), Center);
			return;
		}
		if (bodyMode) { DrawSkeleton(g, t); return; }
		GraphicsState content = g.Save();
		g.TranslateTransform(offset + 12 * bodySpring.Value, 0);
		int first = batteryPage * DevicesPerPage;
		int count = Math.Min(DevicesPerPage, Devices.Length - first);
		for (int i = 0; i < count; i++)
		{
			VrDeviceStatus d = Devices[first + i];
			var row = PowerRow(i);
			int y = row.Y;
			float top = i == 0 ? 28 : JoinedCorner, bottom = i == count - 1 ? 28 : JoinedCorner;
			bool editable = d.Tracker && !string.IsNullOrEmpty(d.Serial) && d.Signal != TrackerState.Disconnected;
			bool selected = highlightedTracker!=null && IslandFeed.Id(d)==highlightedTracker;
			Color bg = editable && Hover == "assign" + i ? t.SurfaceHigh : selected ? t.PrimaryContainer : t.SurfaceLow;
			MaterialPaint.Fill(g, row, top, top, bottom, bottom, bg);
			Color ink = PowerColor(d, t);
			Gauge(g, 58, y + 34, 23, d.Signal == TrackerState.Disconnected ? -1 : d.Battery, ink, t.SecondaryContainer);
			Panel.Glyph(g, d.IsHeadset ? "headset" : "battery", 58, y + 34, 23, ink);
			bool fault = d.Signal != TrackerState.Normal;
			string name = d.Tracker && TrackerMap.Resolve(d) != BodySlot.None ? SlotLabel(TrackerMap.Resolve(d)) : d.Name;
			bool twoLines=d.Tracker || d.MinutesToFull>0 || d.MinutesLeft>0;
			Label(g, name, 19, 2, t.Text, new RectangleF(94, y + (twoLines ? 6 : 1), 171, twoLines ? 26 : 66), Left);
			if (twoLines)
			{
				string detail = fault ? SignalLabel(d) : d.Charging ? (d.MinutesToFull>0 ?
					L.T("Pleine vers ","Full by ")+EndLabel(local,d.MinutesToFull) : L.T("En charge", "Charging")) :
					d.Battery <= 0 || string.IsNullOrEmpty(d.Serial) ? d.Name : d.MinutesLeft > 0 ?
					RemainingLabel(d) + "   ·   " + L.T("Fin ", "Until ") + EndLabel(local,d.MinutesLeft) : RemainingLabel(d);
				Label(g, detail, 16, 1, fault ? ink : t.Muted, new RectangleF(94, y + 33, 266, 26), Left);
			}
			Label(g, d.Battery < 0 || d.Signal == TrackerState.Disconnected ? "—" : d.Battery + "%", 23, 2, ink, new RectangleF(275, y, 80, twoLines ? 39 : 68), Right);
			if (editable) Panel.Glyph(g, "right", 373, y + 34, 22, t.Muted);
			if (d.Charging && !fault) Bolt(g, 271, y + 34, t.Alternate);
		}
		g.Restore(content);
		if (LastBatteryPage > 0)
		{
			if (batteryPage > 0)
				DrawIconButton(g, LeftPage, "battery-prev", "back", t.SecondaryContainer, t.OnSecondaryContainer, 28, press);
			if (batteryPage < LastBatteryPage)
				DrawIconButton(g, RightPage, "battery-next", "right", t.SecondaryContainer, t.OnSecondaryContainer, 28, press);
			Label(g, (batteryPage + 1) + " / " + (LastBatteryPage + 1), 21, 2, t.Muted, new RectangleF(105, 565, 206, 57), Center);
		}
	}

	private void DrawFitPage(Graphics g, ExpressiveTheme t, float press)
	{
		DrawPageTitle(g, t, editingHand == 2 ? L.T("Poignet droit", "Right wrist") : L.T("Poignet gauche", "Left wrist"),
			L.T("Placement", "Placement"), true, press);
		bool waiting = Alignment == WristAlignment.Waiting;
		Color alignFill = waiting ? t.SurfaceHigh : t.PrimaryContainer;
		Color alignInk = waiting ? t.Muted : t.OnPrimaryContainer;
		ButtonShape(g, AutoFit, "fit", waiting ? t.SurfaceHigh : t.Accent, waiting ? t.Muted : t.OnAccent, 29, press, 10);
		Label(g, EditingAuto?L.T("Recentrer","Recenter"):L.T("Caler au poignet", "Fit to wrist"), 22, 2, waiting ? t.Muted : t.OnAccent, AutoFit, Center);
		ButtonShape(g, Align, "align", alignFill, alignInk, 10, press, 29);
		Label(g, EditingAuto?L.T("Angle initial","Reset angle"):L.T("Face à moi", "Face me"), 20, 2, alignInk, Align, Center);
		string status = Alignment switch
		{
			WristAlignment.Waiting => L.T("Gardez le poignet immobile…", "Hold your wrist steady…"),
			WristAlignment.Aligned => L.T("Cadran aligné · Vérifiez la position", "Aligned · Check the position"),
			WristAlignment.Moving => L.T("Déplacez · Gâchette pour la taille", "Move · Trigger to resize"),
			WristAlignment.Scaling => L.T("Avancez pour agrandir", "Push forward to enlarge"),
			WristAlignment.Unavailable => L.T("Casque et manette requis", "Headset and controller required"),
			_ when EditingAuto => L.T("Auto · Ajuster au grip ou avec ±", "Auto · Use grip or ± to adjust"),
			_ => L.T("Autre main · Grip pour déplacer", "Other hand · Grip to move")
		};
		Color statusInk = Alignment == WristAlignment.Aligned ? t.Alternate :
			Alignment == WristAlignment.Unavailable ? t.Warning : t.Muted;
		Label(g, status, 17, 1, statusInk, new RectangleF(30, 197, 356, 39), Center);

		DrawIconButton(g, LeftAxis, "axis-prev", "back", t.SecondaryContainer, t.OnSecondaryContainer, 31, press, JoinedCorner);
		DrawIconButton(g, RightAxis, "axis-next", "right", t.SecondaryContainer, t.OnSecondaryContainer, JoinedCorner, press, 31);
		string label = axis switch
		{
			0 => L.T("Latéral · X", "Sideways · X"), 1 => L.T("Hauteur · Y", "Height · Y"),
			2 => L.T("Profondeur · Z", "Depth · Z"), 3 => L.T("Inclinaison · X", "Pitch · X"),
			4 => L.T("Lacet · Y", "Yaw · Y"), 5 => L.T("Rotation · Z", "Roll · Z"),
			_ => L.T("Largeur", "Width")
		};
		Fill(g, new RectangleF(106, LeftAxis.Y, 204, LeftAxis.Height), JoinedCorner, t.SurfaceHigh);
		Label(g, label, 22, 2, t.Text, new RectangleF(110, LeftAxis.Y, 196, LeftAxis.Height), Center);
		float value = DisplayedPlacement(Placement);
		string display = EditingAuto && axis==6 ? Math.Round(value*100)+" %" :
			EditingAuto && axis<3 ? (value*1000).ToString("+0;-0;0")+" mm" :
			axis == 6 ? (value * WidthMeters * 100).ToString("0.#", CultureInfo.CurrentCulture) + " cm" :
			axis >= 3 ? value.ToString("+0;-0;0", CultureInfo.CurrentCulture) + "°" :
			(value * 100).ToString("+0.#;-0.#;0", CultureInfo.CurrentCulture) + " cm";
		string guide = axis switch
		{
			0 => L.T("+X vers la droite", "+X to the right"),
			1 => L.T("+Y vers le haut", "+Y upwards"),
			2 => L.T("−Z vers l’avant", "−Z forwards"),
			6 => L.T("Grip + gâchette pour la taille", "Grip + trigger to resize"),
			_ when EditingAuto => L.T("Par rapport au boîtier","Relative to the case"),
			_ => L.T("Relative à la manette", "Relative to the controller")
		};
		MaterialPaint.Fill(g, new RectangleF(24, 310, 368, 106), 12, 12, t.SurfaceLow);
		float position = axis == 6 ? (value - .75f) / .75f : .5f + value / (axis < 3 ? .4f : 360);
		for (int i = 0; i <= 30; i++)
		{
			float height = i % 5 == 0 ? 14 : 7;
			Fill(g, new RectangleF(57 + i * 10, 406 - height, 2, height), 1, t.Outline);
		}
		Fill(g, new RectangleF(55 + 300 * position, 388, 6, 21), 3, t.Alternate);
		Label(g, display, 42, 2, t.Accent, new RectangleF(30, 311, 356, 51), Center);
		Label(g, guide, 17, 1, t.Muted, new RectangleF(30, 363, 356, 23), Center);
		DrawIconButton(g, Minus, "minus", "minus", t.SecondaryContainer, t.OnSecondaryContainer, 27, press, JoinedCorner, 36);
		DrawIconButton(g, Plus, "plus", "plus", t.SecondaryContainer, t.OnSecondaryContainer, JoinedCorner, press, 27, 36);
		ButtonShape(g, Reset, "reset", t.SurfaceLow, t.Text, 26, press);
		Label(g, L.T("Réinitialiser", "Reset"), 22, 2, t.Text, Reset, Center);
		Color doneInk = waiting ? t.Muted : t.OnAccent;
		ButtonShape(g, Done, "done", waiting ? t.SurfaceHigh : Grabbing ? t.Alternate : t.Accent, doneInk, 34, press);
		Label(g, Grabbing ? L.T("Relâchez le grip", "Release grip") : L.T("Enregistrer", "Save"), 23, 2, doneInk, Done, Center);
	}

	internal static string SourceCaption(NowPlaying track)
	{
		if (track == null) return "MIXMIC";
		string id = track.AppId ?? "";
		if (id.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0) return "SPOTIFY";
		if (id.IndexOf("Firefox", StringComparison.OrdinalIgnoreCase) >= 0) return "FIREFOX";
		if (id.IndexOf("Chrome", StringComparison.OrdinalIgnoreCase) >= 0) return "CHROME";
		if (id.IndexOf("Edge", StringComparison.OrdinalIgnoreCase) >= 0) return "EDGE";
		if (id.IndexOf("VLC", StringComparison.OrdinalIgnoreCase) >= 0) return "VLC";
		return L.T("LECTEUR WINDOWS", "WINDOWS MEDIA");
	}

	private void DrawIconButton(Graphics g, Rectangle area, string id, string glyph, Color fill, Color ink,
		float radius, float press, float otherRadius = -1, float iconSize = 34)
	{
		using var tile = Lift(ref g, area);
		if (tile.Hidden) return;
		ButtonShape(g, area, id, fill, ink, radius, press, otherRadius);
		if (id == "play")
			MaterialPaint.TransportIcon(g, area.X + area.Width / 2f, area.Y + area.Height / 2f,
				iconSize - (pressedId == id ? 4 * press : 0), ink, morphMotion.Value);
		else
		{
			float emphasis=(hoverId==id?Unit(hoverMotion.Value):0)-(pressedId==id?press:0);
			float nudge=(id=="next"?1:id=="prev"?-1:0)*3*emphasis;
			Panel.Glyph(g, glyph, area.X + area.Width / 2f+nudge, area.Y + area.Height / 2f, iconSize+2*emphasis, ink);
		}
	}

	private void ButtonShape(Graphics g, Rectangle area, string id, Color fill, Color ink, float radius,
		float press, float otherRadius = -1)
	{
		if (otherRadius < 0) otherRadius = radius;
		if(hoverId==id)
		{
			float f=Unit(hoverMotion.Value);
			fill=ExpressiveTheme.Blend(fill,ink,.11f*f);
			float round=area.Height*.5f;
			radius+=(round-radius)*f*.55f;
			otherRadius+=(round-otherRadius)*f*.55f;
		}
		if (Waking && screen == Screen.Player)
		{
			// Start as independent capsules, then join the inside corners.
			float shapeArrival = Arrival(area, WakeFast, id == "play" ? 92 : 56);
			float capsule = Math.Min(area.Height, area.Width) * .5f;
			radius = capsule + (radius - capsule) * shapeArrival;
			otherRadius = capsule + (otherRadius - capsule) * shapeArrival;
			float tone = 1 - Unit(Arrival(area, WakeEffects, 34));
			var t = ExpressiveTheme.Wrist;
			fill = ExpressiveTheme.Blend(fill, id == "play" ? t.Alternate : t.PrimaryContainer, tone * .84f);
		}
		RectangleF shape = area;
		if (pressedId == id)
		{
			float optical = Math.Max(0, Math.Min(1, pressEffects.Value));
			fill = ExpressiveTheme.Blend(fill, ink, .12f * optical);
			float spatial = Math.Max(-.10f, Math.Min(1.10f, press));
			float inset = Math.Min(area.Width, area.Height) * .025f * spatial;
			shape.Inflate(-inset, -inset);
			radius = Math.Max(8, radius - 7 * spatial);
			otherRadius = Math.Max(8, otherRadius - 7 * spatial);
		}
		MaterialPaint.Fill(g, shape, radius, otherRadius, fill);
	}

	private static void DrawProgress(Graphics g, RectangleF area, float fraction, Color active, Color track)
	{
		float width = fraction > 0 ? Math.Min(fraction, 1) * area.Width : 0;
		float radius = area.Height / 2;
		if (width > 0) Fill(g, new RectangleF(area.X, area.Y, width, area.Height), radius, active);
		float start = area.X + width + (width > 0 ? 5 : 0);
		if (start < area.Right)
			Fill(g, RectangleF.FromLTRB(start, area.Top, area.Right, area.Bottom), radius, track);
	}

	private static void Label(Graphics g, string text, int size, int face, Color color, RectangleF area, StringFormat format)
	{
		if (string.IsNullOrEmpty(text)) return;
		using SolidBrush brush = new SolidBrush(color);
		g.DrawString(text, Panel.GetFont(size, face), brush, area, format);
	}

	private static void Fill(Graphics g, RectangleF area, float radius, Color color)
	{
		using SolidBrush brush = new SolidBrush(color);
		using GraphicsPath path = Panel.RoundPath(area, radius);
		g.FillPath(brush, path);
	}
}
