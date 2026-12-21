using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace MixMic;

internal sealed partial class WristView
{
	private const double IntroSeconds = 10;
	private const double WakeSeconds = .5;
	private int gameSeen;
	private long introStart = -1, wakeStart = -1;
	private MotionSpring wake, bloom, wordmark, clockIn, clockOut, reveal;
	private MotionSpring micState, sendState, albumEntry, sourceChoice, volumeThumb, hoverMotion;
	private string hoverId = "";
	public bool Starting => introStart >= 0;
	internal bool Waking => wakeStart >= 0;
	private float WakeScale => .94f + .06f * wake.Value;
	private float WakeX(float x) => (x - W * .5f * (1 - WakeScale)) / WakeScale;

	// Called only for a confirmed, visible wrist. A tracking hiccup or an
	// overlay recreation does not start the long sequence again.
	internal void OnVisible(int game, bool rising, long tick, bool reduced)
	{
		if (game == 0) gameSeen = 0;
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
			Entry(ref clockIn, tick + Stopwatch.Frequency * 31 / 10, MotionTokens.WearSpatialSlow);
			Entry(ref clockOut, tick + Stopwatch.Frequency * 66 / 10, MotionTokens.WearSpatialDefault);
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
		if (instant || screen != Screen.Player) albumEntry.Snap(1);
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
		float size = (64 + 173 * bloom.Value) * (1 - .42f * exit);
		float beat = (float)Math.Sin(time * Math.PI * .83);
		float dial = Unit(clockIn.Value - clockOut.Value);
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
		if (dial > 0)
		{
			using var marker = new SolidBrush(Color.FromArgb((int)(opacity * dial * .72f), t.OnAccent));
			for (int i = 0; i < 12; i++)
			{
				double theta = i * Math.PI / 6;
				float d = i % 3 == 0 ? 10 : 5;
				float radius = size * (.30f + .12f * dial);
				g.FillEllipse(marker, W/2 + radius * (float)Math.Sin(theta) - d/2,
					cy - radius * (float)Math.Cos(theta) - d/2, d, d);
			}
		}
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
			double turn = i < 0 ? (local.Hour % 12 + local.Minute / 60.0) / 12 : local.Minute / 60.0;
			double angle = (turn > .5 ? turn - 1 : turn) * 2 * Math.PI * dial;
			float reach = hand ? dial * size * (i < 0 ? .21f : .32f) : 0;
			stroke.Width = width * (hand ? 1 : 1 - dial);
			g.DrawLine(stroke, x, cy + length, x + reach * (float)Math.Sin(angle), cy - length - reach * (float)Math.Cos(angle));
		}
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
		var caption = new RectangleF(0, 517 - 24 * wordmark.Value, W, 39);
		Label(g, "VRChat", 21, 2, Color.FromArgb((int)(title * opacity * (1 - dial)), t.Alternate), caption, Center);
		if (dial > 0) Label(g, local.ToString("HH:mm"), 23, 2, Color.FromArgb((int)(dial * opacity), t.Alternate), caption, Center);
	}

	private readonly PointF[] introCurve = new PointF[MaterialPaint.RosettePoints];

	private static Graphics BeginWatch(Bitmap bitmap, ExpressiveTheme theme)
	{
		Graphics g = Graphics.FromImage(bitmap);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
		g.Clear(Color.Transparent);
		using GraphicsPath bezel = Panel.RoundPath(new RectangleF(1, 1, W - 2, H - 2), 73);
		using (var bg = new SolidBrush(theme.Background)) g.FillPath(bg, bezel);
		using (var edge = new Pen(theme.OutlineVariant, 2)) g.DrawPath(edge, bezel);
		g.SetClip(bezel);
		return g;
	}
}
