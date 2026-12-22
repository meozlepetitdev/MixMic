using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace MixMic;

internal sealed partial class WristView
{
	private const double IntroSeconds = 10;
	internal const double WakeSeconds = .9;
	// All tile offsets and spring samples use the same reference timeline.
	// Stretch the entire sequence so a slower wake has no idle tail.
	private const int WakeTimelineMs = 500;
	private const float ClockStart = 2.6f, ClockEnd = 7.5f;
	private int gameSeen;
	private long introStart = -1, wakeStart = -1;
	private MotionSpring wake, bloom, wordmark, clockIn, clockOut, reveal;
	private MotionSpring micState, sendState, albumEntry, sourceChoice, volumeThumb, hoverMotion;
	private string hoverId = "";
	public bool Starting => introStart >= 0;
	internal bool Waking => wakeStart >= 0;
	private float WakeScale => .94f + .06f * wake.Value;
	private float WakeX(float x) => (x - W * .5f * (1 - WakeScale)) / WakeScale;
	private const float WakeSlope = .28f;
	private float wakeMs;
	private Bitmap tileLayer;

	// All tiles sample the same Wear springs, with different launch times.
	// Sampling once per millisecond avoids recalculating a spring for every hit
	// test and keeps the motion identical after a skipped compositor frame.
	private static readonly float[] WakeSpatial = SampleWake(MotionTokens.WearSpatialDefault);
	private static readonly float[] WakeFast = SampleWake(MotionTokens.WearSpatialFast);
	private static readonly float[] WakeEffects = SampleWake(MotionTokens.WearEffectsDefault);

	private static float[] SampleWake(SpringSpec spec)
	{
		var values = new float[WakeTimelineMs + 1];
		var spring = new MotionSpring(0);
		spring.Retarget(1, spec, 0);
		for (int i = 1; i < values.Length; i++)
		{
			spring.Advance(i * Stopwatch.Frequency / 1000);
			values[i] = spring.Value;
		}
		return values;
	}

	private float Arrival(RectangleF tile, float[] curve, float delay = 0)
	{
		if (!Waking || screen != Screen.Player) return 1;
		float depth = tile.Y + tile.Height / 2 + WakeSlope * (tile.X + tile.Width / 2);
		float launch = Math.Max(0, .39f * depth - 12);
		if (tile == Playback) launch -= 28;
		if (tile == Previous || tile == Next) launch += 24;
		float age = wakeMs - launch - delay;
		if (age <= 0) return 0;
		float value = curve[Math.Min(curve.Length - 1, (int)age)];
		return value + (1 - value) * Smooth((wakeMs / WakeTimelineMs - .9f) * 10);
	}

	private void AdvanceWake(long tick)
	{
		float p = Unit((float)((tick - wakeStart) / (WakeSeconds * Stopwatch.Frequency)));
		wakeMs = p * WakeTimelineMs;
		wake.Advance(wakeStart + (long)(wakeMs * .001 * Stopwatch.Frequency));
	}

	private float TileOpacity(RectangleF tile) => Capsule ? RevealTile(tile) : Unit(Arrival(tile, WakeEffects));

	// The same transform is used for painting and pointing. Each tile lifts
	// around its own center, settles and stops requesting work after wake.
	private (float Scale, float X, float Y) WakePose(RectangleF tile)
	{
		float cx = tile.X + tile.Width / 2, cy = tile.Y + tile.Height / 2;
		if (Capsule)
		{
			float gap = 1 - RevealTile(tile);
			float shrinkBy = gap * (tile == Playback ? .16f : .09f);
			return (1-shrinkBy,cx*shrinkBy,cy*shrinkBy+gap*(cy < 310 ? 14 : cy < 405 ? 8 : -14));
		}
		bool side = tile == Previous || tile == Next;
		float remaining = 1 - Arrival(tile, side ? WakeFast : WakeSpatial);
		float shrink = (side || tile == Playback ? .36f : tile == ClockTile ? .12f : .19f) * remaining;
		float spread = side ? (W / 2 - cx) * .13f * remaining : 0;
		return (1 - shrink, cx * shrink + spread, cy * shrink + (side ? 9 : 25) * remaining);
	}

	private readonly struct TileTransform : IDisposable
	{
		private readonly Graphics canvas;
		private readonly GraphicsState state;
		private readonly Bitmap layer;
		private readonly Graphics paint;
		private readonly Rectangle bounds;
		private readonly float opacity;
		public readonly bool Hidden;

		public TileTransform(WristView view, ref Graphics g, RectangleF tile)
		{
			this = default;
			opacity = view.TileOpacity(tile);
			Hidden = opacity < .002f;
			if (Hidden) return;
			var pose = view.WakePose(tile);
			canvas = g;
			if (opacity < .998f)
			{
				// Composite the entire tile once, including its text and artwork.
				// All fading tiles share one small buffer. Pixels outside the
				// tile stay transparent, even over a custom wallpaper.
				bounds = Rectangle.FromLTRB((int)Math.Floor(tile.Left * pose.Scale + pose.X) - 8,
					(int)Math.Floor(tile.Top * pose.Scale + pose.Y) - 8,
					(int)Math.Ceiling(tile.Right * pose.Scale + pose.X) + 8,
					(int)Math.Ceiling(tile.Bottom * pose.Scale + pose.Y) + 8);
				if (view.tileLayer == null || bounds.Height > view.tileLayer.Height)
				{
					view.tileLayer?.Dispose();
					view.tileLayer = new Bitmap(W, Math.Max(MediaTile.Height, (int)tile.Height) + 32, PixelFormat.Format32bppPArgb);
				}
				layer = view.tileLayer;
				g = paint = Graphics.FromImage(layer);
				g.Clear(Color.Transparent);
				g.SmoothingMode = SmoothingMode.AntiAlias;
				g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
				g.TranslateTransform(-bounds.X, -bounds.Y);
			}
			else state = g.Save();
			g.TranslateTransform(pose.X, pose.Y);
			g.ScaleTransform(pose.Scale, pose.Scale);
		}

		public void Dispose()
		{
			if (paint == null) { canvas?.Restore(state); return; }
			paint.Dispose();
			using var fade = new ImageAttributes();
			fade.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
			canvas.DrawImage(layer, bounds, 0, 0, bounds.Width, bounds.Height, GraphicsUnit.Pixel, fade);
		}
	}

	private TileTransform Lift(ref Graphics g, RectangleF tile) =>
		(Waking || Capsule) && screen == Screen.Player ? new TileTransform(this, ref g, tile) : default;

	private bool ContainsTile(RectangleF area, PointF point, RectangleF tile)
	{
		if (Waking && screen == Screen.Player)
		{
			if (TileOpacity(tile) < .45f) return false;
			var pose = WakePose(tile);
			point.X = (point.X - pose.X) / pose.Scale;
			point.Y = (point.Y - pose.Y) / pose.Scale;
		}
		return area.Contains(point);
	}

	// Called only for a confirmed, visible wrist. A tracking hiccup or an
	// overlay recreation does not start the long sequence again.
	internal void OnVisible(int game, bool rising, long tick, bool reduced)
	{
		if (rising && notice != null && Inbox.ShouldClose(tick)) ClearNotice();
		if (game == 0) gameSeen = 0;
		if (rising && Settings.SmartGlance && screen == Screen.Player &&
			(reduced || game <= 0 || game == gameSeen) && !Starting)
		{
			if (reduced && game >= 0) gameSeen = game;
			BeginGlance(tick);
			return;
		}
		if (reduced || Adjusting)
		{
			FinishEntrance();
			if (reduced && game >= 0) gameSeen = game;
			return;
		}
		if (game != gameSeen && game > 0 && !Sliding && Pressed == "" && screen == Screen.Player)
		{
			gameSeen = game;
			introStart = tick;
			wakeStart = -1;
			Entry(ref bloom, tick, MotionTokens.WearSpatialSlow);
			Entry(ref wordmark, tick + Stopwatch.Frequency * 9 / 10, MotionTokens.WearSpatialDefault);
			Entry(ref clockIn, tick + (long)(Stopwatch.Frequency * ClockStart), MotionTokens.WearSpatialSlow);
			Entry(ref clockOut, tick + (long)(Stopwatch.Frequency * ClockEnd), MotionTokens.WearSpatialDefault);
			Entry(ref reveal, tick + Stopwatch.Frequency * 94 / 10, MotionTokens.WearSpatialSlow);
		}
		else
		{
			if (game == 0 && Starting) FinishEntrance();
			if (rising && (!Starting || tick - introStart >= IntroSeconds * Stopwatch.Frequency))
			{
				introStart = -1;
				wakeStart = tick;
				Entry(ref wake, tick, MotionTokens.WearSpatialDefault);
				AdvanceWake(tick);
			}
		}
	}

	private void FinishEntrance()
	{
		if (Starting || Waking) hasImage = false;
		introStart = wakeStart = -1;
	}

	private static void Entry(ref MotionSpring spring, long tick, SpringSpec spec)
	{
		spring.Snap(0);
		spring.Retarget(1, spec, tick);
	}

	private static float Unit(float value) => Math.Min(1, Math.Max(0, value));

	private static bool Animate(ref MotionSpring spring, float target, SpringSpec spec, long tick, bool instant)
	{
		if (instant) spring.Snap(target);
		else if (spring.Target != target) spring.Retarget(target, spec, tick);
		spring.Advance(tick);
		return spring.IsActive;
	}

	private bool AdvanceDetails(long tick, bool reduced, bool player, NowPlaying track)
	{
		bool instant = reduced || !hasImage || last.Screen != screen;
		bool moving = Animate(ref micState, engine.MicFound && !engine.VoiceMuted ? 1 : 0,
			MotionTokens.WearEffectsDefault, tick, instant || !player);
		moving |= Animate(ref sendState, engine.Enabled && engine.SourceFound ? 1 : 0,
			MotionTokens.WearEffectsDefault, tick, instant || !player);
		moving |= Animate(ref sourceChoice, spotifySelected ? 1 : 0, MotionTokens.WearSpatialFast,
			tick, instant || screen != Screen.Volume);
		moving |= Animate(ref volumeThumb, sliding || Hover == "gain" ? 1 : 0, MotionTokens.WearSpatialFast,
			tick, instant || screen != Screen.Volume);
		if (instant || screen != Screen.Player || Settings.Face != WatchFace.Music) albumEntry.Snap(1);
		else if (track?.Title != last.Title) Entry(ref albumEntry, tick, MotionTokens.WearSpatialDefault);
		albumEntry.Advance(tick);
		if (Hover != "" && hoverId != Hover) { hoverId = Hover; hoverMotion.Snap(0); }
		moving |= Animate(ref hoverMotion, Hover == "" ? 0 : 1, MotionTokens.WearEffectsFast, tick, instant);
		return moving || albumEntry.IsActive;
	}

	// One persistent texture throughout. The intro uses vector geometry and
	// the same motion tokens as the interactive watch, with no background task.
	private void DrawIntro(Graphics g, ExpressiveTheme t, double seconds, DateTime local)
	{
		float exit = Unit(reveal.Value);
		int opacity = (int)Math.Round(255 * (1 - exit));
		Color Ink(Color color) => Color.FromArgb(opacity, color);
		using (var bg = new SolidBrush(Ink(t.Background))) g.FillRectangle(bg, 0, 0, W, H);
		float time = (float)seconds;
		float cy = 320 - 42 * wordmark.Value - 30 * exit;
		float beat = (float)Math.Sin(time * Math.PI * .83);
		float dial = Unit(clockIn.Value - clockOut.Value);
		float size = (64 + 173 * bloom.Value + 16 * (clockIn.Value - clockOut.Value)) * (1 - .42f * exit);
		float petals = (.64f + .35f * beat) * (1 - dial);
		Color accent = ExpressiveTheme.Blend(t.Accent, t.Alternate, .5f - .5f * beat);
		var saved = g.Save();
		g.TranslateTransform(W / 2, cy);
		g.RotateTransform(time * 16 + (1 - bloom.Value) * -58);
		using (var shape = MaterialPaint.Rosette(new RectangleF(-size/2, -size/2, size, size), petals, introCurve))
		using (var fill = new SolidBrush(Ink(accent))) g.FillPath(fill, shape);
		g.Restore(saved);

		// Two wave strokes become the hands of a clock, then return to the logo.
		float energy = Unit((time - .25f) * 2) * Unit((8.9f - time) * 1.8f);
		var hands = dial > 0 ? ClockAngles(local, time) : default;
		float unfold = Smooth((time - ClockStart - .10f) / .32f) * Smooth((ClockEnd + .14f - time) / .32f);
		if (dial > 0) DrawClockMarks(g, t, cy, size, time, dial, hands.Minute);
		using var stroke = new Pen(Ink(t.OnAccent)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
		for (int i = -2; i <= 2; i++)
		{
			bool hand = Math.Abs(i) == 1;
			if (!hand && dial >= .98f) continue;
			float baseHeight = i == 0 ? .50f : Math.Abs(i) == 1 ? .31f : .155f;
			float swing = (float)Math.Sin(5.1 * time + i * 1.75) * .11f;
			float h = size * (.07f + Unit(bloom.Value) * (baseHeight - .07f + energy * swing));
			float width = size * .055f;
			float x = W/2 + i * size * .106f * (1 - dial);
			float length = Math.Max(.05f, (h - width) / 2) * (1 - dial);
			double angle = i < 0 ? hands.Hour : hands.Minute;
			float reach = hand ? unfold * size * (i < 0 ? .225f : .323f) : 0;
			stroke.Width = width * (hand ? 1 - i * dial * .18f : 1 - dial);
			g.DrawLine(stroke, x, cy + length, x + reach * (float)Math.Sin(angle), cy - length - reach * (float)Math.Cos(angle));
		}
		if (dial > 0) DrawSecondHand(g, t, accent, cy, size, time, dial, hands.Second, local.Millisecond);
		float r = size * .58f;
		using (var pen = new Pen(Ink(t.SurfaceHighest), 7)) g.DrawEllipse(pen, W/2-r, cy-r, 2*r, 2*r);
		using (var pen = new Pen(Ink(t.Alternate), 7) { StartCap = LineCap.Round, EndCap = LineCap.Round })
			g.DrawArc(pen, W/2-r, cy-r, 2*r, 2*r, -90, 360 * Unit(time / 9.4f));
		double a = 2 * Math.PI * Unit(time / 9.4f) - Math.PI / 2;
		using (var dot = new SolidBrush(Ink(t.Alternate)))
			g.FillEllipse(dot, W/2 + r * (float)Math.Cos(a) - 8, cy + r * (float)Math.Sin(a) - 8, 16, 16);
		float title = Unit(wordmark.Value);
		Label(g, "MixMic", 54, 2, Color.FromArgb((int)(title * opacity), t.Text),
			new RectangleF(0, 452 - 25 * wordmark.Value, W, 70), Center);
		float y = 517 - 24 * wordmark.Value;
		Label(g, "VRChat", 21, 2, Color.FromArgb((int)(title * opacity * Unit(1 - 2 * dial)), t.Alternate),
			new RectangleF(0, y - 14 * dial, W, 39), Center);
		if (dial > 0) Label(g, local.ToString("HH:mm"), 29, 2, Color.FromArgb((int)(Unit(2 * dial - 1) * opacity), t.Alternate),
			new RectangleF(0, y + 22 * (1 - clockIn.Value + clockOut.Value), W, 39), Center);
	}

	private static float Smooth(float x)
	{
		x = Unit(x);
		return x * x * (3 - 2 * x);
	}

	// Wind each hand relative to its live angle, so midnight and dropped frames
	// never reverse the sweep. The small overshoot settles before the next hand.
	internal static (double Hour, double Minute, double Second) ClockAngles(DateTime local, float time)
	{
		double Remaining(float start, float duration)
		{
			float p = (time - ClockStart - start) / duration;
			return 1 - 1.015 * Smooth(p / .84f) + .015 * Smooth((p - .84f) / .16f);
		}
		double s = local.TimeOfDay.TotalSeconds;
		return (2 * Math.PI * (s / 43200 - .48 * Remaining(.17f, 1.58f)),
			2 * Math.PI * (s / 3600 - 1.12 * Remaining(.24f, 2.28f)),
			2 * Math.PI * (s / 60 - .86 * Remaining(1.48f, 1.85f)));
	}

	private static void DrawClockMarks(Graphics g, ExpressiveTheme t, float cy, float size,
		float time, float dial, double minute)
	{
		using var marker = new Pen(t.OnAccent) { StartCap = LineCap.Round, EndCap = LineCap.Round };
		float winding = Smooth((time - ClockStart - .2f) / .35f) * Smooth((ClockStart + 2.55f - time) / .55f);
		for (int i = 0; i < 12; i++)
		{
			float appear = Smooth((time - ClockStart - .055f * i) / .32f);
			float leave = Smooth((ClockEnd + .1f - .04f * (11 - i) - time) / .25f);
			float scale = dial * appear * leave;
			if (scale < .01f) continue;
			double theta = i * Math.PI / 6;
			float pulse = winding * Unit((float)(Math.Cos(theta - minute) - .80) * 5);
			float dx = (float)Math.Sin(theta), dy = -(float)Math.Cos(theta);
			bool major = i % 3 == 0;
			float outer = size * (.32f + .11f * scale + .018f * pulse);
			float inner = outer - (major ? 11 : 2) * scale - 7 * pulse;
			marker.Width = (major ? 9 : 6) * scale;
			marker.Color = Color.FromArgb((int)(255 * scale * ((major ? .85f : .52f) + .15f * pulse)), t.OnAccent);
			g.DrawLine(marker, W/2 + dx * inner, cy + dy * inner, W/2 + dx * outer, cy + dy * outer);
		}
	}

	private static void DrawSecondHand(Graphics g, ExpressiveTheme t, Color face, float cy, float size,
		float time, float dial, double angle, int millisecond)
	{
		float shown = Smooth((time - ClockStart - 1.36f) / .4f) * Smooth((ClockEnd - time) / .44f);
		float dx = (float)Math.Sin(angle), dy = -(float)Math.Cos(angle);
		float reach = size * .362f * shown;
		if (shown > 0)
		{
			Color ink = ExpressiveTheme.Blend(t.OnAccent, face, .3f);
			using var needle = new Pen(ink, 3.5f * shown) { StartCap = LineCap.Round, EndCap = LineCap.Round };
			g.DrawLine(needle, W/2 - dx * reach * .2f, cy - dy * reach * .2f,
				W/2 + dx * reach, cy + dy * reach);
			float tip = 5 * shown;
			using var bead = new SolidBrush(ink);
			g.FillEllipse(bead, W/2 + dx * reach - tip, cy + dy * reach - tip, 2 * tip, 2 * tip);
		}
		float pulse = (float)Math.Sin(Math.PI * Unit(millisecond / 410f));
		float hub = (11 + 2.5f * pulse * shown) * dial;
		using var rim = new SolidBrush(t.OnAccent);
		using var pin = new SolidBrush(face);
		g.FillEllipse(rim, W/2 - hub, cy - hub, 2 * hub, 2 * hub);
		g.FillEllipse(pin, W/2 - hub * .44f, cy - hub * .44f, hub * .88f, hub * .88f);
	}

	private readonly PointF[] introCurve = new PointF[MaterialPaint.RosettePoints];

	private Graphics BeginWatch(Bitmap bitmap, ExpressiveTheme theme)
	{
		Graphics g = Graphics.FromImage(bitmap);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
		g.Clear(Color.Transparent);
		// The island owns its surface, including every frame of the wrist morph.
		// An ARGB black fill is opaque in SteamVR. Only pixels outside it are clear.
		using GraphicsPath bezel = Panel.RoundPath(WatchBounds, WatchRadius);
		using (var bg = new SolidBrush(Capsule ? Color.Black : theme.Background)) g.FillPath(bg, bezel);
		if (!Capsule)
			using (var edge = new Pen(theme.OutlineVariant, 2)) g.DrawPath(edge, bezel);
		g.SetClip(bezel);
		return g;
	}
}
