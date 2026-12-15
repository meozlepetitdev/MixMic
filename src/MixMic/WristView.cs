using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Text;

namespace MixMic;

internal class WristView : IDisposable
{
	public const int W = 600;

	public const int H = 600;

	public const float WidthMeters = 0.12f;

	public const float HeightMeters = 0.12f;

	private const int MeterRefreshMilliseconds = 100;

	public static readonly string[] Ids = new string[5] { "prev", "play", "next", "volume-down", "volume-up" };

	private static readonly Rectangle SendButton = new Rectangle(374, 18, 202, 44);

	private readonly Engine engine;

	private readonly Media media;

	public Lyrics Lyrics;

	public readonly Bitmap Image = new Bitmap(W, H, PixelFormat.Format32bppArgb);

	public string Hover = "";

	public string Pressed = "";

	private string drawn = "";

	private string drawnContent = "";

	private DateTime lastDrawnAt;

	private static readonly StringFormat Near = Fmt(StringAlignment.Near);

	private static readonly StringFormat Center = Fmt(StringAlignment.Center);

	private static readonly StringFormat Far = Fmt(StringAlignment.Far);

	private LyricsSet Shown
	{
		get
		{
			Lyrics lyrics = Lyrics;
			if (lyrics != null && Settings.Lyrics)
			{
				return lyrics.Current;
			}
			return null;
		}
	}

	public WristView(Engine e, Media m)
	{
		engine = e;
		media = m;
	}

	public void Dispose()
	{
		Image.Dispose();
	}

	public static Rectangle Button(int i)
	{
		if (i < 0 || i >= Ids.Length)
		{
			return Rectangle.Empty;
		}
		int x = i < 3 ? 24 + i * 192 : 120 + (i - 3) * 192;
		int y = i < 3 ? 420 : 496;
		return new Rectangle(x, y, 168, 64);
	}

	public static string At(PointF p)
	{
		Rectangle sendButton = SendButton;
		sendButton.Inflate(8, 8);
		if (sendButton.Contains((int)Math.Floor(p.X), (int)Math.Floor(p.Y)))
		{
			return "send";
		}
		for (int i = 0; i < Ids.Length; i++)
		{
			Rectangle rectangle = Button(i);
			rectangle.Inflate(7, 8);
			if (rectangle.Contains((int)Math.Floor(p.X), (int)Math.Floor(p.Y)))
			{
				return Ids[i];
			}
		}
		return "";
	}

	public void Click(string id)
	{
		bool flag = media.Now != null;
		switch (id)
		{
		case "send":
			engine.Enabled = !engine.Enabled;
			engine.Dirty = true;
			Settings.Save(engine);
			break;
		case "prev":
			if (flag)
			{
				media.Previous();
			}
			else
			{
				AppProcess.Command(engine.ProcessName, 12);
			}
			break;
		case "play":
			if (flag)
			{
				media.Toggle();
			}
			else
			{
				AppProcess.Command(engine.ProcessName, 14);
			}
			break;
		case "next":
			if (flag)
			{
				media.Next();
			}
			else
			{
				AppProcess.Command(engine.ProcessName, 11);
			}
			break;
		case "volume-down":
			engine.Volume = Math.Max(0f, engine.Volume - 0.05f);
			Settings.Save(engine);
			break;
		case "volume-up":
			engine.Volume = Math.Min(1f, engine.Volume + 0.05f);
			Settings.Save(engine);
			break;
		}
	}

	private string Signature(bool includeMeters)
	{
		NowPlaying now = media.Now;
		LyricsSet shown = Shown;
		Bitmap cover = media.Cover;
		StringBuilder stringBuilder = new StringBuilder();
		if (now != null)
		{
			stringBuilder.Append(now.Title).Append('|').Append(now.Artist)
				.Append(now.Playing)
				.Append((int)now.Current)
				.Append('|')
				.Append((int)now.Duration);
		}
		stringBuilder.Append('|').Append((cover != null && now != null) ? cover.GetHashCode() : 0).Append(Settings.Lyrics)
			.Append(engine.Enabled)
			.Append(engine.MicFound)
			.Append(engine.VoiceMuted)
			.Append(engine.SourceFound)
			.Append(engine.SourceIsCable)
			.Append(engine.SourceApp)
			.Append(engine.Error)
			.Append((int)Math.Round(engine.Volume * 100f))
			.Append((int)Math.Round(engine.VoiceVolume * 100f));
		if (includeMeters)
		{
			stringBuilder.Append((int)Math.Round(engine.Peak * 12f))
				.Append((int)Math.Round(engine.VoicePeak * 12f));
		}
		stringBuilder
			.Append(Hover)
			.Append('|')
			.Append(Pressed);
		if (shown != null)
		{
			stringBuilder.Append('|').Append(shown.Key).Append(shown.State)
				.Append((now != null) ? CurrentLine(shown, now) : 0);
		}
		return stringBuilder.ToString();
	}

	private static int CurrentLine(LyricsSet s, NowPlaying n)
	{
		if (s.Lines == null || s.Lines.Length == 0)
		{
			return -1;
		}
		if (s.State != 1)
		{
			if (s.State != 2)
			{
				return -1;
			}
			return (int)Math.Round(s.Scroll(n.Current, n.Duration));
		}
		return s.LineAt(n.Current);
	}

	public bool Render()
	{
		string content = Signature(includeMeters: false);
		DateTime now = DateTime.UtcNow;
		if (content == drawnContent && (now - lastDrawnAt).TotalMilliseconds < MeterRefreshMilliseconds)
		{
			return false;
		}
		string text = Signature(includeMeters: true);
		if (text == drawn)
		{
			return false;
		}
		drawn = text;
		drawnContent = content;
		lastDrawnAt = now;
		using (Graphics g = Graphics.FromImage(Image))
		{
			Draw(g);
		}
		return true;
	}

	private static StringFormat Fmt(StringAlignment a)
	{
		StringFormat stringFormat = new StringFormat(StringFormat.GenericTypographic);
		stringFormat.FormatFlags |= StringFormatFlags.NoWrap;
		stringFormat.Alignment = a;
		stringFormat.LineAlignment = StringAlignment.Center;
		stringFormat.Trimming = StringTrimming.EllipsisCharacter;
		return stringFormat;
	}

	private static void Text(Graphics g, string s, int px, int face, Color c, RectangleF r, StringFormat f)
	{
		if (string.IsNullOrEmpty(s))
		{
			return;
		}
		Font font = Panel.GetFont(px, face);
		float width = g.MeasureString(s, font, PointF.Empty, f).Width;
		int num = px - 1;
		while (width > r.Width && num >= px * 4 / 5)
		{
			font = Panel.GetFont(num, face);
			width = g.MeasureString(s, font, PointF.Empty, f).Width;
			num--;
		}
		using SolidBrush brush = new SolidBrush(c);
		g.DrawString(s, font, brush, r, f);
	}

	private static void Fill(Graphics g, RectangleF r, float rad, Color c)
	{
		using GraphicsPath path = Panel.RoundPath(r, rad);
		using SolidBrush brush = new SolidBrush(c);
		g.FillPath(brush, path);
	}

	private static string Percent(float value)
	{
		return ((int)Math.Round(Math.Max(0f, Math.Min(1f, value)) * 100f)).ToString() + "%";
	}

	private string SendLabel()
	{
		if (!engine.MicFound)
		{
			return L.T("MICRO ABSENT", "MIC MISSING");
		}
		if (engine.Enabled && !engine.SourceFound)
		{
			return L.T("SOURCE ABSENTE", "SOURCE MISSING");
		}
		return engine.Enabled ? L.T("ENVOI ON", "SEND ON") : L.T("ENVOI OFF", "SEND OFF");
	}

	private Color SendColor()
	{
		if (!engine.MicFound || (engine.Enabled && !engine.SourceFound))
		{
			return Panel.Mix(Panel.Warn, Panel.Page, 0.38f);
		}
		return engine.Enabled ? Panel.Mix(Panel.Green, Panel.BlueA, 0.25f) : Panel.Button;
	}

	private string SourceCaption()
	{
		string text = engine.SourceIsCable ? "VB-Cable" : engine.SourceApp;
		if (string.IsNullOrWhiteSpace(text))
		{
			text = L.T("Aucune source sélectionnée", "No source selected");
		}
		if (engine.Enabled && !engine.SourceFound)
		{
			text += L.T(" · appli absente", " · app not running");
		}
		return text;
	}

	private void Draw(Graphics g)
	{
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.TextRenderingHint = TextRenderingHint.AntiAlias;
		g.PixelOffsetMode = PixelOffsetMode.HighQuality;
		g.Clear(Color.Transparent);
		RectangleF frame = new RectangleF(0f, 0f, W, H);
		Fill(g, frame, 42f, Color.FromArgb(248, Panel.Page));
		using (GraphicsPath path = Panel.RoundPath(new RectangleF(1f, 1f, W - 2f, H - 2f), 42f))
		using (Pen pen = new Pen(Color.FromArgb(48, Panel.Text), 1f))
		{
			g.DrawPath(pen, path);
		}

		Fill(g, new RectangleF(24f, 18f, 42f, 44f), 18f, Panel.Sub);
		Panel.Glyph(g, "music", 45f, 40f, 23f, Panel.BlueA);
		Text(g, "MIXMIC", 18, 2, Panel.Text, new RectangleF(78f, 18f, 154f, 26f), Near);
		Text(g, L.T("LECTEUR AU POIGNET", "WRIST PLAYER"), 12, 1, Panel.Dim, new RectangleF(78f, 40f, 230f, 20f), Near);
		DrawSendButton(g);

		NowPlaying now = media.Now;
		Bitmap cover = media.Cover;
		LyricsSet shown = Shown;
		Fill(g, new RectangleF(20f, 76f, 560f, 144f), 24f, Panel.Sub);
		Rectangle coverRect = new Rectangle(32, 90, 116, 116);
		if (cover != null && now != null)
		{
			g.DrawImage(cover, coverRect);
		}
		else
		{
			Fill(g, coverRect, 18f, Panel.Button);
			Panel.Glyph(g, "music", coverRect.X + coverRect.Width / 2, coverRect.Y + coverRect.Height / 2, 48f, Panel.BlueA);
		}
		string title = (now != null && !string.IsNullOrWhiteSpace(now.Title)) ? now.Title : L.T("Rien en lecture", "Nothing playing");
		string artist = (now != null) ? now.Artist : "";
		Text(g, title, 26, 2, Color.White, new RectangleF(164f, 91f, 392f, 38f), Near);
		Text(g, artist, 19, 1, Panel.Dim, new RectangleF(164f, 129f, 392f, 28f), Near);
		Text(g, SourceCaption(), 15, 1, engine.Enabled && !engine.SourceFound ? Panel.Warn : Panel.BlueA, new RectangleF(164f, 164f, 392f, 25f), Near);

		float progress = 0f;
		double current = 0.0;
		if (now != null && now.Duration > 0.0)
		{
			current = now.Current;
			progress = (float)Math.Max(0.0, Math.Min(1.0, current / now.Duration));
		}
		Fill(g, new RectangleF(32f, 234f, 536f, 8f), 4f, Panel.Track);
		if (progress > 0f)
		{
			RectangleF fill = new RectangleF(32f, 234f, Math.Max(8f, 536f * progress), 8f);
			using LinearGradientBrush brush = new LinearGradientBrush(fill, Panel.BlueB, Panel.BlueA, 0f);
			using GraphicsPath path = Panel.RoundPath(fill, 4f);
			g.FillPath(brush, path);
		}
		Text(g, now != null ? Panel.Time(current) : "--:--", 14, 1, Panel.Dim, new RectangleF(32f, 244f, 110f, 22f), Near);
		Text(g, now != null && now.Duration > 0.0 ? Panel.Time(now.Duration) : (now != null && now.Playing ? L.T("EN DIRECT", "LIVE") : "--:--"), 14, 1, Panel.Dim, new RectangleF(458f, 244f, 110f, 22f), Far);

		string micStatus;
		if (!engine.MicFound)
		{
			micStatus = L.T("ABSENT", "MISSING");
		}
		else if (engine.VoiceMuted)
		{
			micStatus = L.T("COUPÉ", "MUTED");
		}
		else
		{
			micStatus = L.T("PRÊT", "READY") + " · " + Percent(engine.VoiceVolume);
		}
		string musicStatus = Percent(engine.Volume) + " · " + (engine.Enabled ? L.T("ENVOI ON", "SENDING") : L.T("ENVOI OFF", "SEND OFF"));
		DrawMeterCard(g, new RectangleF(20f, 274f, 272f, 74f), L.T("MICRO", "MICROPHONE"), micStatus,
			engine.MicFound && !engine.VoiceMuted ? engine.VoicePeak : 0f, engine.VoiceMuted ? Panel.Warn : Panel.Green);
		DrawMeterCard(g, new RectangleF(308f, 274f, 272f, 74f), L.T("MUSIQUE", "MUSIC"), musicStatus,
			engine.Volume, Panel.BlueA);

		DrawLyrics(g, now, shown);
		for (int i = 0; i < Ids.Length; i++)
		{
			DrawButton(g, i, now?.Playing ?? false);
		}
	}

	private void DrawSendButton(Graphics g)
	{
		RectangleF r = SendButton;
		Color color = SendColor();
		if (Hover == "send")
		{
			color = Panel.Mix(color, Panel.Hot, 0.35f);
		}
		if (Pressed == "send")
		{
			color = Panel.Mix(color, Color.White, 0.25f);
		}
		Fill(g, r, 22f, color);
		Text(g, SendLabel(), 15, 2, Color.White, new RectangleF(r.X + 8f, r.Y, r.Width - 16f, r.Height), Center);
	}

	private static void DrawMeterCard(Graphics g, RectangleF r, string label, string value, float level, Color color)
	{
		Fill(g, r, 18f, Panel.Sub);
		Text(g, label, 13, 2, Panel.Dim, new RectangleF(r.X + 14f, r.Y + 7f, r.Width - 28f, 18f), Near);
		Text(g, value, 15, 1, Panel.Text, new RectangleF(r.X + 14f, r.Y + 26f, r.Width - 28f, 20f), Near);
		RectangleF bar = new RectangleF(r.X + 14f, r.Y + 55f, r.Width - 28f, 7f);
		Fill(g, bar, 4f, Panel.Track);
		float amount = Math.Max(0f, Math.Min(1f, level));
		if (amount > 0.01f)
		{
			Fill(g, new RectangleF(bar.X, bar.Y, Math.Max(5f, bar.Width * amount), bar.Height), 4f, color);
		}
	}

	private void DrawLyrics(Graphics g, NowPlaying now, LyricsSet shown)
	{
		RectangleF box = new RectangleF(20f, 360f, 560f, 56f);
		Fill(g, box, 17f, Panel.Sub);
		RectangleF currentLine = new RectangleF(38f, 364f, 524f, 26f);
		RectangleF nextLine = new RectangleF(38f, 389f, 524f, 22f);
		if (!Settings.Lyrics)
		{
			Text(g, L.T("Active les paroles dans MixMic", "Turn on lyrics in MixMic"), 17, 1, Panel.Dim, box, Center);
			return;
		}
		if (now == null)
		{
			Text(g, L.T("Les paroles apparaîtront avec le morceau", "Lyrics appear when a song is playing"), 16, 1, Panel.Dim, box, Center);
			return;
		}
		if (shown == null || shown.State == 0)
		{
			Text(g, L.T("Recherche des paroles…", "Looking up lyrics…"), 17, 1, Panel.Dim, box, Center);
			return;
		}
		if (shown.State == 4)
		{
			Text(g, L.T("Pas de paroles pour ce morceau", "No lyrics for this song"), 17, 1, Panel.Dim, box, Center);
			return;
		}
		if (shown.State == 3)
		{
			Text(g, L.T("♪  Instrumental", "♪  Instrumental"), 19, 1, Panel.Dim, box, Center);
			return;
		}
		if (shown.State == 5)
		{
			Text(g, L.T("Paroles indisponibles", "Lyrics unavailable"), 17, 1, Panel.Dim, box, Center);
			return;
		}
		int index = CurrentLine(shown, now);
		string current = "♪";
		string next = "";
		if (index >= 0 && index < shown.Lines.Length)
		{
			current = string.IsNullOrWhiteSpace(shown.Lines[index].Text) ? "♪" : shown.Lines[index].Text;
		}
		if (index + 1 >= 0 && index + 1 < shown.Lines.Length)
		{
			next = string.IsNullOrWhiteSpace(shown.Lines[index + 1].Text) ? "♪" : shown.Lines[index + 1].Text;
		}
		Text(g, current, 19, 2, Color.White, currentLine, Center);
		Text(g, next, 15, 1, Panel.Dim, nextLine, Center);
	}

	private void DrawButton(Graphics g, int i, bool playing)
	{
		Rectangle rectangle = Button(i);
		string id = Ids[i];
		bool hovered = Hover == id;
		bool pressed = Pressed == id;
		Color color = Panel.Mix(Panel.Button, Panel.Hot, hovered ? 1f : 0f);
		if (pressed)
		{
			color = Panel.Mix(color, Color.White, 0.35f);
		}
		Fill(g, rectangle, 18f, color);
		string glyph = "music";
		string label = "";
		switch (id)
		{
		case "prev":
			glyph = "prev";
			label = L.T("PRÉC.", "PREV");
			break;
		case "play":
			glyph = playing ? "pause" : "play";
			label = playing ? L.T("PAUSE", "PAUSE") : L.T("LECTURE", "PLAY");
			break;
		case "next":
			glyph = "next";
			label = L.T("SUIV.", "NEXT");
			break;
		case "volume-down":
			glyph = "down";
			label = L.T("VOLUME −", "VOLUME −");
			break;
		case "volume-up":
			glyph = "up";
			label = L.T("VOLUME +", "VOLUME +");
			break;
		}
		Panel.Glyph(g, glyph, rectangle.X + rectangle.Width / 2f, rectangle.Y + 23f, 25f, Color.White);
		Text(g, label, 13, 1, Color.White, new RectangleF(rectangle.X + 4f, rectangle.Y + 40f, rectangle.Width - 8f, 19f), Center);
	}
}
