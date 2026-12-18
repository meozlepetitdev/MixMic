using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;

namespace MixMic;

internal sealed class WristView : IDisposable
{
	public const int W = 416;
	public const int H = 640;
	public const float WidthMeters = 0.102f;
	public const float HeightMeters = WidthMeters * H / W;

	private enum Screen { Player, Batteries, Placement }

	private static readonly (string Id, Rectangle Area)[] PlayerButtons =
	{
		("adjust", new Rectangle(320, 36, 68, 61)),
		("prev", new Rectangle(24, 437, 92, 67)),
		("play", new Rectangle(124, 437, 168, 67)),
		("next", new Rectangle(300, 437, 92, 67)),
		("mic", new Rectangle(24, 514, 180, 43)),
		("send", new Rectangle(212, 514, 180, 43)),
		("batteries", new Rectangle(24, 571, 368, 45))
	};
	private static readonly (string Id, Rectangle Area)[] BatteryButtons =
	{
		("back", PlayerButtons[0].Area),
		("battery-prev", new Rectangle(24, 569, 84, 48)),
		("battery-next", new Rectangle(308, 569, 84, 48))
	};
	private static readonly (string Id, Rectangle Area)[] PlacementButtons =
	{
		("cancel", PlayerButtons[0].Area),
		("axis-prev", new Rectangle(38, 229, 65, 50)),
		("axis-next", new Rectangle(313, 229, 65, 50)),
		("minus", new Rectangle(32, 365, 170, 64)),
		("plus", new Rectangle(214, 365, 170, 64)),
		("reset", new Rectangle(24, 462, 368, 46)),
		("done", new Rectangle(24, 552, 368, 64))
	};
	private const int DevicesPerPage = 5;

	private static readonly StringFormat Left = Format(StringAlignment.Near);
	private static readonly StringFormat Right = Format(StringAlignment.Far);
	private static readonly StringFormat Center = Format(StringAlignment.Center);
	private static readonly StringFormat Wrapped = new StringFormat(StringFormat.GenericTypographic)
	{
		LineAlignment = StringAlignment.Center,
		Trimming = StringTrimming.EllipsisWord,
		FormatFlags = StringFormatFlags.LineLimit
	};

	private readonly Engine engine;
	private readonly Media media;
	private (LyricsSet Set, NowPlaying Track, bool Matches) lyricMatch;
	private bool hasImage;
	private Screen screen;
	private int batteryPage;
	private int axis;
	private int editingHand;
	private WristPlacement draftPlacement;
	private long moveAt;
	private long pressAt;
	private long morphAt;
	private string pressedId = "";
	private float morphFrom;
	private float morphTarget;
	private (long Minute, string Title, string Artist, string Source, bool Playing, int Position,
		int Duration, Bitmap Cover, int Controls, LyricsSet Lyrics, bool LyricsOn, int Line,
		int Word, bool MicFound, bool MicMuted, bool Sending, bool SourceFound, string Hover, string Pressed,
		ExpressiveTheme Theme, Screen Screen, VrDeviceStatus[] Devices, int BatteryPage, int Axis,
		float PlacementValue, bool Reduced) last;

	public Lyrics Lyrics;
	public VrDeviceStatus[] Devices = Array.Empty<VrDeviceStatus>();
	public readonly Bitmap Image = new Bitmap(W, H, PixelFormat.Format32bppArgb);
	public string Hover = "";
	public string Pressed = "";
	public bool Adjusting => screen == Screen.Placement && editingHand != 0;
	public int CalibrationHand => Adjusting ? editingHand : 0;
	public WristPlacement CalibrationPlacement => Adjusting ? draftPlacement : null;
	public bool IsAnimating => previouslyAnimating;

	public WristView(Engine engine, Media media)
	{
		this.engine = engine;
		this.media = media;
	}

	public void Dispose() => Image.Dispose();

	public string At(PointF point)
	{
		var buttons = screen switch
		{
			Screen.Batteries => BatteryButtons,
			Screen.Placement => PlacementButtons,
			_ => PlayerButtons
		};

		foreach (var target in buttons)
		{
			if (target.Area.Contains((int)Math.Floor(point.X), (int)Math.Floor(point.Y)))
				return target.Id;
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
		NowPlaying track = media.Now;
		int available = MediaControls(track);
		switch (id)
		{
		case "adjust" when screen == Screen.Player && Settings.Wrist != 0:
			BeginPlacement(Settings.Wrist);
			return;
		case "batteries" when screen == Screen.Player:
			batteryPage = 0;
			ChangeScreen(Screen.Batteries);
			return;
		case "back" when screen == Screen.Batteries:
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
			draftPlacement = WristPlacement.Default;
			return;
		case "cancel" when screen == Screen.Placement:
			EndPlacement(save: false);
			return;
		case "done" when Adjusting:
			EndPlacement(save: true);
			return;
		case "mic" when screen == Screen.Player && engine.MicFound:
			engine.VoiceMuted = !engine.VoiceMuted;
			break;
		case "send" when screen == Screen.Player:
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

	private WristPlacement Placement => draftPlacement ?? (editingHand == 2 ? Settings.WristRight : Settings.WristLeft);
	private int LastBatteryPage => Math.Max(0, (Devices.Length - 1) / DevicesPerPage);

	private void SetPlacement(WristPlacement placement)
	{
		if (editingHand == 2) Settings.WristRight = placement;
		else Settings.WristLeft = placement;
	}

	public void BeginPlacement(int hand)
	{
		if (hand < 1 || hand > 2 || CalibrationHand == hand)
			return;
		if (Adjusting) EndPlacement(save: false);
		editingHand = hand;
		draftPlacement = Placement.Copy();
		axis = 0;
		ChangeScreen(Screen.Placement);
	}

	private void EndPlacement(bool save)
	{
		if (save && draftPlacement != null)
		{
			SetPlacement(draftPlacement);
			Settings.Save(engine);
		}
		draftPlacement = null;
		editingHand = 0;
		ChangeScreen(Screen.Player);
	}

	private void Nudge(int sign)
	{
		WristPlacement current = Placement.Copy();
		switch (axis)
		{
		case 0: current.X = Limit(current.X + sign * .005f, .2f); break;
		case 1: current.Y = Limit(current.Y + sign * .005f, .2f); break;
		case 2: current.Z = Limit(current.Z + sign * .005f, .2f); break;
		case 3: current.Pitch = Limit(current.Pitch + sign * 3f, 180f); break;
		case 4: current.Yaw = Limit(current.Yaw + sign * 3f, 180f); break;
		case 5: current.Roll = Limit(current.Roll + sign * 3f, 180f); break;
		case 6: current.Scale = Math.Max(.75f, Math.Min(1.5f, current.Scale + sign * .05f)); break;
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
		screen = next;
		MoveContent();
	}

	private void MoveContent() => moveAt = Stopwatch.GetTimestamp();

	public void PreviewScreen(string name)
	{
		if (name == "batteries")
		{
			screen = Screen.Batteries;
			batteryPage = 0;
		}
		else if (name == "adjust")
		{
			screen = Screen.Placement;
			editingHand = Settings.Wrist;
			axis = 0;
		}
		else screen = Screen.Player;
		moveAt = 0;
	}

	public bool Render(DateTime? previewTime = null)
	{
		DateTime time = previewTime ?? DateTime.Now;
		long tick = Stopwatch.GetTimestamp();
		bool reduced = Settings.ReduceMotion || previewTime.HasValue;
		ExpressiveTheme theme = ExpressiveTheme.Current;
		NowPlaying track = media.Now;
		Bitmap cover = track == null ? null : media.Cover;
		bool lyricsOn = Settings.Lyrics;
		LyricsSet lyrics = lyricsOn && track != null && screen == Screen.Player ? Lyrics?.Current : null;
		if (lyricMatch.Set != lyrics || lyricMatch.Track != track)
			lyricMatch = (lyrics, track, lyrics != null && lyrics.Matches(track));
		if (!lyricMatch.Matches)
			lyrics = null;

		double position = track?.Current ?? 0;
		int line = lyrics?.State == LyricsSet.Synced ? lyrics.LineAt(position) : -1;
		int word = line >= 0 ? lyrics.WordAt(line, position) : -1;
		int controls = MediaControls(track);
		int seconds = (int)position;
		bool player = screen == Screen.Player;
		batteryPage = Math.Min(batteryPage, LastBatteryPage);

		if (pressedId != Pressed)
		{
			pressedId = Pressed;
			if (Pressed != "") pressAt = tick;
		}
		float target = track?.Playing == true ? 1 : 0;
		if (target != morphTarget)
		{
			morphFrom = hasImage && !reduced ? MorphValue(tick) : target;
			morphTarget = target;
			morphAt = tick;
		}
		float move = reduced ? 1 : AnimationTime(moveAt, tick, ExpressiveMotion.MoveMilliseconds);
		float press = reduced ? 1 : AnimationTime(pressAt, tick, ExpressiveMotion.PressMilliseconds);
		float morph = reduced ? target : MorphValue(tick);
		bool animating = move < 1 || press < 1 || (!reduced && AnimationTime(morphAt, tick, ExpressiveMotion.MoveMilliseconds) < 1);

		var state = (time.Ticks / TimeSpan.TicksPerMinute, player ? track?.Title : null,
			player ? track?.Artist : null, player ? track?.AppId : null, player && target == 1,
			player ? seconds : 0, player ? (int)(track?.Duration ?? 0) : 0, player ? cover : null,
			player ? controls : 0, lyrics, lyricsOn, line, word, engine.MicFound, engine.VoiceMuted, engine.Enabled,
			engine.SourceFound, Hover, Pressed, theme, screen, Devices, batteryPage, axis,
			Adjusting ? DisplayedPlacement(Placement) : 0, reduced);
		// Redraw the settled state once after motion. Idle screens need no continuous rendering.
		if (hasImage && !animating && !previouslyAnimating && state.Equals(last))
			return false;

		using (Graphics g = Graphics.FromImage(Image))
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
			g.Clear(Color.Transparent);
			Fill(g, new RectangleF(0, 0, W, H), 62, theme.Background);
			using GraphicsPath bezel = Panel.RoundPath(new RectangleF(1, 1, W - 2, H - 2), 61);
			using Pen outline = new Pen(theme.Outline, 1);
			g.DrawPath(outline, bezel);
			g.SetClip(bezel, CombineMode.Replace);
			DrawHeader(g, theme, time, track, press);
			GraphicsState body = g.Save();
			g.SetClip(new RectangleF(0, 134, W, H - 134), CombineMode.Intersect);
			g.TranslateTransform(0, (1 - ExpressiveMotion.Spring(move)) * 19);
			switch (screen)
			{
			case Screen.Batteries: DrawBatteries(g, theme, press); break;
			case Screen.Placement: DrawPlacement(g, theme, press); break;
			default: DrawPlayer(g, theme, track, cover, seconds, lyrics, line, word, controls, press, morph); break;
			}
			g.Restore(body);
			if (move < 1)
			{
				int opacity = (int)(72 * (1 - ExpressiveMotion.Ease(move)));
				using SolidBrush veil = new SolidBrush(Color.FromArgb(opacity, theme.Background));
				g.FillRectangle(veil, 0, 134, W, H - 134);
			}
		}
		last = state;
		hasImage = true;
		previouslyAnimating = animating;
		return true;
	}

	private bool previouslyAnimating;

	private static float AnimationTime(long start, long now, int milliseconds)
		=> start == 0 ? 1f : Math.Min(1f, (float)((now - start) * 1000.0 / Stopwatch.Frequency / milliseconds));

	private float MorphValue(long tick)
		=> morphFrom + (morphTarget - morphFrom) * ExpressiveMotion.Spring(AnimationTime(morphAt, tick, ExpressiveMotion.MoveMilliseconds));

	private void DrawHeader(Graphics g, ExpressiveTheme theme, DateTime time, NowPlaying track, float press)
	{
		Label(g, time.ToString("HH:mm", CultureInfo.InvariantCulture), 70, 2, theme.Text, new RectangleF(28, 23, 281, 77), Left);
		string locale = L.Code == "pt" ? "pt-BR" : L.Code == "zh" ? "zh-CN" : L.Code;
		Label(g, L.Upper(time.ToString("ddd d MMM", CultureInfo.GetCultureInfo(locale))), 16, 2, theme.Muted, new RectangleF(29, 100, 204, 27), Left);
		string name = screen == Screen.Player ? SourceCaption(track) : "MixMic";
		Label(g, L.Upper(name), 15, 2, theme.Accent, new RectangleF(226, 100, 163, 27), Right);
		string id = screen == Screen.Player ? "adjust" : screen == Screen.Batteries ? "back" : "cancel";
		DrawGlyphButton(g, PlayerButtons[0].Area, id, id == "adjust" ? "adjust" : "back", theme, theme.Container, theme.Accent, 24, press);
	}

	private void DrawPlayer(Graphics g, ExpressiveTheme theme, NowPlaying track, Bitmap cover, int position,
		LyricsSet lyrics, int line, int word, int controls, float press, float morph)
	{
		Fill(g, new RectangleF(24, 143, 368, 136), 32, theme.Surface);
		Rectangle art = new Rectangle(39, 156, 66, 66);
		Fill(g, art, 23, theme.Container);
		bool hasCover = false;
		if (cover != null)
		{
			using GraphicsPath path = Panel.RoundPath(art, 23);
			GraphicsState clip = g.Save();
			g.SetClip(path, CombineMode.Intersect);
			hasCover = media.DrawCover(g, art, cover);
			g.Restore(clip);
		}
		if (!hasCover)
			Panel.Glyph(g, "music", 72, 189, 35, theme.Accent);
		string title = string.IsNullOrWhiteSpace(track?.Title) ? L.T("Aucune lecture", "Nothing playing") : track.Title;
		Label(g, title, 26, 2, theme.Text, new RectangleF(120, 157, 250, 34), Left);
		Label(g, track == null ? L.T("Ouvre ton lecteur", "Open your player") : track.Artist, 18, 1, theme.Muted,
			new RectangleF(120, 191, 250, 27), Left);
		DrawBar(g, new RectangleF(43, 232, 330, 9), track?.Duration > 0 ? (float)(position / track.Duration) : 0,
			theme.Outline, theme.Accent);
		Label(g, track != null ? Panel.Time(position) : "—", 15, 2, theme.Muted, new RectangleF(43, 241, 150, 25), Left);
		Label(g, track?.Duration > 0 ? Panel.Time(track.Duration) : "—", 15, 2, theme.Muted, new RectangleF(223, 241, 150, 25), Right);

		DrawLyrics(g, theme, track, lyrics, line, word);
		for (int i = 0; i < 3; i++)
		{
			var action = PlayerButtons[i + 1];
			bool enabled = (controls & (1 << i)) != 0;
			bool primary = i == 1 && enabled;
			float radius = i == 1 ? 34 - 16 * morph : 25;
			DrawGlyphButton(g, action.Area, action.Id, i == 1 && track?.Playing == true ? "pause" : action.Id,
				theme, primary ? theme.Accent : theme.Container, primary ? theme.OnAccent : enabled ? theme.Text : theme.Muted,
				radius, enabled ? press : 1);
		}

		string mic = !engine.MicFound ? L.T("Micro absent", "Mic missing")
			: engine.VoiceMuted ? L.T("Micro coupé", "Mic muted") : L.T("Micro ouvert", "Mic on");
		string send = !engine.Enabled ? L.T("Envoi coupé", "Send off")
			: !engine.SourceFound ? L.T("Source absente", "Source missing") : L.T("Envoi actif", "Send on");
		DrawStatus(g, theme, PlayerButtons[4], mic, engine.MicFound && !engine.VoiceMuted ? theme.Accent : theme.Warning, press);
		DrawStatus(g, theme, PlayerButtons[5], send, !engine.Enabled ? theme.Muted : engine.SourceFound ? theme.Alternate : theme.Warning, press);
		RectangleF summary = DrawButton(g, PlayerButtons[6].Area, "batteries", theme, theme.Surface, 22, press);
		VrDeviceStatus headset = Array.Find(Devices, device => device.IsHeadset);
		VrDeviceStatus low = null;
		foreach (VrDeviceStatus device in Devices)
		{
			if (device.Battery >= 0 && device.Battery <= 20 && !device.Charging && (low == null || device.Battery < low.Battery))
				low = device;
		}
		Color batteryInk = low == null ? theme.Accent : theme.Warning;
		DrawSymbol(g, "battery", summary.X + 26, summary.Y + summary.Height / 2, batteryInk);
		Label(g, low?.Name ?? L.T("Batteries VR", "VR batteries"), 17, 2, theme.Text,
			new RectangleF(summary.X + 49, summary.Y, 200, summary.Height), Left);
		int summaryLevel = low?.Battery ?? headset?.Battery ?? -1;
		Label(g, summaryLevel >= 0 ? summaryLevel + " %" : "—", 17, 2, batteryInk,
			new RectangleF(summary.Right - 124, summary.Y, 82, summary.Height), Right);
		DrawSymbol(g, "right", summary.Right - 22, summary.Y + summary.Height / 2, theme.Muted);
	}

	private void DrawBatteries(Graphics g, ExpressiveTheme theme, float press)
	{
		Label(g, L.T("Batteries VR", "VR batteries"), 33, 2, theme.Text, new RectangleF(26, 146, 366, 44), Left);
		Label(g, L.T("Casque, manettes et trackers", "Headset, controllers and trackers"), 17, 1, theme.Muted,
			new RectangleF(27, 194, 364, 26), Left);

		if (Devices.Length == 0)
		{
			RectangleF empty = new RectangleF(24, 254, 368, 195);
			Fill(g, empty, 33, theme.Surface);
			DrawSymbol(g, "battery", 208, 306, theme.Accent);
			Label(g, L.T("Aucun appareil détecté", "No devices detected"), 23, 2, theme.Text,
				new RectangleF(38, 334, 340, 37), Center);
			Label(g, L.T("Connecte tes appareils à SteamVR.", "Connect your devices to SteamVR."), 16, 1, theme.Muted,
				new RectangleF(38, 376, 340, 36), Center);
		}

		for (int i = 0; i < DevicesPerPage; i++)
		{
			int index = batteryPage * DevicesPerPage + i;
			if (index >= Devices.Length) break;
			VrDeviceStatus device = Devices[index];
			int y = 229 + i * 64;
			Fill(g, new RectangleF(24, y, 368, 58), i == 0 ? 24 : 15, theme.Surface);
			Color color = device.Battery >= 0 && device.Battery <= 20 && !device.Charging ? theme.Warning : theme.Accent;
			DrawSymbol(g, "battery", 50, y + 29, device.Battery < 0 ? theme.Muted : color);
			Label(g, device.Name, 18, 2, theme.Text, new RectangleF(72, y + 6, 212, 27), Left);
			if (device.Charging)
				Label(g, L.T("En charge", "Charging"), 13, 1, theme.Alternate, new RectangleF(72, y + 32, 212, 20), Left);
			else if (device.Battery >= 0)
				DrawBar(g, new RectangleF(72, y + 39, 183, 5), device.Battery / 100f, theme.Outline, color);
			else
				Label(g, L.T("Niveau indisponible", "Level unavailable"), 13, 1, theme.Muted,
					new RectangleF(72, y + 32, 212, 20), Left);
			Label(g, device.Battery >= 0 ? device.Battery + " %" : "—", 22, 2, device.Battery < 0 ? theme.Muted : color,
				new RectangleF(274, y, 99, 58), Right);
		}

		if (LastBatteryPage > 0)
		{
			DrawGlyphButton(g, BatteryButtons[1].Area, "battery-prev", "back", theme, theme.Container,
				batteryPage > 0 ? theme.Text : theme.Muted, 21, press);
			DrawGlyphButton(g, BatteryButtons[2].Area, "battery-next", "right", theme, theme.Container,
				batteryPage < LastBatteryPage ? theme.Text : theme.Muted, 21, press);
			Label(g, (batteryPage + 1) + " / " + (LastBatteryPage + 1), 18, 2, theme.Muted, new RectangleF(115, 569, 186, 48), Center);
		}
		else if (Devices.Length > 0)
		{
			string count = Devices.Length == 1 ? L.T("1 appareil connecté", "1 connected device")
				: L.F("{0} appareils connectés", "{0} connected devices", Devices.Length);
			Label(g, count, 17, 1, theme.Muted,
				new RectangleF(24, 573, 368, 40), Center);
		}
	}

	private void DrawPlacement(Graphics g, ExpressiveTheme theme, float press)
	{
		Label(g, L.T("Caler la montre", "Fit the watch"), 33, 2, theme.Text, new RectangleF(26, 146, 366, 44), Left);
		Label(g, editingHand == 2 ? L.T("Poignet droit", "Right wrist") : L.T("Poignet gauche", "Left wrist"), 17, 1,
			theme.Muted, new RectangleF(27, 194, 364, 26), Left);
		Fill(g, new RectangleF(24, 220, 368, 225), 29, theme.Surface);
		DrawGlyphButton(g, PlacementButtons[1].Area, "axis-prev", "back", theme, theme.Container, theme.Accent, 19, press);
		DrawGlyphButton(g, PlacementButtons[2].Area, "axis-next", "right", theme, theme.Container, theme.Accent, 19, press);

		string label = axis switch
		{
			0 => L.T("Latéral", "Sideways"),
			1 => L.T("Hauteur", "Height"),
			2 => L.T("Distance", "Distance"),
			3 => L.T("Inclinaison", "Tilt"),
			4 => L.T("Orientation", "Turn"),
			5 => L.T("Rotation", "Twist"),
			_ => L.T("Taille", "Size")
		};
		Label(g, label, 20, 2, theme.Text, new RectangleF(112, 228, 192, 51), Center);
		float value = DisplayedPlacement(Placement);
		float delta = value - DisplayedPlacement(WristPlacement.Default);
		string display = axis == 6 ? Math.Round(value * 100) + " %"
			: axis >= 3 ? delta.ToString("+0;-0;0", CultureInfo.CurrentCulture) + "°"
			: (delta * 100).ToString("+0.0;-0.0;0", CultureInfo.CurrentCulture) + " cm";
		Label(g, display, 50, 2, theme.Accent, new RectangleF(32, 278, 352, 78), Center);
		DrawGlyphButton(g, PlacementButtons[3].Area, "minus", "minus", theme, theme.Container, theme.Accent, 24, press);
		DrawGlyphButton(g, PlacementButtons[4].Area, "plus", "plus", theme, theme.Container, theme.Accent, 24, press);
		DrawTextButton(g, PlacementButtons[5], L.T("Remettre par défaut", "Reset placement"), theme, theme.Container, theme.Text, press);
		Label(g, L.T("Valable pour ce poignet.", "Applies to this wrist."), 16, 1, theme.Muted, new RectangleF(24, 511, 368, 34), Center);
		DrawTextButton(g, PlacementButtons[6], L.T("Enregistrer", "Save"), theme, theme.Accent, theme.OnAccent, press);
	}

	private static string SourceCaption(NowPlaying track)
	{
		if (track == null) return "MixMic";
		string id = track.AppId ?? "";
		if (id.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0) return "Spotify";
		if (id.IndexOf("Firefox", StringComparison.OrdinalIgnoreCase) >= 0) return "Firefox";
		if (id.IndexOf("Chrome", StringComparison.OrdinalIgnoreCase) >= 0) return "Chrome";
		if (id.IndexOf("Edge", StringComparison.OrdinalIgnoreCase) >= 0) return "Edge";
		if (id.IndexOf("VLC", StringComparison.OrdinalIgnoreCase) >= 0) return "VLC";
		return L.T("Lecteur Windows", "Windows media");
	}

	private static void DrawLyrics(Graphics g, ExpressiveTheme theme, NowPlaying track, LyricsSet lyrics, int line, int word)
	{
		bool synced = lyrics?.State == LyricsSet.Synced;
		Fill(g, new RectangleF(24, 292, 368, 130), 30, theme.Surface);
		Fill(g, new RectangleF(40, 311, 4, 57), 2, synced ? theme.Accent : theme.Outline);
		RectangleF current = new RectangleF(53, 302, 319, 71);
		RectangleF next = new RectangleF(53, 378, 315, 27);
		if (synced)
		{
			string text = line >= 0 ? lyrics.Lines[line].Text : "";
			if (string.IsNullOrWhiteSpace(text))
				Label(g, "♪", 30, 2, theme.Accent, current, Left);
			else
				DrawActiveLyric(g, lyrics.Lines[line], word, current, 26, theme.Text, theme.Accent);
			if (line + 1 < lyrics.Lines.Length)
			{
				string after = lyrics.Lines[line + 1].Text;
				Label(g, after == "" ? "♪" : after, 18, 1, theme.Muted, next, Left);
			}
			return;
		}
		if (lyrics?.State == LyricsSet.Plain && lyrics.Lines.Length > 0)
		{
			Label(g, lyrics.Lines[0].Text, 23, 1, theme.Text, current, Wrapped);
			Label(g, L.T("Paroles non synchronisées", "Lyrics without timestamps"), 16, 1, theme.Muted, next, Left);
			return;
		}
		string message = !Settings.Lyrics ? L.T("Paroles désactivées", "Lyrics off")
			: track == null ? L.T("Les paroles apparaîtront avec le morceau.", "Lyrics will appear when music plays.")
			: lyrics == null || lyrics.State == LyricsSet.Searching ? L.T("Recherche des paroles…", "Looking up lyrics…")
			: lyrics.State == LyricsSet.Instrumental ? L.T("Morceau instrumental", "Instrumental track")
			: lyrics.State == LyricsSet.Failed ? L.T("Paroles indisponibles", "Lyrics unavailable")
			: L.T("Aucune parole trouvée", "No lyrics found");
		Label(g, message, 22, 1, theme.Muted, new RectangleF(53, 312, 319, 86), Wrapped);
	}

	internal static void DrawActiveLyric(Graphics g, LyricLine line, int word, RectangleF area, int px, Color ink, Color accent, StringFormat format = null)
	{
		format = format ?? Wrapped;
		Font font = Panel.GetFont(px, 2);
		using SolidBrush baseline = new SolidBrush(ink);
		g.DrawString(line.Text, font, baseline, area, format);
		if (word < 0 || word >= line.Words.Length)
			return;

		int start = 0;
		for (int i = 0; i < word; i++)
			start += line.Words[i].Text.Length;
		int length = line.Words[word].Text.Length;
		if (length == 0 || start + length > line.Text.Length)
			return;

		using StringFormat glyph = new StringFormat(format);
		glyph.SetMeasurableCharacterRanges(new[] { new CharacterRange(start, length) });
		using Region region = g.MeasureCharacterRanges(line.Text, font, area, glyph)[0];
		GraphicsState clip = g.Save();
		g.SetClip(region, CombineMode.Intersect);
		using SolidBrush highlight = new SolidBrush(accent);
		g.DrawString(line.Text, font, highlight, area, format);
		g.Restore(clip);
	}

	private void DrawStatus(Graphics g, ExpressiveTheme theme, (string Id, Rectangle Area) button, string label,
		Color dot, float progress)
	{
		RectangleF area = DrawButton(g, button.Area, button.Id, theme, theme.Container, 21, progress);
		using SolidBrush status = new SolidBrush(dot);
		g.FillEllipse(status, area.X + 13, area.Y + area.Height / 2 - 4, 8, 8);
		Label(g, label, 17, 2, theme.Text, new RectangleF(area.X + 29, area.Y, area.Width - 38, area.Height), Left);
	}

	private void DrawGlyphButton(Graphics g, Rectangle area, string action, string glyph, ExpressiveTheme theme,
		Color fill, Color ink, float radius, float progress)
	{
		RectangleF shape = DrawButton(g, area, action, theme, fill, radius, progress);
		float cx = shape.X + shape.Width / 2, cy = shape.Y + shape.Height / 2;
		if (glyph == "prev" || glyph == "next" || glyph == "play" || glyph == "pause")
			Panel.Glyph(g, glyph, cx, cy, 37, ink);
		else DrawSymbol(g, glyph, cx, cy, ink);
	}

	private void DrawTextButton(Graphics g, (string Id, Rectangle Area) button, string text, ExpressiveTheme theme,
		Color fill, Color ink, float progress)
	{
		RectangleF area = DrawButton(g, button.Area, button.Id, theme, fill, 25, progress);
		Label(g, text, 19, 2, ink, area, Center);
	}

	private RectangleF DrawButton(Graphics g, Rectangle area, string id, ExpressiveTheme theme, Color fill,
		float radius, float progress)
	{
		bool activated = progress < 1f && pressedId == id;
		float scale = activated ? 0.93f + 0.07f * ExpressiveMotion.Spring(progress) : 1;
		float w = area.Width * scale, h = area.Height * scale;
		RectangleF shape = new RectangleF(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);
		if (Hover == id)
			fill = ExpressiveTheme.Blend(fill, theme.Text, 0.10f);
		if (activated)
		{
			float decay = 1 - ExpressiveMotion.Ease(progress);
			fill = ExpressiveTheme.Blend(fill, theme.Text, decay * .13f);
			radius -= 11 * decay;
		}
		else if (Pressed == id)
			fill = ExpressiveTheme.Blend(fill, theme.Text, .12f);
		Fill(g, shape, Math.Max(6, radius), fill);
		return shape;
	}

	private static void DrawSymbol(Graphics g, string icon, float x, float y, Color color)
	{
		using Pen p = new Pen(color, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
		switch (icon)
		{
		case "battery":
			using (GraphicsPath body = Panel.RoundPath(new RectangleF(x - 9, y - 6, 17, 12), 3))
				g.DrawPath(p, body);
			g.DrawLine(p, x + 11, y - 2, x + 11, y + 2);
			break;
		case "adjust":
			g.DrawLine(p, x - 11, y - 5, x + 11, y - 5);
			g.DrawLine(p, x - 11, y + 5, x + 11, y + 5);
			using (SolidBrush fill = new SolidBrush(color))
			{
				g.FillEllipse(fill, x - 7, y - 9, 8, 8);
				g.FillEllipse(fill, x + 1, y + 1, 8, 8);
			}
			break;
		case "right":
		case "back":
			int direction = icon == "right" ? 1 : -1;
			g.DrawLine(p, x - 3 * direction, y - 7, x + 4 * direction, y);
			g.DrawLine(p, x + 4 * direction, y, x - 3 * direction, y + 7);
			break;
		case "plus":
			g.DrawLine(p, x, y - 9, x, y + 9);
			goto case "minus";
		case "minus":
			g.DrawLine(p, x - 9, y, x + 9, y);
			break;
		}
	}

	private static void DrawBar(Graphics g, RectangleF area, float amount, Color track, Color accent)
	{
		Fill(g, area, area.Height / 2, track);
		if (amount <= 0) return;
		float width = Math.Min(1, amount) * area.Width;
		Fill(g, new RectangleF(area.X, area.Y, width, area.Height), Math.Min(area.Height, width) / 2, accent);
	}

	private static StringFormat Format(StringAlignment alignment) => new StringFormat(StringFormat.GenericTypographic)
	{
		Alignment = alignment,
		LineAlignment = StringAlignment.Center,
		FormatFlags = StringFormatFlags.NoWrap,
		Trimming = StringTrimming.EllipsisCharacter
	};

	private static void Label(Graphics g, string value, int size, int face, Color color, RectangleF area, StringFormat format)
	{
		if (string.IsNullOrEmpty(value)) return;
		using SolidBrush brush = new SolidBrush(color);
		g.DrawString(value, Panel.GetFont(size, face), brush, area, format);
	}

	private static void Fill(Graphics g, RectangleF area, float radius, Color color)
	{
		using SolidBrush brush = new SolidBrush(color);
		if (radius <= 0f)
		{
			g.FillRectangle(brush, area);
			return;
		}
		using GraphicsPath path = Panel.RoundPath(area, radius);
		g.FillPath(brush, path);
	}
}
