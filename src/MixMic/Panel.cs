using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace MixMic;

internal class Panel : IDisposable
{
	private class Zone
	{
		public Rectangle R;

		public string Id;

		public Action Click;

		public Action<float> Slide;

		public Action Done;

		public float Lo;

		public float Hi;

		public string Group;

		public bool Vertical;
	}

	private class LiveArea
	{
		public Rectangle R;

		public Func<int> Hash;

		public int Last;
	}

	private struct Header
	{
		public int Size;

		public int Width;

		public int Height;

		public short Planes;

		public short Bits;

		public int Compression;

		public int ImageSize;

		public int XPpm;

		public int YPpm;

		public int Used;

		public int Important;
	}

	public const int W = 1280;

	public const int H = 720;

	private const int Side = 286;

	private const int X0 = 355;

	private const int X1 = 1211;

	private const int CW = 856;

	private const int Ctl = 344;

	private const int PerPage = 3;

	internal const int Lite = 0;

	internal const int Norm = 1;

	internal const int Semi = 2;

	internal const int Title = 3;

	public const int LyricsTab = 8;

	public const int SettingsTab = 7;

	public const int AboutTab = 9;

	public const int VoiceTab = 10;

	private const int MY = 56;

	private const int EqTop = 284;

	private const int EqBottom = 524;

	private const int EqLeft = 419;

	private const int EqRight = 1191;

	internal static Color Page => ExpressiveTheme.Current.Background;
	internal static Color SideBg => ExpressiveTheme.Current.Surface;
	internal static Color Button => ExpressiveTheme.Current.Container;
	internal static Color Hot => ExpressiveTheme.Current.Hover;
	internal static Color Text => ExpressiveTheme.Current.Text;
	internal static Color White => Color.White;
	internal static Color Dim => ExpressiveTheme.Current.Muted;
	internal static Color SideText => ExpressiveTheme.Current.Muted;
	internal static Color Accent => ExpressiveTheme.Current.Accent;
	internal static Color AccentDark => Mix(ExpressiveTheme.Current.Container, ExpressiveTheme.Current.Accent, 0.35f);
	internal static Color Green => ExpressiveTheme.Current.Accent;
	internal static Color Warn => ExpressiveTheme.Current.Warning;
	internal static Color Group => ExpressiveTheme.Current.Surface;
	internal static Color GroupHot => ExpressiveTheme.Current.Hover;
	internal static Color Thumb => ExpressiveTheme.Current.Container;
	internal static Color ThumbHot => ExpressiveTheme.Current.Hover;
	internal static Color Sub => ExpressiveTheme.Current.Surface;
	internal static Color Rule => ExpressiveTheme.Current.Outline;
	internal static Color Track => ExpressiveTheme.Current.Hover;

	private readonly Engine engine;

	private readonly Vr vr;

	private readonly Media media;

	private readonly Perf perf;

	private readonly Dictionary<string, (float From, float To, long At)> anim = new Dictionary<string, (float, float, long)>();

	private readonly List<Rectangle> dirty = new List<Rectangle>();

	private readonly List<Rectangle> next = new List<Rectangle>();

	private readonly List<LiveArea> live = new List<LiveArea>();

	private List<Zone> zones = new List<Zone>();

	private List<Zone> building = new List<Zone>();

	private Zone active;

	private string hover = "";

	private string hoverGroup = "";

	private string signature = "";

	private int tab;

	private int page;

	private float seek = -1f;

	private float scale;

	private Rectangle clip;

	private Graphics g;

	public bool Auto;

	public bool NoiseSuppression;

	public bool RoundCorners;

	public bool OutputBluetooth;

	public bool StartWithWindows;

	public Action<bool> SetStartup;

	private int srcPage;

	public string OutputName = "";

	public int CableBuffer;

	private static readonly Rectangle Full = new Rectangle(0, 0, 1280, 720);

	private IntPtr dc;

	private IntPtr dib;

	private IntPtr oldDib;

	private readonly SolidBrush fillBrush = new SolidBrush(Color.Black);

	private readonly Pen pen = new Pen(Color.Black);

	private readonly GraphicsPath path = new GraphicsPath();

	private static readonly Dictionary<int, Font> fonts = new Dictionary<int, Font>();

	private static string[] faces;

	private static string facesLang;

	private readonly StringFormat near = Format(StringAlignment.Near);

	private readonly StringFormat center = Format(StringAlignment.Center);

	private readonly StringFormat far = Format(StringAlignment.Far);

	public static bool TrackOverflow;

	public static readonly List<string> Overflow = new List<string>();

	private static readonly int[][] Groups = new int[5][]
	{
		new int[2] { 0, 1 },
		new int[1] { 8 },
		new int[1] { 2 },
		new int[2] { 4, 5 },
		new int[3] { 7, 6, 9 }
	};

	public Lyrics Lyrics;

	private static readonly Rectangle LyricsBox = new Rectangle(355, 96, 856, 384);

	private LyricsSet plainLyrics;

	private int plainOffset;

	private static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);

	public Updater Updater;

	public Action<string> SetLanguage;

	public Action<int> CalibrateWrist;

	private bool langPicker;

	private bool appearance;

	private bool wristSettings;

	private bool leftPlacement = true;

	public bool AskStartup;

	public Bitmap Image { get; private set; }

	public int Tab
	{
		get
		{
			return tab;
		}
		set
		{
			SetTab(value);
		}
	}

	public bool Busy
	{
		get
		{
			if (next.Count <= 0)
			{
				return active != null;
			}
			return true;
		}
	}

	private static string[] Faces
	{
		get
		{
			string code = L.Code;
			if (facesLang == code)
			{
				return faces;
			}
			lock (fonts)
			{
				fonts.Clear();
				facesLang = code;
			}
			return code switch
			{
				"ja" => faces = new string[4]
				{
					Pick("Yu Gothic UI Semilight", "Meiryo UI"),
					Pick("Yu Gothic UI", "Meiryo UI"),
					Pick("Yu Gothic UI Semibold", "Meiryo UI"),
					Pick("Yu Gothic UI Semilight", "Meiryo UI")
				}, 
				"ko" => faces = new string[4]
				{
					Pick("Malgun Gothic Semilight", "Malgun Gothic"),
					"Malgun Gothic",
					"Malgun Gothic",
					Pick("Malgun Gothic Semilight", "Malgun Gothic")
				}, 
				"zh" => faces = new string[4]
				{
					Pick("Microsoft YaHei UI Light", "Microsoft YaHei UI"),
					"Microsoft YaHei UI",
					"Microsoft YaHei UI",
					Pick("Microsoft YaHei UI Light", "Microsoft YaHei UI")
				}, 
				_ => faces = new string[4]
				{
					Pick("Segoe UI Variable Text Light", "Segoe UI Semilight"),
					Pick("Segoe UI Variable Text", "Segoe UI"),
					Pick("Segoe UI Variable Text Semibold", "Segoe UI Semibold"),
					Pick("Segoe UI Variable Display", "Segoe UI Semibold")
				}, 
			};
		}
	}

	private static float EqCol => 77.2f;

	private LyricsSet ShownLyrics
	{
		get
		{
			LyricsSet lyrics = Settings.Lyrics ? Lyrics?.Current : null;
			return lyrics != null && lyrics.Matches(media.Now) ? lyrics : null;
		}
	}

	private bool CanDenoise
	{
		get
		{
			if (!(engine.MicId != ""))
			{
				return engine.UseCable;
			}
			return true;
		}
	}

	public event Action Hovered;

	[DllImport("gdi32.dll")]
	private static extern IntPtr CreateDIBSection(IntPtr dc, ref Header h, int usage, out IntPtr bits, IntPtr section, int offset);

	[DllImport("gdi32.dll")]
	private static extern IntPtr CreateCompatibleDC(IntPtr dc);

	[DllImport("gdi32.dll")]
	private static extern IntPtr SelectObject(IntPtr dc, IntPtr o);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteObject(IntPtr o);

	[DllImport("gdi32.dll")]
	private static extern bool DeleteDC(IntPtr dc);

	[DllImport("gdi32.dll")]
	private static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int op);

	[DllImport("gdi32.dll")]
	private static extern bool StretchBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int sw, int sh, int op);

	[DllImport("gdi32.dll")]
	private static extern int SetStretchBltMode(IntPtr d, int mode);

	public Panel(Engine e, Vr v, Media m, Perf p)
	{
		engine = e;
		vr = v;
		media = m;
		perf = p;
		SetScale(1f);
		SetTab(0);
	}

	public void SetScale(float s)
	{
		if (s != scale)
		{
			Dispose();
			scale = s;
			Header h = new Header
			{
				Size = 40,
				Width = (int)(1280f * s),
				Height = -(int)(720f * s),
				Planes = 1,
				Bits = 32
			};
			dc = CreateCompatibleDC(IntPtr.Zero);
			dib = CreateDIBSection(dc, ref h, 0, out var bits, IntPtr.Zero, 0);
			if (dib == IntPtr.Zero)
			{
				throw new OutOfMemoryException("Image du panneau");
			}
			oldDib = SelectObject(dc, dib);
			Image = new Bitmap(h.Width, -h.Height, h.Width * 4, PixelFormat.Format32bppArgb, bits);
			Redraw();
		}
	}

	public void Dispose()
	{
		if (Image != null)
		{
			Image.Dispose();
			Image = null;
			SelectObject(dc, oldDib);
			DeleteObject(dib);
			DeleteDC(dc);
		}
	}

	public Rectangle Pixels(Rectangle r)
	{
		return Rectangle.Intersect(Rectangle.FromLTRB((int)((float)r.Left * scale), (int)((float)r.Top * scale), (int)Math.Ceiling((float)r.Right * scale), (int)Math.Ceiling((float)r.Bottom * scale)), new Rectangle(0, 0, Image.Width, Image.Height));
	}

	public void Paint(IntPtr target, Rectangle r, Size client)
	{
		if (client.Width == Image.Width)
		{
			BitBlt(target, r.X, r.Y, r.Width, r.Height, dc, r.X, r.Y, 13369376);
			return;
		}
		SetStretchBltMode(target, 4);
		StretchBlt(target, 0, 0, client.Width, client.Height, dc, 0, 0, Image.Width, Image.Height, 13369376);
	}

	internal static Color Hex(string h)
	{
		return Color.FromArgb(Convert.ToInt32("ff" + h, 16));
	}

	public void Pointer(Point p, bool down)
	{
		Zone zone = active ?? zones.Find((Zone q) => q.R.Contains(p));
		SetHover(zone);
		if (down && zone != null)
		{
			if (zone.Slide != null)
			{
				active = zone;
			}
			else
			{
				zone.Click();
				engine.Dirty = true;
				Settings.Save(engine);
				Draw(Rectangle.Empty);
			}
		}
		if (active != null)
		{
			active.Slide(Math.Max(0f, Math.Min(1f, active.Vertical ? ((active.Hi - (float)p.Y) / (active.Hi - active.Lo)) : (((float)p.X - active.Lo) / (active.Hi - active.Lo)))));
			if (wristSettings) Redraw();
		}
	}

	private void SetHover(Zone z)
	{
		string text = ((z == null) ? "" : z.Id);
		if (text == hover)
		{
			return;
		}
		Zone zone = zones.Find((Zone q) => q.Id == hover);
		hover = text;
		if (zone != null)
		{
			Touch(zone.R);
		}
		string text2 = ((z == null) ? "" : (z.Group ?? z.Id));
		if (z != null)
		{
			Touch(z.R);
		}
		if (text2 != hoverGroup)
		{
			hoverGroup = text2;
			if (z != null && Hovered != null)
			{
				Hovered();
			}
		}
	}

	public void Up()
	{
		if (active != null)
		{
			if (active.Done != null)
			{
				active.Done();
			}
			Touch(active.R);
			active = null;
			engine.Dirty = true;
			Settings.Save(engine);
		}
	}

	public void Leave()
	{
		SetHover(null);
		Up();
	}

	private void Touch(Rectangle r)
	{
		r.Inflate(8, 8);
		dirty.Add(Rectangle.Intersect(r, Full));
	}

	public void Redraw()
	{
		dirty.Clear();
		dirty.Add(Full);
	}

	private void Watch(Rectangle r, Func<int> hash)
	{
		LiveArea liveArea = new LiveArea();
		liveArea.R = r;
		liveArea.Hash = hash;
		live.Add(liveArea);
	}

	private void SetTab(int t)
	{
		tab = t;
		langPicker = false;
		appearance = false;
		wristSettings = false;
		live.Clear();
		Redraw();
		switch (t)
		{
		case 0:
			Watch(new Rectangle(863, 457, 352, 62), () => Steps(engine.Enabled ? (engine.Peak * engine.Volume) : 0f) + 100 * (int)(engine.Volume * 400f));
			Watch(new Rectangle(863, 575, 352, 62), () => (int)(engine.DuckAmount * 400f));
			Watch(new Rectangle(509, 221, 713, 62), () =>
			{
				NowPlaying now = media.Now;
				return (now != null) ? ((int)now.Current * 31 + (int)(seek * 2000f)) : (-1);
			});
			break;
		case 1:
			Watch(new Rectangle(1041, 144, 170, 336), () => Steps(engine.Peak) / 4);
			break;
		case 2:
			Watch(new Rectangle(355, 232, 856, 372), EqHash);
			break;
		case 4:
			Watch(new Rectangle(1011, 140, 200, 174), () => Steps(engine.VoicePeak) / 4);
			Watch(new Rectangle(863, 329, 352, 62), () => Steps(engine.VoicePeak) + 100 * (int)(engine.VoiceVolume * 400f));
			break;
		case 5:
			Watch(new Rectangle(355, 96, 856, 390), () => (int)engine.OutputPeriodMs * 1000 + (int)engine.VoiceDelayMs);
			break;
		case 6:
			Watch(new Rectangle(355, 100, 856, 600), () => perf.Version);
			break;
		case 8:
			Watch(LyricsBox, LyricsHash);
			break;
		}
		foreach (LiveArea item in live)
		{
			item.Last = item.Hash();
		}
	}

	private string Status(out Color c)
	{
		c = Warn;
		if (!engine.MicFound)
		{
			if (!engine.UseCable)
			{
				return L.T("Steam Streaming Microphone introuvable : utilisez VB-Cable", "Steam Streaming Microphone not found: use VB-Cable");
			}
			return L.T("Câble virtuel introuvable", "Virtual cable not found");
		}
		if (engine.Error != "")
		{
			return engine.Error;
		}
		if (engine.Enabled && !engine.SourceFound)
		{
			if (!engine.SourceIsCable)
			{
				return L.F("Lancez {0} pour transmettre son son", "Start {0} to send its sound", SourceTitle());
			}
			return L.T("VB-Cable n'est pas installé", "VB-Cable is not installed");
		}
		c = Dim;
		if (!engine.Enabled)
		{
			return L.T("Les autres n'entendent pas la musique", "Others can't hear the music");
		}
		if (engine.Peak <= 0.0005f)
		{
			return L.T("En attente de son", "Waiting for sound");
		}
		if (!engine.Ducking)
		{
			return L.T("Musique transmise avec votre voix", "Music sent with your voice");
		}
		return L.T("Musique atténuée pendant que vous parlez", "Music lowered while you speak");
	}

	private string Structure()
	{
		NowPlaying now = media.Now;
		Bitmap cover = media.Cover;
		StringBuilder stringBuilder = new StringBuilder(Status(out var _));
		stringBuilder.Append('|').Append(engine.Enabled).Append(engine.VoiceMuted)
			.Append(engine.Denoise)
			.Append(engine.DenoiseActive)
			.Append(engine.DenoiseError)
			.Append(engine.Cable)
			.Append(engine.CablePresent)
			.Append(engine.HeadsetPresent)
			.Append(engine.Duck)
			.Append(engine.MicId)
			.Append(engine.Mics.Length)
			.Append(engine.SourceFound)
			.Append(vr.Status)
			.Append(Auto)
			.Append(NoiseSuppression)
			.Append(page)
			.Append((now == null) ? "" : (now.Title + now.Artist + now.Playing + now.Duration + now.CanPrevious + now.CanToggle + now.CanNext + now.CanSeek))
			.Append(cover?.GetHashCode() ?? 0)
			.Append(RoundCorners)
			.Append(engine.Eq.Enabled)
			.Append(PresetName(engine.Eq))
			.Append(engine.LowLatency)
			.Append(engine.FastBroken)
			.Append(OutputName)
			.Append(OutputBluetooth)
			.Append(CableBuffer)
			.Append(StartWithWindows)
			.Append(Settings.CloseToTray)
			.Append(engine.SourceApp)
			.Append(srcPage)
			.Append(engine.SourceConflict)
			.Append(Settings.Lyrics)
			.Append(Settings.Wrist)
			.Append(vr.Connected);
		LyricsSet shownLyrics = ShownLyrics;
		if (shownLyrics != null)
		{
			stringBuilder.Append(shownLyrics.Key).Append(shownLyrics.State).Append(shownLyrics.Error);
		}
		stringBuilder.Append(Settings.Updates).Append(Settings.Lang).Append(langPicker).Append(appearance).Append(wristSettings).Append(leftPlacement).Append(Settings.Theme).Append(Settings.CustomColor).Append(Settings.ReduceMotion);
		Updater updater = Updater;
		if (updater != null)
		{
			stringBuilder.Append(updater.State).Append((int)(updater.Progress * 100f)).Append(updater.Latest)
				.Append(updater.Error);
		}
		SourceInfo[] sources = engine.Sources;
		foreach (SourceInfo sourceInfo in sources)
		{
			stringBuilder.Append(sourceInfo.Name).Append(sourceInfo.Playing);
		}
		return stringBuilder.ToString();
	}

	public List<Rectangle> Update()
	{
		foreach (Rectangle item in next)
		{
			dirty.Add(item);
		}
		next.Clear();
		string text = Structure();
		if (text != signature)
		{
			signature = text;
			Redraw();
		}
		foreach (LiveArea item2 in live)
		{
			int num = item2.Hash();
			if (num != item2.Last)
			{
				item2.Last = num;
				dirty.Add(item2.R);
			}
		}
		List<Rectangle> list = new List<Rectangle>();
		foreach (Rectangle item3 in dirty)
		{
			bool flag = false;
			foreach (Rectangle item4 in list)
			{
				if (item4.Contains(item3))
				{
					flag = true;
					break;
				}
			}
			if (!flag)
			{
				Draw(item3);
				list.Add(item3);
			}
		}
		dirty.Clear();
		return list;
	}

	private static int Steps(float peak)
	{
		if (peak < 0.004f)
		{
			return 0;
		}
		return Math.Max(0, Math.Min(48, (int)(20.0 * Math.Log10(peak) + 48.0)));
	}

	private float Anim(string key, float target, Rectangle r, bool spatial = false)
	{
		long tick = Stopwatch.GetTimestamp();
		if (Settings.ReduceMotion || !anim.TryGetValue(key, out var state))
		{
			anim[key] = (target, target, tick);
			return target;
		}
		float duration = spatial ? 260f : 145f;
		float t = Math.Min(1, (float)((tick - state.At) * 1000.0 / Stopwatch.Frequency / duration));
		float value = state.From + (state.To - state.From) * (spatial ? ExpressiveMotion.Spring(t) : ExpressiveMotion.Ease(t));
		if (state.To != target)
		{
			state = (value, target, tick);
			anim[key] = state;
			t = 0;
		}
		if (t < 1)
		{
			r.Inflate(8, 8);
			next.Add(Rectangle.Intersect(r, Full));
		}
		return value;
	}

	internal static Color Mix(Color a, Color b, float t)
	{
		return Color.FromArgb((int)((float)(int)a.R + (float)(b.R - a.R) * t), (int)((float)(int)a.G + (float)(b.G - a.G) * t), (int)((float)(int)a.B + (float)(b.B - a.B) * t));
	}

	private static string Pick(string a, string b)
	{
		try
		{
			using FontFamily fontFamily = new FontFamily(a);
			if (fontFamily.IsStyleAvailable(FontStyle.Regular))
			{
				return a;
			}
		}
		catch (ArgumentException)
		{
		}
		return b;
	}

	private static StringFormat Format(StringAlignment a)
	{
		StringFormat stringFormat = new StringFormat(StringFormat.GenericTypographic);
		stringFormat.FormatFlags |= StringFormatFlags.NoWrap;
		stringFormat.Alignment = a;
		stringFormat.LineAlignment = StringAlignment.Center;
		stringFormat.Trimming = StringTrimming.EllipsisCharacter;
		return stringFormat;
	}

	internal static Font GetFont(int px, int face)
	{
		string[] array = Faces;
		int key = px * 4 + face;
		if (!fonts.TryGetValue(key, out var value))
		{
			value = (fonts[key] = new Font(array[face], px, FontStyle.Regular, GraphicsUnit.Pixel));
		}
		return value;
	}

	private bool Vis(Rectangle r)
	{
		return r.IntersectsWith(clip);
	}

	private SolidBrush B(Color c)
	{
		fillBrush.Color = c;
		return fillBrush;
	}

	private Pen P(Color c, float w)
	{
		this.pen.Color = c;
		this.pen.Width = w;
		Pen pen = this.pen;
		LineCap startCap = (this.pen.EndCap = LineCap.Round);
		pen.StartCap = startCap;
		this.pen.LineJoin = LineJoin.Round;
		return this.pen;
	}

	private static void Shape(GraphicsPath p, RectangleF r, float rad)
	{
		float num = Math.Max(0.5f, Math.Min(rad * 2f, Math.Min(r.Width, r.Height)));
		p.Reset();
		p.AddArc(r.X, r.Y, num, num, 180f, 90f);
		p.AddArc(r.Right - num, r.Y, num, num, 270f, 90f);
		p.AddArc(r.Right - num, r.Bottom - num, num, num, 0f, 90f);
		p.AddArc(r.X, r.Bottom - num, num, num, 90f, 90f);
		p.CloseFigure();
	}

	public static GraphicsPath RoundPath(RectangleF r, float rad)
	{
		GraphicsPath graphicsPath = new GraphicsPath();
		Shape(graphicsPath, r, rad);
		return graphicsPath;
	}

	private void Round(RectangleF r, float rad, Color c)
	{
		if (!(r.Width < 0.5f))
		{
			Shape(path, r, rad);
			g.FillPath(B(c), path);
		}
	}

	private void Dot(float x, float y, float r, Color c)
	{
		g.FillEllipse(B(c), x - r, y - r, 2f * r, 2f * r);
	}

	private void Str(string s, int px, int face, Color c, RectangleF r, StringFormat f)
	{
		if (string.IsNullOrEmpty(s))
		{
			return;
		}
		Font font = GetFont(px, face);
		if (Wide(s, px) > r.Width * 0.9f)
		{
			float width = g.MeasureString(s, font, PointF.Empty, f).Width;
			int num = px - 1;
			while (width > r.Width + 0.5f && num >= Math.Max(11, (int)Math.Ceiling((double)px * 0.8)))
			{
				font = GetFont(num, face);
				width = g.MeasureString(s, font, PointF.Empty, f).Width;
				num--;
			}
			if (width > r.Width + 0.5f && TrackOverflow)
			{
				lock (Overflow)
				{
					Overflow.Add(tab + ": " + s);
				}
			}
		}
		g.DrawString(s, font, B(c), r, f);
	}

	private static float Wide(string s, int px)
	{
		float num = 0f;
		foreach (char c in s)
		{
			num += ((c >= '⺀') ? 1.05f : 0.62f);
		}
		return num * (float)px;
	}

	private void Icon2(string id, float cx, float cy, float size, Color c)
	{
		Glyph(g, id, cx, cy, size, c);
	}

	internal static void Glyph(Graphics g, string id, float cx, float cy, float size, Color c)
	{
		GraphicsState gstate = g.Save();
		g.TranslateTransform(cx - size / 2f, cy - size / 2f);
		g.ScaleTransform(size / 24f, size / 24f);
		using (Pen pen = new Pen(c, 1.8f))
		{
			using SolidBrush brush = new SolidBrush(c);
			LineCap startCap = (pen.EndCap = LineCap.Round);
			pen.StartCap = startCap;
			pen.LineJoin = LineJoin.Round;
			switch (id)
			{
			case "music":
				g.DrawLines(pen, Pts(9f, 18f, 9f, 5f, 20f, 3f, 20f, 16f));
				g.FillEllipse(brush, 3, 15, 6, 6);
				g.FillEllipse(brush, 14, 13, 6, 6);
				break;
			case "prev":
				g.FillPolygon(brush, Pts(18.5f, 5.5f, 18.5f, 18.5f, 8.5f, 12f));
				g.FillRectangle(brush, 5.5f, 5.5f, 2.2f, 13f);
				break;
			case "next":
				g.FillPolygon(brush, Pts(5.5f, 5.5f, 5.5f, 18.5f, 15.5f, 12f));
				g.FillRectangle(brush, 16.3f, 5.5f, 2.2f, 13f);
				break;
			case "play":
				g.FillPolygon(brush, Pts(8f, 4.5f, 8f, 19.5f, 19.5f, 12f));
				break;
			case "pause":
				g.FillRectangle(brush, 7f, 5f, 3.6f, 14f);
				g.FillRectangle(brush, 13.4f, 5f, 3.6f, 14f);
				break;
			case "up":
				g.DrawLines(pen, Pts(6f, 15f, 12f, 9f, 18f, 15f));
				break;
			case "down":
				g.DrawLines(pen, Pts(6f, 9f, 12f, 15f, 18f, 9f));
				break;
			case "back":
				g.DrawLines(pen, Pts(15f, 6f, 9f, 12f, 15f, 18f));
				break;
			case "mic":
			{
				using (GraphicsPath graphicsPath = RoundPath(new RectangleF(8.5f, 2.5f, 7f, 12f), 3.5f))
				{
					g.FillPath(brush, graphicsPath);
				}
				g.DrawArc(pen, 5.5f, 6f, 13f, 11f, 10f, 160f);
				g.DrawLine(pen, 12f, 17.5f, 12f, 21f);
				g.DrawLine(pen, 8.5f, 21f, 15.5f, 21f);
				break;
			}
			}
		}
		g.Restore(gstate);
	}

	private static PointF[] Pts(params float[] v)
	{
		PointF[] array = new PointF[v.Length / 2];
		for (int i = 0; i < array.Length; i++)
		{
			ref PointF reference = ref array[i];
			reference = new PointF(v[2 * i], v[2 * i + 1]);
		}
		return array;
	}

	private Zone Add(string id, Rectangle r, Action click)
	{
		Zone zone = new Zone();
		zone.Id = id;
		zone.R = r;
		zone.Click = click;
		building.Add(zone);
		return zone;
	}

	private float Hover(string id, Rectangle r)
	{
		return Anim("h" + id, (hover == id) ? 1 : 0, r);
	}

	private void Heading(string label, int y)
	{
		Rectangle area = new Rectangle(355, y, 480, 55);
		if (Vis(area))
			Str(label, 38, 2, Text, area, near);
	}

	private void Section(string s, int y)
	{
		if (Vis(new Rectangle(355, y, 856, 32)))
		{
			Str(s, 20, 2, Mix(Page, Text, 0.7f), new RectangleF(355f, y, 736f, 32f), near);
		}
	}

	private void Line(int y)
	{
		if (Vis(new Rectangle(355, y, 856, 3)))
		{
			g.FillRectangle(B(Rule), 355, y, 856, 3);
		}
	}

	private void Label(int y, int h, string title, string sub, Color subColor, bool usable)
	{
		Rectangle rectangle = new Rectangle(355, y, 492, h);
		if (Vis(rectangle))
		{
			Color c = (usable ? Text : Mix(Page, Text, 0.45f));
			if (sub == "")
			{
				Str(title, 22, 1, c, rectangle, near);
				return;
			}
			Str(title, 22, 1, c, new RectangleF(rectangle.X, y, rectangle.Width, 30f), near);
			Str(sub, 17, 1, subColor, new RectangleF(rectangle.X, y + 31, rectangle.Width, 25f), near);
		}
	}

	private void Segment(string id, Rectangle r, string a, string b, bool second, bool usable, Action toggle)
	{
		if (usable)
		{
			Add(id + "0", new Rectangle(r.X, r.Y - 6, r.Width / 2, r.Height + 12), () =>
			{
				if (second)
				{
					toggle();
				}
			}).Group = id;
			Add(id + "1", new Rectangle(r.X + r.Width / 2, r.Y - 6, r.Width / 2, r.Height + 12), () =>
			{
				if (!second)
				{
					toggle();
				}
			}).Group = id;
		}
		if (Vis(r))
		{
			float t = Anim("g" + id, (hover == id + "0" || hover == id + "1") ? 1 : 0, r);
			float num = Math.Max(0, Math.Min(1, Anim("s" + id, second ? 1 : 0, r, spatial: true)));
			float num2 = (usable ? 1f : 0.4f);
			int px = ((r.Height >= 44) ? 22 : 19);
			Round(r, 16f, Mix(Page, Mix(Group, GroupHot, t), num2));
			Round(new RectangleF((float)r.X + num * (float)r.Width / 2f, r.Y, r.Width / 2, r.Height), 7f, Mix(Page, Mix(Thumb, ThumbHot, t), num2));
			Str(a, px, (!second) ? 1 : 0, Mix(Page, White, num2 * ((!second) ? 1f : ((hover == id + "0") ? 0.9f : 0.68f))), new RectangleF(r.X, r.Y - 1, r.Width / 2, r.Height), center);
			Str(b, px, second ? 1 : 0, Mix(Page, White, num2 * (second ? 1f : ((hover == id + "1") ? 0.9f : 0.68f))), new RectangleF(r.X + r.Width / 2, r.Y - 1, r.Width / 2, r.Height), center);
		}
	}

	private void Switch(string id, int y, bool on, bool usable, Action toggle)
	{
		Segment(id, new Rectangle(867, y, 344, 44), L.T("Non", "No"), L.T("Oui", "Yes"), on, usable, toggle);
	}

	private void SwitchRow(string id, int y, int h, string title, string sub, Color subColor, bool on, bool usable, Action toggle)
	{
		Label(y, h, title, sub, subColor, usable);
		Switch(id, y + (h - 44) / 2, on, usable, toggle);
	}

	private void ButtonRow(string id, int y, int h, string title, string sub, string button, Action click)
	{
		Label(y, h, title, sub, Dim, usable: true);
		Rectangle rectangle = new Rectangle(867, y + (h - 44) / 2, 344, 44);
		Add(id, rectangle, click);
		if (Vis(rectangle))
		{
			Round(rectangle, 16f, Mix(Button, Hot, Hover(id, rectangle)));
			Str(button, 19, 1, Text, new RectangleF(rectangle.X, rectangle.Y - 1, rectangle.Width, rectangle.Height), center);
		}
	}

	private void ListRow(string id, Rectangle r, string title, string detail, Color detailColor, bool on, bool usable, float level, Action click)
	{
		if (usable)
		{
			Add(id, r, click);
		}
		if (!Vis(r))
		{
			return;
		}
		float t = Anim("r" + id + title, on ? 1 : 0, r);
		float num = (usable ? Hover(id, r) : 0f);
		Round(r, 16f, Mix(Mix(Button, Hot, num), Mix(AccentDark, Accent, 0.35f * num), t));
		Color c = (usable ? Mix(Text, White, t) : Mix(Button, Text, 0.45f));
		Str(title, 21, 1, c, new RectangleF(r.X + 20, r.Y - 1, 300f, r.Height), near);
		Str(detail, 17, 1, on ? Mix(Dim, White, 0.85f) : detailColor, new RectangleF(r.X + 330, r.Y, (level >= 0f && on) ? 360 : 500, r.Height), near);
		if (!on || !(level >= 0f))
		{
			return;
		}
		int num2 = Steps(level) / 4;
		for (int i = 0; i < 12; i++)
		{
			RectangleF r2 = new RectangleF(r.Right - 150 + i * 11, (float)r.Y + (float)(r.Height - 22) / 2f, 7f, 22f);
			Color c2;
			if (i >= num2)
			{
				c2 = Color.FromArgb(60, White);
			}
			else
			{
				c2 = ((i > 9) ? Warn : White);
			}
			Round(r2, 2f, c2);
		}
	}

	private void Pager(string id, int y, int page, int pages, Action prev, Action next)
	{
		if (pages > 1)
		{
			SmallButton(id + "up", new Rectangle(1107, y, 48, 44), "up", page > 0, prev);
			SmallButton(id + "down", new Rectangle(1163, y, 48, 44), "down", page < pages - 1, next);
		}
	}

	private void SliderRow(string id, int y, string title, float value, float level, bool usable, Action<float> set, string text = null)
	{
		Label(y, 53, title, "", Dim, true);
		Rectangle area = new Rectangle(867, y, 344, 53);
		float trackWidth = text == null ? 278f : 244f;
		if (usable)
		{
			Zone zone = Add(id, new Rectangle(area.X - 8, y - 4, (int)trackWidth + 16, 61), null);
			zone.Slide = set;
			zone.Lo = area.X;
			zone.Hi = area.X + trackWidth;
		}
		if (!Vis(area))
			return;

		float centerY = y + 26.5f;
		float width = Math.Max(0, Math.Min(1, value)) * trackWidth;
		Round(new RectangleF(area.X, centerY - 4, trackWidth, 8), 4, Track);
		if (usable && width > 0)
			Round(new RectangleF(area.X, centerY - 4, width, 8), 4, AccentDark);
		if (usable && level > 0)
			Round(new RectangleF(area.X, centerY - 4, Math.Min(trackWidth, level * trackWidth), 8), 4, Accent);
		float hoverAmount = usable ? Hover(id, area) : 0;
		Dot(area.X + width, centerY, 8 + hoverAmount * 2, usable ? Text : Dim);
		Str(text ?? ((int)Math.Round(value * 100)) + " %", 18, 2, usable ? Text : Dim,
			new RectangleF(area.Right - 88, y, 88, 53), far);
	}

	private void BarButton(string id, Rectangle area, string glyph, bool primary, bool enabled, Action click)
	{
		if (enabled)
			Add(id, area, click);
		if (!Vis(area))
			return;

		float amount = enabled ? Hover(id, area) : 0;
		Color fill = primary && enabled ? Mix(Accent, White, amount * 0.2f) : Mix(Button, Hot, amount);
		float radius = primary ? (glyph == "pause" ? 16 : 27) : 21;
		Round(area, radius - amount * 3, fill);
		Icon2(glyph, area.X + area.Width / 2f, area.Y + area.Height / 2f, 32,
			primary && enabled ? ExpressiveTheme.Current.OnAccent : enabled ? Text : Dim);
	}

	private void SmallButton(string id, Rectangle r, string icon, bool usable, Action click)
	{
		if (usable)
		{
			Add(id, r, click);
		}
		if (Vis(r))
		{
			Round(r, 16f, Mix(Button, Hot, usable ? Hover(id, r) : 0f));
			Icon2(icon, (float)r.X + (float)r.Width / 2f, (float)r.Y + (float)r.Height / 2f, 24f, usable ? Text : Mix(Button, Text, 0.3f));
		}
	}

	private void Graph(Rectangle r, float[] data, Color color)
	{
		for (int i = 0; i <= 4; i++)
		{
			g.FillRectangle(B(Rule), r.X, (float)r.Y + (float)(r.Height * i) / 4f, r.Width, 1f);
		}
		int num = data.Length;
		PointF[] array = new PointF[num + 2];
		for (int j = 0; j < num; j++)
		{
			ref PointF reference = ref array[j];
			reference = new PointF((float)r.X + (float)(r.Width * j) / (float)(num - 1), (float)r.Bottom - (float)r.Height * data[j] / 100f);
		}
		ref PointF reference2 = ref array[num];
		reference2 = new PointF(r.Right, r.Bottom);
		ref PointF reference3 = ref array[num + 1];
		reference3 = new PointF(r.X, r.Bottom);
		g.FillPolygon(B(Color.FromArgb(48, color)), array);
		Array.Resize(ref array, num);
		g.DrawLines(P(color, 2.2f), array);
	}

	private void Meter(float x, float y, float w, float pct, Color c)
	{
		Round(new RectangleF(x, y, w, 6f), 3f, Track);
		if (pct > 0.4f)
		{
			Round(new RectangleF(x, y, Math.Max(6f, w * Math.Min(1f, pct / 100f)), 6f), 3f, c);
		}
	}

	private static Color Heat(float pct, Color normal)
	{
		if (!(pct > 90f))
		{
			if (!(pct > 80f))
			{
				return normal;
			}
			return Warn;
		}
		return Hex("c8553d");
	}

	internal static string Time(double s)
	{
		int num = (int)s;
		if (num < 3600)
		{
			return num / 60 + ":" + (num % 60).ToString("00");
		}
		return num / 3600 + ":" + (num / 60 % 60).ToString("00") + ":" + (num % 60).ToString("00");
	}

	private void Draw(Rectangle region)
	{
		clip = region;
		building = new List<Zone>();
		using (g = Graphics.FromImage(Image))
		{
			g.SetClip(Pixels(region));
			g.ScaleTransform(scale, scale);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			g.TextRenderingHint = TextRenderingHint.AntiAlias;
			g.PixelOffsetMode = PixelOffsetMode.HighQuality;
			if (!region.IsEmpty)
			{
				if (RoundCorners)
				{
					g.Clear(Color.Transparent);
					Round(Full, 21f, Page);
				}
				else
				{
					g.Clear(Page);
				}
			}
			DrawSide();
			DrawHeader();
			switch (tab)
			{
			case 0:
				DrawMusic();
				break;
			case 1:
				DrawSource();
				break;
			case 2:
				DrawEq();
				break;
			case 4:
				DrawMic();
				break;
			case 5:
				DrawLatency();
				break;
			case 6:
				DrawLoad();
				break;
			case 8:
				DrawLyrics();
				break;
			case 9:
				DrawAbout();
				break;
			default:
				DrawSettings();
				break;
			}
			if (AskStartup)
			{
				DrawAsk();
			}
		}
		g = null;
		zones = building;
	}

	private static int GroupOf(int page)
	{
		for (int i = 0; i < Groups.Length; i++)
		{
			if (Array.IndexOf(Groups[i], page) >= 0)
			{
				return i;
			}
		}
		return 0;
	}

	private static string GroupName(int i)
	{
		return i switch
		{
			0 => L.T("Musique", "Music"), 
			1 => L.T("Paroles", "Lyrics"), 
			2 => L.T("Égaliseur", "Equalizer"),
			3 => L.T("Microphone", "Microphone"),
			_ => L.T("Paramètres", "Settings"), 
		};
	}

	private static string PageName(int page)
	{
		return page switch
		{
			0 => L.T("Lecteur", "Player"), 
			1 => L.T("Source", "Source"), 
			4 => L.T("Entrée", "Input"),
			5 => L.T("Latence", "Latency"), 
			6 => L.T("Performances", "Performance"), 
			9 => L.T("À propos", "About"), 
			_ => L.T("Général", "General"), 
		};
	}

	private void DrawSide()
	{
		Rectangle sidebar = new Rectangle(0, 0, 286, 720);
		bool visible = Vis(sidebar);
		if (visible)
		{
			if (RoundCorners)
			{
				Round(sidebar, 21, SideBg);
				g.FillRectangle(B(SideBg), 21, 0, 265, 720);
			}
			else
			{
				g.FillRectangle(B(SideBg), sidebar);
			}
			Round(new RectangleF(28, 46, 5, 21), 2.5f, Accent);
			Str("MixMic", 30, 2, Text, new RectangleF(45, 33, 218, 49), near);
		}
		int current = GroupOf(tab);
		for (int i = 0; i < Groups.Length; i++)
		{
			int first = Groups[i][0];
			bool selected = i == current;
			string id = "tab" + first;
			Rectangle area = new Rectangle(16, 98 + 51 * i, 254, 48);
			Add(id, area, () =>
			{
				if (!selected)
					SetTab(first);
			});
			if (visible)
			{
				float amount = Hover(id, area);
				if (selected || amount > 0)
					Round(area, 13, Mix(selected ? Button : SideBg, Hot, amount * 0.6f));
				Str(GroupName(i), 22, selected ? 2 : 1, selected ? Accent : SideText,
					new RectangleF(32, area.Y, 216, area.Height), near);
			}
		}
		if (visible)
		{
			Dot(34, 671, 5, vr.Connected ? Accent : Dim);
			Str(vr.Status, 17, 1, Dim, new RectangleF(50, 656, 226, 30), near);
		}
	}

	private void DrawHeader()
	{
		int num = GroupOf(tab);
		int[] pages = Groups[num];
		Heading(GroupName(num), 33);
		if (pages.Length < 2)
		{
			return;
		}
		string[] array = new string[pages.Length];
		int sel = 0;
		for (int i = 0; i < pages.Length; i++)
		{
			array[i] = PageName(pages[i]);
			if (pages[i] == tab)
			{
				sel = i;
			}
		}
		int num2 = ((pages.Length == 2) ? 344 : (160 * pages.Length));
		Choice("pg" + num + "_", new Rectangle(1211 - num2, 46, num2, 44), array, sel, usable: true, (int v) =>
		{
			SetTab(pages[v]);
		});
	}

	private string SourceTitle()
	{
		if (engine.SourceIsCable)
		{
			return L.T("Entrée VB-Cable", "VB-Cable input");
		}
		SourceInfo[] sources = engine.Sources;
		foreach (SourceInfo sourceInfo in sources)
		{
			if (string.Equals(sourceInfo.Name, engine.SourceApp, StringComparison.OrdinalIgnoreCase))
			{
				return sourceInfo.Title;
			}
		}
		return engine.SourceApp;
	}

	private void DrawMusic()
	{
		NowPlaying track = media.Now;
		Bitmap cover = media.Cover;
		string source = SourceTitle();
		bool sendingProcess = engine.SourceFound && !engine.SourceIsCable;
		Rectangle card = new Rectangle(331, 113, 904, 185);
		Rectangle art = new Rectangle(355, 136, 140, 140);
		if (Vis(card))
		{
			Round(card, 32, Sub);
			if (Vis(art))
			{
				bool hasCover = false;
				if (track != null && cover != null)
				{
					using GraphicsPath mask = RoundPath(art, 16);
					GraphicsState original = g.Save();
					g.SetClip(mask, CombineMode.Intersect);
					hasCover = media.DrawCover(g, art, cover);
					g.Restore(original);
				}
				if (!hasCover)
				{
					Round(art, 16, Button);
					Icon2("music", 425, 206, 58, Accent);
				}
			}
			Str(string.IsNullOrWhiteSpace(track?.Title) ? L.T("Aucune lecture", "Nothing playing") : track.Title,
				35, 2, Text, new RectangleF(519, 130, 450, 43), near);
			Str(track != null ? track.Artist : source, 21, 1, Dim, new RectangleF(519, 175, 450, 30), near);
		}
		BarButton("prev", new Rectangle(1001, 135, 62, 54), "prev", false, track?.CanPrevious ?? sendingProcess, () =>
		{
			if (media.Now != null) media.Previous();
			else AppProcess.Command(engine.ProcessName, 12);
		});
		BarButton("play", new Rectangle(1071, 135, 62, 54), track?.Playing == true ? "pause" : "play", true, track?.CanToggle ?? sendingProcess, () =>
		{
			if (media.Now != null) media.Toggle();
			else AppProcess.Command(engine.ProcessName, 14);
		});
		BarButton("next", new Rectangle(1141, 135, 62, 54), "next", false, track?.CanNext ?? sendingProcess, () =>
		{
			if (media.Now != null) media.Next();
			else AppProcess.Command(engine.ProcessName, 11);
		});
		DrawProgress(track);
		Line(310);
		ButtonRow("gosource", 326, 58, L.T("Source", "Source"), source, L.T("Changer", "Change"), () => SetTab(1));
		string status = Status(out Color color);
		SwitchRow("send", 394, 58, L.T("Transmettre la musique", "Send music"), status, color, engine.Enabled, true,
			() => engine.Enabled = !engine.Enabled);
		SliderRow("vol", 462, L.T("Volume de la musique", "Music volume"), engine.Volume,
			engine.Enabled ? engine.Peak * engine.Volume : 0f, true, value => engine.Volume = value);
		SwitchRow("duck", 526, 44, L.T("Atténuer la musique quand je parle", "Lower music when I speak"), "", Dim, engine.Duck, true,
			() => engine.Duck = !engine.Duck);
		SliderRow("amount", 580, L.T("Force de l’atténuation", "Lowering amount"), engine.DuckAmount, 0f, engine.Duck,
			value => engine.DuckAmount = value);
	}

	private void DrawSource()
	{
		List<SourceInfo> list = new List<SourceInfo>(engine.Sources);
		SourceInfo sourceInfo = new SourceInfo();
		sourceInfo.Name = "@cable";
		sourceInfo.Title = L.T("Entrée VB-Cable", "VB-Cable input");
		list.Add(sourceInfo);
		int num = (list.Count + 6 - 1) / 6;
		srcPage = Math.Max(0, Math.Min(srcPage, num - 1));
		Pager("src", 92, srcPage, num, () =>
		{
			srcPage--;
		}, () =>
		{
			srcPage++;
		});
		if (Vis(new Rectangle(355, 100, 856, 28)))
		{
			Str(L.T("Seule l'appli choisie est captée : ni VRChat, ni le reste du PC.", "Only the chosen app is captured: not VRChat, not the rest of your PC."), 17, 1, Dim, new RectangleF(355f, 100f, 736f, 28f), near);
		}
		int num2 = 144;
		int num3 = srcPage * 6;
		while (num3 < Math.Min(list.Count, (srcPage + 1) * 6))
		{
			SourceInfo sourceInfo2 = list[num3];
			string name = sourceInfo2.Name;
			bool flag = name == "@cable";
			bool flag2 = string.Equals(name, engine.SourceApp, StringComparison.OrdinalIgnoreCase);
			bool usable = !flag || (engine.CablePresent && !engine.UseCable) || flag2;
			string detail;
			if (flag)
			{
				if (engine.CablePresent)
				{
					detail = (engine.UseCable ? L.T("Déjà utilisé comme sortie du micro", "Already used as the mic output") : L.T("Envoyez une appli vers « CABLE Input »", "Route an app to “CABLE Input”"));
				}
				else
				{
					detail = L.T("VB-Cable n'est pas installé", "VB-Cable is not installed");
				}
			}
			else
			{
				detail = name + ".exe" + (sourceInfo2.Playing ? L.T(" · joue en ce moment", " · playing now") : "");
			}
			ListRow("src" + num3, new Rectangle(355, num2, 856, 48), sourceInfo2.Title, detail, sourceInfo2.Playing ? Green : Dim, flag2, usable, engine.Peak, () =>
			{
				engine.SourceApp = name;
				engine.Dirty = true;
			});
			num3++;
			num2 += 56;
		}
		Rectangle rectangle = new Rectangle(355, 492, 856, 132);
		if (Vis(rectangle))
		{
			Round(rectangle, 18f, Sub);
			Str(L.T("Bon à savoir", "Good to know"), 18, 2, Mix(Page, Text, 0.8f), new RectangleF(rectangle.X + 22, rectangle.Y + 10, 400f, 28f), near);
			Str(L.T("Une appli n'apparaît que lorsqu'elle utilise le son.", "An app only appears once it plays sound."), 17, 1, Dim, new RectangleF(rectangle.X + 22, rectangle.Y + 42, 812f, 26f), near);
			Str(L.T("Un navigateur compte comme une seule appli : tous ses onglets sont transmis.", "A browser counts as one app: all of its tabs are sent."), 17, 1, Dim, new RectangleF(rectangle.X + 22, rectangle.Y + 68, 812f, 26f), near);
			Str(L.T("VB-Cable : Paramètres Windows › Son › Mélangeur de volume, sortie de l'appli sur « CABLE Input ».", "VB-Cable: Windows Settings › Sound › Volume mixer, set the app's output to “CABLE Input”."), 17, 1, Dim, new RectangleF(rectangle.X + 22, rectangle.Y + 94, 812f, 26f), near);
		}
	}

	private static float EqY(double db)
	{
		return (float)(404.0 - db * 240.0 / 24.0);
	}

	private static string PresetName(Equalizer e)
	{
		float[] gains = e.Gains;
		Equalizer.Preset[] presets = Equalizer.Presets;
		foreach (Equalizer.Preset preset in presets)
		{
			if (Equalizer.Same(preset.Gains, gains))
			{
				return preset.Name;
			}
		}
		return L.T("Personnalisé", "Custom");
	}

	private int EqHash()
	{
		Equalizer targetEq = engine.Eq;
		int num = targetEq.Enabled ? 7 : 3;
		float[] gains = targetEq.Gains;
		foreach (float num2 in gains)
		{
			num = num * 31 + (int)Math.Round(num2 * 2f);
		}
		return num * 31 + (int)Math.Round(engine.LimiterDb * 2f);
	}

	private void DrawEq()
	{
		Equalizer eq = engine.Eq;
		if (Vis(new Rectangle(355, 88, 856, 28)))
		{
			Str(L.T("Appliqué à la musique transmise.", "Applied to the music you send."), 17, 1, Dim, new RectangleF(355, 88, 856, 28), near);
		}
		float[] gains = eq.Gains;
		string text = PresetName(eq);
		for (int num = 0; num < Equalizer.Presets.Length; num++)
		{
			Equalizer.Preset p = Equalizer.Presets[num];
			string id = "preset" + num;
			Rectangle rectangle = new Rectangle(355 + num % 4 * 216, 122 + num / 4 * 52, 206, 44);
			Add(id, rectangle, () =>
			{
				eq.SetGains(p.Gains);
				eq.Enabled = true;
			});
			if (Vis(rectangle))
			{
				bool flag2 = eq.Enabled && p.Name == text;
				float t = Hover(id, rectangle);
				Round(rectangle, 16f, flag2 ? Mix(Accent, White, t * 0.12f) : Mix(Button, Hot, t));
				Str(L.Upper(p.Name), 18, 1, flag2 ? ExpressiveTheme.Current.OnAccent : Text, new RectangleF(rectangle.X, rectangle.Y - 1, rectangle.Width, rectangle.Height), center);
			}
		}
		Rectangle rectangle2 = new Rectangle(355, 232, 856, 372);
		for (int num2 = 0; num2 < 10; num2++)
		{
			int band = num2;
			float num3 = 419f + EqCol * ((float)num2 + 0.5f);
			Zone zone = Add("band" + num2, new Rectangle((int)(num3 - EqCol / 2f), 262, (int)EqCol, 284), null);
			zone.Vertical = true;
			zone.Lo = 284f;
			zone.Hi = 524f;
			zone.Slide = (float v) =>
			{
				float[] gains2 = eq.Gains;
				gains2[band] = (float)Math.Round(v * 2f * 12f - 12f);
				eq.SetGains(gains2);
				eq.Enabled = true;
			};
		}
		if (Vis(rectangle2))
		{
			Round(rectangle2, 18f, Sub);
		}
		Segment("eqon", new Rectangle(rectangle2.Right - 222, rectangle2.Y + 8, 200, 36), L.T("Non", "No"), L.T("Oui", "Yes"), eq.Enabled, usable: true, () =>
		{
			eq.Enabled = !eq.Enabled;
		});
		if (Vis(rectangle2))
		{
			bool enabled = eq.Enabled;
			double num4 = (enabled ? Equalizer.Preamp(gains) : 0.0);
			Str(enabled ? text : L.T("Désactivé", "Off"), 18, 2, Mix(Page, Text, 0.8f), new RectangleF(rectangle2.X + 22, rectangle2.Y + 10, 240f, 28f), near);
			string text2 = (enabled ? L.F("Niveau compensé : {0} dB", "Level compensation: {0} dB", ((num4 > 0.0) ? "+" : "") + num4.ToString("0.0")) : L.T("Sans correction", "No correction"));
			if (engine.LimiterDb < -0.5f)
			{
				text2 = text2 + "   ·   " + L.F("Limiteur : {0} dB", "Limiter: {0} dB", engine.LimiterDb.ToString("0.0"));
			}
			Str(text2, 17, 1, (engine.LimiterDb < -3f) ? Warn : Dim, new RectangleF(rectangle2.Right - 722, rectangle2.Y + 10, 480f, 28f), far);
			for (int num5 = -2; num5 <= 2; num5++)
			{
				float num6 = EqY(num5 * 6);
				g.FillRectangle(B((num5 == 0) ? Track : Hex("1d2229")), 411f, num6 - ((num5 == 0) ? 1f : 0.5f), 788f, (num5 != 0) ? 1 : 2);
				string text3;
				if (num5 > 0)
				{
					text3 = "+";
				}
				else
				{
					text3 = ((num5 < 0) ? "−" : "");
				}
				Str(text3 + Math.Abs(num5 * 6), 15, 1, Dim, new RectangleF(359f, num6 - 12f, 44f, 24f), far);
			}
			Str("Hz", 15, 1, Dim, new RectangleF(359f, 550f, 44f, 24f), far);
			int num7 = 96;
			PointF[] array = new PointF[num7 + 2];
			for (int num8 = 0; num8 < num7; num8++)
			{
				float num9 = 419f + (float)(772 * num8) / (float)(num7 - 1);
				double f = 31.25 * Math.Pow(2.0, (double)((num9 - 419f) / EqCol) - 0.5);
				double db = (enabled ? (Equalizer.Response(gains, f) + num4) : 0.0);
				ref PointF reference = ref array[num8];
				reference = new PointF(num9, Math.Max(270f, Math.Min(538f, EqY(db))));
			}
			ref PointF reference2 = ref array[num7];
			reference2 = new PointF(1191f, EqY(0.0));
			ref PointF reference3 = ref array[num7 + 1];
			reference3 = new PointF(419f, EqY(0.0));
			if (enabled)
			{
				g.FillPolygon(B(Color.FromArgb(38, Accent)), array);
			}
			PointF[] array2 = new PointF[num7];
			Array.Copy(array, array2, num7);
			g.DrawLines(P(enabled ? Accent : Hex("3d4450"), 2.4f), array2);
			for (int num10 = 0; num10 < 10; num10++)
			{
				float num11 = 419f + EqCol * ((float)num10 + 0.5f);
				float num12 = gains[num10];
				float num13 = EqY(num12);
				float num14 = EqY(0.0);
				string text4 = "band" + num10;
				bool flag3 = active != null && active.Id == text4;
				float num15 = Anim(r: new Rectangle((int)(num11 - 26f), 258, 52, 292), key: "h" + text4, target: (hover == text4 || flag3) ? 1 : 0);
				Round(new RectangleF(num11 - 3f, 284f, 6f, 240f), 3f, Color.FromArgb(150, Track));
				if (Math.Abs(num12) >= 0.5f)
				{
					Round(new RectangleF(num11 - 3f, Math.Min(num13, num14), 6f, Math.Abs(num13 - num14)), 3f, enabled ? Accent : Hot);
				}
				Dot(num11, num13 + 2f, 20f, Color.FromArgb((int)(50f + 30f * num15), 0, 0, 0));
				Dot(num11, num13, 19.5f, Mix(Thumb, ThumbHot, num15));
				string s;
				if (num12 > 0f)
				{
					s = "+" + num12.ToString("0");
				}
				else
				{
					s = ((num12 < 0f) ? ("−" + (0f - num12).ToString("0")) : "0");
				}
				Str(s, 15, 1, enabled ? Text : Dim, new RectangleF(num11 - 22f, num13 - 12f, 44f, 24f), center);
				Str(Equalizer.Labels[num10], 16, 1, Dim, new RectangleF(num11 - 30f, 550f, 60f, 24f), center);
			}
		}
	}

	private static string DeviceTitle(string d)
	{
		int num = d.IndexOf(" (");
		if (num <= 0)
		{
			return d;
		}
		return d.Substring(num + 2).TrimEnd(')');
	}

	private int LyricsHash()
	{
		NowPlaying track = media.Now;
		LyricsSet lyrics = ShownLyrics;
		if (track == null || lyrics?.State != LyricsSet.Synced)
			return lyrics?.State ?? -1;

		double position = track.Current;
		int line = lyrics.LineAt(position);
		return line * 397 + (line >= 0 ? lyrics.WordAt(line, position) : -1);
	}

	private void DrawLyrics()
	{
		NowPlaying now = media.Now;
		LyricsSet shownLyrics = ShownLyrics;
		Rectangle lyricsBox = LyricsBox;
		if (now != null && now.Title != "" && Vis(new Rectangle(615, 48, 596, 40)))
		{
			Str(now.Title + ((now.Artist != "") ? ("  ·  " + now.Artist) : ""), 18, 1, Dim, new RectangleF(615f, 48f, 596f, 40f), far);
		}
		if (Vis(lyricsBox))
		{
			Round(lyricsBox, 18f, Sub);
			string text = null;
			string s = "";
			if (!Settings.Lyrics)
			{
				text = L.T("Paroles synchronisées", "Synced lyrics");
				s = L.T("Activez la recherche ci-dessous. Seuls le titre, l'artiste et l'album du morceau sont envoyés à lrclib.net.", "Turn on the search below. Only the song's title, artist and album are sent to lrclib.net.");
			}
			else if (now == null || now.Title == "")
			{
				text = L.T("Aucun morceau en cours", "Nothing playing");
				s = L.T("Les paroles suivent les applis qui affichent leur lecture dans Windows (Spotify, navigateurs…).", "Lyrics follow apps that show their playback in Windows (Spotify, browsers…).");
			}
			else if (shownLyrics == null || shownLyrics.State == 0)
			{
				text = L.T("Recherche des paroles…", "Looking for lyrics…");
			}
			else if (shownLyrics.State == 4)
			{
				text = L.T("Pas de paroles pour ce morceau", "No lyrics for this song");
				s = L.T("LRCLIB est une base collaborative : tout le monde peut y ajouter des paroles.", "LRCLIB is a community database: anyone can add lyrics to it.");
			}
			else if (shownLyrics.State == 3)
			{
				text = L.T("♪  Morceau instrumental", "♪  Instrumental");
			}
			else if (shownLyrics.State == 5)
			{
				text = L.T("Paroles indisponibles", "Lyrics unavailable");
				s = shownLyrics.Error;
			}
			if (text != null)
			{
				Str(text, 26, 2, Text, new RectangleF(lyricsBox.X + 40, lyricsBox.Y + lyricsBox.Height / 2 - 46, lyricsBox.Width - 80, 40f), center);
				Str(s, 18, 1, Dim, new RectangleF(lyricsBox.X + 40, lyricsBox.Y + lyricsBox.Height / 2 + 2, lyricsBox.Width - 80, 30f), center);
			}
			else
			{
				DrawLines(shownLyrics, now, lyricsBox);
			}
		}
		SwitchRow("lyrics", 496, 58, L.T("Rechercher les paroles en ligne", "Look up lyrics online"), L.T("Base libre lrclib.net : seul le morceau en cours est envoyé", "Free lrclib.net database: only the current song is sent"), Dim, Settings.Lyrics, usable: true, () =>
		{
			Settings.Lyrics = !Settings.Lyrics;
			if (Lyrics != null)
			{
				Lyrics.Enabled = Settings.Lyrics;
				Lyrics.Wake();
			}
		});
		Label(564, 58, L.T("Lecteur au poignet", "Wrist player"), L.T("En VR, regardez votre poignet ; touchez avec l'autre main", "In VR, look at your wrist; tap with your other hand"), Dim, usable: true);
		Choice("wrist", new Rectangle(867, 571, 344, 44), new string[3]
		{
			L.T("Non", "Off"),
			L.T("Gauche", "Left"),
			L.T("Droite", "Right")
		}, Settings.Wrist, usable: true, (int v) =>
		{
			Settings.Wrist = v;
		});
	}

	private void DrawLines(LyricsSet lyrics, NowPlaying track, Rectangle box)
	{
		if (lyrics.State == LyricsSet.Plain)
		{
			if (plainLyrics != lyrics)
			{
				plainLyrics = lyrics;
				plainOffset = 0;
			}
			int max = Math.Max(0, lyrics.Lines.Length - 6);
			for (int i = 0; i < 6 && i + plainOffset < lyrics.Lines.Length; i++)
			{
				Str(lyrics.Lines[i + plainOffset].Text, 24, 1, Text,
					new RectangleF(box.X + 33, box.Y + 24 + i * 49, box.Width - 138, 47), near);
			}
			SmallButton("lyricUp", new Rectangle(box.Right - 65, box.Y + 32, 44, 44), "up", plainOffset > 0,
				() => { plainOffset--; Redraw(); });
			SmallButton("lyricDown", new Rectangle(box.Right - 65, box.Y + 90, 44, 44), "down", plainOffset < max,
				() => { plainOffset++; Redraw(); });
			Str(L.T("Non synchronisées", "Not synced"), 16, 1, Dim,
				new RectangleF(box.X + 33, box.Bottom - 42, 350, 29), near);
		}
		else
		{
			double position = track.Current;
			int focus = lyrics.LineAt(position);
			float centerY = box.Y + box.Height / 2f - 10;
			Round(new RectangleF(box.X + 24, centerY - 36, 4, 72), 2, Accent);
			if (focus < 0)
				Str("♪", 30, 2, Accent, new RectangleF(box.X + 44, centerY - 32, box.Width - 88, 64), near);

			for (int delta = -2; delta <= 2; delta++)
			{
				int i = focus + delta;
				if (i < 0 || i >= lyrics.Lines.Length)
					continue;
				var area = new RectangleF(box.X + 44, centerY + delta * 57 - 28, box.Width - 88, 56);
				LyricLine line = lyrics.Lines[i];
				if (delta == 0 && line.Text.Length > 0)
					WristView.DrawActiveLyric(g, line, lyrics.WordAt(i, position), area, 31, Text, Accent, near);
				else
					Str(line.Text.Length == 0 ? "♪" : line.Text, delta == 0 ? 30 : 23, 1,
						delta == 0 ? Accent : delta == 1 ? Dim : Mix(Sub, Dim, 0.65f), area, near);
			}
		}
		Str("LRCLIB", 15, 1, Dim, new RectangleF(box.Right - 155, box.Bottom - 42, 122, 29), far);
	}

	private void Choice(string id, Rectangle r, string[] labels, int sel, bool usable, Action<int> set)
	{
		int num = labels.Length;
		float num2 = (float)r.Width / (float)num;
		if (usable)
		{
			for (int i = 0; i < num; i++)
			{
				int v = i;
				Add(id + i, new Rectangle((int)((float)r.X + (float)i * num2), r.Y - 6, (int)num2, r.Height + 12), () =>
				{
					if (sel != v)
					{
						set(v);
					}
				}).Group = id;
			}
		}
		if (!Vis(r))
		{
			return;
		}
		bool flag = false;
		for (int num3 = 0; num3 < num; num3++)
		{
			if (hover == id + num3)
			{
				flag = true;
			}
		}
		float t = Anim("g" + id, flag ? 1 : 0, r);
		float num4 = Math.Max(0, Math.Min(num - 1, Anim("s" + id, sel, r, spatial: true)));
		float num5 = (usable ? 1f : 0.4f);
		Round(r, 16f, Mix(Page, Mix(Group, GroupHot, t), num5));
		Round(new RectangleF((float)r.X + num4 * num2, r.Y, num2, r.Height), 7f, Mix(Page, Mix(Thumb, ThumbHot, t), num5));
		for (int num6 = 0; num6 < num; num6++)
		{
			Str(labels[num6], 19, (num6 == sel) ? 1 : 0, num6 == sel && usable ? Accent : Dim, new RectangleF((float)r.X + (float)num6 * num2, r.Y - 1, num2, r.Height), center);
		}
	}

	private void DrawProgress(NowPlaying track)
	{
		const int left = 519;
		const int width = 692;
		const int railY = 234;
		Rectangle area = new Rectangle(509, 221, 713, 62);
		bool canSeek = track?.CanSeek == true && track.Duration > 0;
		if (canSeek)
		{
			string key = Lyrics.TrackKey(track);
			Zone zone = Add("seek", new Rectangle(left - 8, 217, width + 16, 40), null);
			zone.Lo = left;
			zone.Hi = left + width;
			zone.Slide = value => seek = value;
			zone.Done = () =>
			{
				NowPlaying now = media.Now;
				if (seek >= 0 && now?.CanSeek == true && Lyrics.TrackKey(now) == key)
					media.Seek(seek * now.Duration);
				seek = -1;
			};
		}

		if (!Vis(area)) return;
		double duration = track?.Duration ?? 0;
		double position = seek >= 0 && canSeek ? seek * duration : track?.Current ?? 0;
		float elapsed = duration > 0 ? (float)(width * Math.Max(0, Math.Min(1, position / duration))) : 0;
		Round(new RectangleF(left, railY, width, 6), 3, Track);
		if (elapsed > 0)
			Round(new RectangleF(left, railY, elapsed, 6), 3, Accent);
		if (canSeek && (hover == "seek" || seek >= 0))
			Dot(left + elapsed, railY + 3, 7, Text);
		Str(track == null ? "—" : Time(position), 17, 1, Dim, new RectangleF(left, 246, 145, 27), near);
		Str(duration > 0 ? Time(duration) : "—", 17, 1, Dim, new RectangleF(1071, 246, 140, 27), far);
	}

	private string MicName()
	{
		if (engine.MicId == "")
		{
			return L.T("Micro Steam Link", "Steam Link mic");
		}
		MicInfo[] mics = engine.Mics;
		foreach (MicInfo micInfo in mics)
		{
			if (micInfo.Id == engine.MicId)
			{
				return (micInfo.Detail != "") ? micInfo.Detail : micInfo.Title;
			}
		}
		return L.T("Débranché", "Unplugged");
	}

	private string DenoiseText(out Color c)
	{
		c = Warn;
		if (!CanDenoise)
		{
			if (!engine.CablePresent)
			{
				return L.T("Nécessite VB-Cable pour le micro Steam Link", "Requires VB-Cable for the Steam Link mic");
			}
			return L.T("Nécessite la sortie par câble virtuel", "Requires the virtual cable output");
		}
		c = Dim;
		if (!engine.Denoise)
		{
			return L.T("Ventilateur, clavier et bruit de fond", "Fans, keyboard and background noise");
		}
		if (engine.DenoiseError != "")
		{
			c = Warn;
			return engine.DenoiseError;
		}
		if (!engine.DenoiseActive)
		{
			return L.T("Démarrage", "Starting");
		}
		c = Green;
		return L.F("FastEnhancer actif · {0} ms dans MixMic", "FastEnhancer on · {0} ms in MixMic", (int)Math.Round(Denoiser.DelayMs));
	}

	private void Denoise(int y)
	{
		string sub = DenoiseText(out var c);
		SwitchRow("denoise", y, 58, L.T("Suppression du bruit", "Noise suppression"), sub, c, engine.Denoise && CanDenoise, CanDenoise, () =>
		{
			engine.Denoise = !engine.Denoise;
		});
	}

	private void DrawMic()
	{
		List<MicInfo> list = new List<MicInfo>();
		MicInfo micInfo = new MicInfo();
		micInfo.Id = "";
		micInfo.Title = L.T("Micro Steam Link (Quest)", "Steam Link mic (Quest)");
		micInfo.Detail = (engine.HeadsetPresent ? L.T("Votre voix arrive par Steam Link", "Your voice arrives through Steam Link") : L.T("Aucun son reçu de Steam Link", "No sound from Steam Link"));
		list.Add(micInfo);
		list.AddRange(engine.Mics);
		if (engine.MicId != "" && !list.Exists((MicInfo m) => m.Id == engine.MicId))
		{
			MicInfo micInfo2 = new MicInfo();
			micInfo2.Id = engine.MicId;
			micInfo2.Title = L.T("Micro choisi", "Chosen mic");
			micInfo2.Detail = L.T("Débranché", "Unplugged");
			list.Add(micInfo2);
		}
		int num = (list.Count + 3 - 1) / 3;
		page = Math.Max(0, Math.Min(page, num - 1));
		Section(L.T("Périphérique d'entrée", "Input device"), 100);
		if (num > 1)
		{
			SmallButton("up", new Rectangle(1107, 94, 48, 44), "up", page > 0, () =>
			{
				page--;
			});
			SmallButton("down", new Rectangle(1163, 94, 48, 44), "down", page < num - 1, () =>
			{
				page++;
			});
		}
		int num2 = 144;
		int num3 = page * 3;
		while (num3 < Math.Min(list.Count, (page + 1) * 3))
		{
			MicInfo micInfo3 = list[num3];
			bool flag = micInfo3.Id == engine.MicId;
			string id = "mic" + num3;
			string mid = micInfo3.Id;
			Rectangle rectangle = new Rectangle(355, num2, 856, 50);
			Add(id, rectangle, () =>
			{
				engine.MicId = mid;
			});
			if (Vis(rectangle))
			{
				float num4 = Anim("r" + micInfo3.Id, flag ? 1 : 0, rectangle);
				float num5 = Hover(id, rectangle);
				Round(rectangle, 16f, Mix(Mix(Button, Hot, num5), Mix(AccentDark, Accent, 0.35f * num5), num4));
				Str(micInfo3.Title, 22, 1, Mix(Text, White, num4), new RectangleF(rectangle.X + 20, num2 - 1, 270f, 50f), near);
				Str(micInfo3.Detail, 18, 1, Mix(Dim, White, num4 * 0.85f), new RectangleF(rectangle.X + 300, num2, flag ? 380 : 530, 50f), near);
				if (flag)
				{
					int num6 = Steps(engine.VoicePeak) / 4;
					for (int num7 = 0; num7 < 12; num7++)
					{
						RectangleF r = new RectangleF(rectangle.Right - 150 + num7 * 11, num2 + 14, 7f, 22f);
						Color c;
						if (num7 >= num6)
						{
							c = Color.FromArgb(60, White);
						}
						else
						{
							c = ((num7 > 9) ? Warn : White);
						}
						Round(r, 2f, c);
					}
				}
			}
			num3++;
			num2 += 58;
		}
		Line(318);
		SliderRow("voice", 334, L.T("Volume du microphone", "Microphone volume"), engine.VoiceVolume, engine.VoicePeak, !engine.VoiceMuted, (float v) =>
		{
			engine.VoiceVolume = v;
		});
		Denoise(402);
		SwitchRow("mute", 474, 44, L.T("Désactiver le micro", "Mute the mic"), "", Dim, engine.VoiceMuted, usable: true, () =>
		{
			engine.VoiceMuted = !engine.VoiceMuted;
		});
		string title = L.T("Sortie par câble virtuel", "Virtual cable output");
		string sub;
		if (engine.CablePresent)
		{
			sub = (engine.Cable ? L.T("Dans VRChat, choisissez « CABLE Output »", "In VRChat, choose “CABLE Output”") : L.T("Pour filtrer le micro Steam Link", "To filter the Steam Link mic"));
		}
		else
		{
			sub = L.T("VB-Cable n'est pas installé", "VB-Cable is not installed");
		}
		SwitchRow("cable", 534, 58, title, sub, engine.UseCable ? Warn : Dim, engine.Cable, engine.CablePresent, () =>
		{
			engine.Cable = !engine.Cable;
		});
	}

	private void VoicePath(Rectangle box)
	{
		if (Vis(box))
		{
			bool voiceThroughApp = engine.VoiceThroughApp;
			double a = Math.Max(0.0, engine.VoiceDelayMs - 20.0 - engine.OutputLatencyMs - (engine.DenoiseActive ? Denoiser.DelayMs : 0.0));
			Round(box, 18f, Sub);
			Str(L.T("Trajet de la voix", "Voice path"), 18, 2, Mix(Page, Text, 0.8f), new RectangleF(box.X + 24, box.Y + 10, 300f, 28f), near);
			Str(voiceThroughApp ? L.F("Latence ajoutée : {0} ms", "Added latency: {0} ms", (int)Math.Round(engine.VoiceDelayMs)) : L.T("Aucune latence ajoutée", "No added latency"), 18, 1, Dim, new RectangleF(box.Right - 384, box.Y + 10, 360f, 28f), far);
			g.FillRectangle(B(Hot), box.X + 30, box.Y + 53, 606, 2);
			Node(box.X + 24, box.Y, MicName(), voiceThroughApp ? "20 ms" : L.T("Entrée", "Input"), on: true);
			Node(box.X + 226, box.Y, engine.DenoiseActive ? L.T("Bruit supprimé", "Noise removed") : L.T("Sans filtre", "No filter"), engine.DenoiseActive ? ((int)Math.Round(Denoiser.DelayMs) + " ms") : "", engine.DenoiseActive);
			Node(box.X + 428, box.Y, engine.Enabled ? L.T("Voix et musique", "Voice and music") : L.T("Entrée", "Input"),voiceThroughApp ? ((int)Math.Round(a) + " ms") : "", voiceThroughApp || engine.Enabled);
			Node(box.X + 630, box.Y, engine.UseCable ? "CABLE Output" : "Steam Streaming Mic", voiceThroughApp ? ((int)Math.Round(engine.OutputLatencyMs) + " ms" + ((engine.OutputPeriodMs < 9.0) ? L.T(", faible latence", ", low latency") : "")) : L.T("Micro de VRChat", "VRChat mic"), engine.MicFound);
		}
	}

	private void Node(float x, float top, string title, string sub, bool on)
	{
		Dot(x + 7f, top + 54f, 9f, Sub);
		Dot(x + 7f, top + 54f, 6.5f, on ? Accent : Hex("586170"));
		Str(title, 19, 1, on ? Text : Dim, new RectangleF(x, top + 66f, 190f, 28f), near);
		Str(sub, 16, 1, Dim, new RectangleF(x, top + 92f, 190f, 24f), near);
	}

	private void DrawLoad()
	{
		if (!Vis(new Rectangle(355, 100, 856, 600)))
		{
			return;
		}
		BigGraph(new Rectangle(355, 100, 420, 204), L.T("Processeur", "CPU"), L.F("{0} threads", "{0} threads", Environment.ProcessorCount), perf.CpuNow, perf.Cpu, Accent);
		BigGraph(new Rectangle(791, 100, 420, 204), "GPU", perf.GpuName, perf.GpuNow, perf.Gpu, Green);
		Rectangle rectangle = new Rectangle(355, 320, 420, 158);
		Round(rectangle, 18f, Sub);
		Str(L.T("Par thread", "Per thread"), 17, 1, Dim, new RectangleF(rectangle.X + 22, rectangle.Y + 10, 200f, 26f), near);
		int num = perf.Cores.Length;
		float num2 = 376f / (float)num;
		float width = Math.Max(3f, num2 - 6f);
		for (int i = 0; i < num; i++)
		{
			float x = (float)(rectangle.X + 22) + (float)i * num2;
			float num3 = perf.Cores[i];
			float num4 = 54f * num3 / 100f;
			g.FillRectangle(B(Track), x, rectangle.Y + 42, width, 54f);
			if (num4 > 0.5f)
			{
				g.FillRectangle(B(Heat(num3, Accent)), x, (float)(rectangle.Y + 96) - num4, width, num4);
			}
		}
		Str(L.T("Mémoire", "Memory"), 17, 1, Dim, new RectangleF(rectangle.X + 22, rectangle.Y + 108, 120f, 26f), near);
		Str(L.F("{0} / {1} Go", "{0} / {1} GB", perf.RamUsedGo.ToString("0.0"), perf.RamTotalGo.ToString("0.0")), 17, 1, Text, new RectangleF(rectangle.Right - 222, rectangle.Y + 108, 200f, 26f), far);
		Meter(rectangle.X + 22, rectangle.Y + 138, 376f, perf.RamPct, Heat(perf.RamPct, Accent));
		Rectangle rectangle2 = new Rectangle(791, 320, 420, 158);
		Round(rectangle2, 18f, Sub);
		string[] array = new string[4]
		{
			"3D",
			L.T("Encodage", "Encode"),
			L.T("Décodage", "Decode"),
			L.T("Copie", "Copy")
		};
		float[] array2 = new float[4] { perf.Gpu3D, perf.Encode, perf.Decode, perf.Copy };
		for (int j = 0; j < 4; j++)
		{
			float num5 = rectangle2.X + 22 + j % 2 * 200;
			float num6 = rectangle2.Y + 10 + j / 2 * 48;
			Str(array[j], 17, 1, Dim, new RectangleF(num5, num6, 110f, 26f), near);
			Str((int)Math.Round(array2[j]) + " %", 17, 1, Text, new RectangleF(num5 + 90f, num6, 86f, 26f), far);
			Meter(num5, num6 + 29f, 176f, array2[j], Heat(array2[j], Green));
		}
		float pct = ((perf.VramTotalGo > 0.0) ? ((float)(perf.VramUsedGo / perf.VramTotalGo * 100.0)) : 0f);
		Str("VRAM " + L.F("{0} / {1} Go", "{0} / {1} GB", perf.VramUsedGo.ToString("0.0"), perf.VramTotalGo.ToString("0.0")), 17, 1, Dim, new RectangleF(rectangle2.X + 22, rectangle2.Y + 108, 200f, 26f), near);
		Meter(rectangle2.X + 22, rectangle2.Y + 138, 176f, pct, Heat(pct, Green));
		if (perf.Temperature > 0f)
		{
			Str(perf.Temperature.ToString("0") + " °C", 22, 1, White, new RectangleF(rectangle2.X + 222, rectangle2.Y + 112, 70f, 34f), near);
			Str(L.F("{0} % puissance", "{0}% power", perf.Power.ToString("0")), 16, 1, Dim, new RectangleF(rectangle2.Right - 132, rectangle2.Y + 114, 110f, 30f), far);
		}
		Rectangle rectangle3 = new Rectangle(355, 494, 856, 204);
		Round(rectangle3, 18f, Sub);
		Str(L.T("Application", "App"), 17, 1, Dim, new RectangleF(rectangle3.X + 22, rectangle3.Y + 10, 160f, 28f), near);
		Str(L.T("Processeur", "CPU"), 17, 1, Dim, new RectangleF(rectangle3.X + 190, rectangle3.Y + 10, 200f, 28f), near);
		Str(L.T("Mémoire", "Memory"), 17, 1, Dim, new RectangleF(rectangle3.Right - 182, rectangle3.Y + 10, 160f, 28f), far);
		ProcRow[] rows = perf.Rows;
		for (int k = 0; k < rows.Length; k++)
		{
			float num7 = rectangle3.Y + 42 + k * 39;
			ProcRow procRow = rows[k];
			Str(procRow.Name, 20, 1, procRow.Running ? Text : Mix(Sub, Dim, 0.6f), new RectangleF(rectangle3.X + 22, num7, 160f, 34f), near);
			if (!procRow.Running)
			{
				Str(L.T("Fermé", "Closed"), 18, 1, Mix(Sub, Dim, 0.6f), new RectangleF(rectangle3.X + 190, num7, 200f, 34f), near);
				continue;
			}
			Meter(rectangle3.X + 190, num7 + 14f, 380f, procRow.Cpu, Accent);
			Str(procRow.Cpu.ToString("0.0") + " %", 18, 1, Text, new RectangleF(rectangle3.X + 580, num7, 84f, 34f), far);
			Str((procRow.RamMo >= 1024.0) ? L.F("{0} Go", "{0} GB", (procRow.RamMo / 1024.0).ToString("0.0")) : L.F("{0} Mo", "{0} MB", procRow.RamMo.ToString("0")), 18, 1, Text, new RectangleF(rectangle3.Right - 182, num7, 160f, 34f), far);
		}
		if (rows.Length == 0)
		{
			Str(L.T("Première mesure", "First reading"), 18, 1, Dim, new RectangleF(rectangle3.X + 22, rectangle3.Y + 70, 400f, 36f), near);
		}
	}

	private void BigGraph(Rectangle r, string title, string sub, float now, float[] data, Color c)
	{
		Round(r, 18f, Sub);
		Str(title, 20, 1, Text, new RectangleF(r.X + 22, r.Y + 12, 240f, 30f), near);
		Str(sub, 16, 1, Dim, new RectangleF(r.X + 22, r.Y + 41, 240f, 24f), near);
		Str((int)Math.Round(now) + " %", 36, 3, White, new RectangleF(r.Right - 162, r.Y + 12, 140f, 50f), far);
		Graph(new Rectangle(r.X + 22, r.Y + 76, r.Width - 44, 112), data, c);
	}

	private void DrawSettings()
	{
		if (wristSettings)
		{
			DrawWristSettings();
			return;
		}
		if (appearance)
		{
			DrawAppearance();
			return;
		}
		if (langPicker)
		{
			DrawLanguages();
			return;
		}
		ButtonRow("appearance", 96, 58, L.T("Apparence", "Appearance"), L.T("Palette, animations et placement au poignet", "Colors, motion and wrist placement"), ExpressiveTheme.Name(Settings.Theme), () =>
		{
			appearance = true;
		});
		ButtonRow("lang", 164, 58, L.T("Langue", "Language"), (Settings.Lang == "") ? L.T("Celle de Windows", "Same as Windows") : L.T("Choisie à la main", "Chosen manually"), L.Name(L.Code), () =>
		{
			langPicker = true;
		});
		Line(232);
		Section("Windows", 244);
		SwitchRow("startup", 276, 58, L.T("Démarrer avec Windows", "Start with Windows"), L.T("Démarre réduit dans la zone de notification", "Starts minimized in the notification area"), Dim, StartWithWindows, usable: true, () =>
		{
			if (SetStartup != null)
			{
				SetStartup(!StartWithWindows);
			}
		});
		SwitchRow("tray", 338, 58, L.T("Fermer dans la zone de notification", "Close to the notification area"), Settings.CloseToTray ? L.T("Le bouton Fermer garde MixMic actif ; Quitter depuis son icône", "Close keeps MixMic running; quit from its icon") : L.T("Le bouton Fermer quitte MixMic", "Close quits MixMic"), Dim, Settings.CloseToTray, usable: true, () =>
		{
			Settings.CloseToTray = !Settings.CloseToTray;
		});
		Line(406);
		Section("SteamVR", 416);
		SwitchRow("auto", 448, 58, L.T("Lancer au démarrage de SteamVR", "Launch with SteamVR"), vr.Connected ? L.T("S'ouvre et se ferme avec SteamVR", "Opens and closes with SteamVR") : L.T("Disponible quand SteamVR est lancé", "Available when SteamVR is running"), Dim, Auto, vr.Connected, () =>
		{
			vr.SetAutoLaunch(!Auto);
			Auto = vr.AutoLaunch;
		});
		Line(514);
		Section("VRChat", 524);
		Label(554, 58, "Noise Suppression", NoiseSuppression ? L.T("À désactiver dans VRChat, sinon la musique est filtrée", "Turn it off in VRChat, or the music gets filtered") : L.T("La musique ne sera pas filtrée", "The music won't be filtered"), Dim, usable: true);
		if (Vis(new Rectangle(867, 554, 344, 58)))
		{
			Str(NoiseSuppression ? L.T("Activée", "On") : L.T("Désactivée", "Off"), 22, 1, NoiseSuppression ? Warn : Green, new RectangleF(867f, 554f, 344f, 56f), far);
		}
		Label(616, 58, "Microphone", L.T("À choisir une seule fois dans VRChat", "Choose it once in VRChat"), Dim, usable: true);
		if (Vis(new Rectangle(867, 616, 344, 58)))
		{
			Str(engine.UseCable ? "CABLE Output" : "Steam Streaming Microphone", 20, 1, Text, new RectangleF(867f, 616f, 344f, 56f), far);
		}
	}

	private void DrawAppearance()
	{
		Section(L.T("Apparence", "Appearance"), 100);
		SmallButton("appearanceBack", new Rectangle(1163, 94, 48, 44), "back", true, () =>
		{
			appearance = false;
			Redraw();
		});
		Str(L.T("La palette est partagée entre Windows et le lecteur VR.", "Windows and the VR player share this palette."),
			17, 1, Dim, new RectangleF(355, 138, 820, 28), near);
		for (int i = 0; i < ExpressiveTheme.Keys.Length; i++)
		{
			string key = ExpressiveTheme.Keys[i];
			ExpressiveTheme palette = ExpressiveTheme.Get(key);
			Rectangle tile = new Rectangle(355 + i * 172, 180, 160, 76);
			Add("palette" + key, tile, () => { Settings.Theme = key; Redraw(); });
			bool selected = Settings.Theme == key;
			if (Vis(tile))
			{
				Round(tile, 22, selected ? Mix(palette.Container, palette.Accent, 0.22f) : Button);
				Dot(tile.X + 26, tile.Y + 24, 10, palette.Accent);
				Dot(tile.X + 46, tile.Y + 24, 8, palette.Alternate);
				Str(ExpressiveTheme.Name(key), 19, selected ? 2 : 1, selected ? Accent : Text,
					new RectangleF(tile.X + 16, tile.Y + 39, tile.Width - 32, 29), near);
			}
		}
		Section(L.T("Couleur personnalisée", "Custom color"), 272);
		Color seed = ExpressiveTheme.ParseSeed(Settings.CustomColor);
		DrawColorSlider("red", 308, "R", seed.R);
		DrawColorSlider("green", 365, "G", seed.G);
		DrawColorSlider("blue", 422, "B", seed.B);
		Line(486);
		SwitchRow("motion", 498, 58, L.T("Réduire les animations", "Reduce motion"),
			L.T("Désactive les transitions de l’interface et du lecteur VR", "Disables interface and VR player transitions"),
			Dim, Settings.ReduceMotion, true, () => { Settings.ReduceMotion = !Settings.ReduceMotion; });
		ButtonRow("wristSettings", 570, 58, L.T("Placement au poignet", "Wrist placement"),
			L.T("Régler chaque poignet dans SteamVR", "Adjust each wrist in SteamVR"),
			L.T("Régler", "Adjust"), () => { wristSettings = true; Redraw(); });
	}

	internal void PreviewAppearance(bool placement)
	{
		SetTab(7);
		appearance = true;
		wristSettings = placement;
		Redraw();
	}

	private void DrawColorSlider(string id, int y, string label, byte channel)
	{
		float value = channel / 255f;
		SliderRow(id, y, label, value, value, true, v =>
		{
			// Read the other channels at the time of the drag.
			Color current = ExpressiveTheme.ParseSeed(Settings.CustomColor);
			int n = Math.Max(0, Math.Min(255, (int)Math.Round(v * 255)));
			Color next = id == "red" ? Color.FromArgb(n, current.G, current.B)
				: id == "green" ? Color.FromArgb(current.R, n, current.B) : Color.FromArgb(current.R, current.G, n);
			Settings.CustomColor = "#" + next.R.ToString("X2") + next.G.ToString("X2") + next.B.ToString("X2");
			Settings.Theme = "custom";
		}, channel.ToString());
	}

	private void DrawWristSettings()
	{
		Section(L.T("Placement au poignet", "Wrist placement"), 100);
		SmallButton("wristBack", new Rectangle(1163, 94, 48, 44), "back", true, () =>
		{
			wristSettings = false;
			Redraw();
		});
		Label(142, 52, L.T("Poignet", "Wrist"), "", Dim, true);
		Segment("wristHand", new Rectangle(867, 146, 344, 44), L.T("Gauche", "Left"), L.T("Droite", "Right"),
			!leftPlacement, true, () => { leftPlacement = !leftPlacement; Redraw(); });
		WristPlacement p = leftPlacement ? Settings.WristLeft : Settings.WristRight;
		PlacementSlider("px", 202, "X", p.X, -0.2f, 0.2f, v => p.X = v, "0.000", " m");
		PlacementSlider("py", 258, "Y", p.Y, -0.2f, 0.2f, v => p.Y = v, "0.000", " m");
		PlacementSlider("pz", 314, "Z", p.Z, -0.2f, 0.2f, v => p.Z = v, "0.000", " m");
		PlacementSlider("pitch", 370, L.T("Inclinaison", "Pitch"), p.Pitch, -180, 180, v => p.Pitch = v, "0", "°");
		PlacementSlider("yaw", 426, L.T("Rotation", "Yaw"), p.Yaw, -180, 180, v => p.Yaw = v, "0", "°");
		PlacementSlider("roll", 482, L.T("Roulis", "Roll"), p.Roll, -180, 180, v => p.Roll = v, "0", "°");
		PlacementSlider("scale", 538, L.T("Taille", "Size"), p.Scale, 0.75f, 1.5f, v => p.Scale = v, "0.00", " ×");
		Label(608, 58, L.T("Réglage du poignet", "Wrist controls"),
			L.T("Réinitialiser ou ajuster dans SteamVR", "Reset or adjust in SteamVR"), Dim, true);
		Action reset = () =>
			{
				if (leftPlacement) Settings.WristLeft = WristPlacement.Default;
				else Settings.WristRight = WristPlacement.Default;
				Redraw();
			};
		Rectangle resetButton = new Rectangle(867, 615, 160, 44);
		Rectangle vrButton = new Rectangle(1039, 615, 172, 44);
		Add("resetWrist", resetButton, reset);
		if (vr.Connected && CalibrateWrist != null)
			Add("calibrateWrist", vrButton, () => CalibrateWrist(leftPlacement ? 1 : 2));
		if (Vis(resetButton))
		{
			Round(resetButton, 18, Mix(Button, Hot, Hover("resetWrist", resetButton)));
			Str(L.T("Réinitialiser", "Reset"), 18, 1, Text, resetButton, center);
		}
		if (Vis(vrButton))
		{
			bool available = vr.Connected && CalibrateWrist != null;
			Round(vrButton, 18, available ? Accent : Button);
			Str(L.T("Ajuster en VR", "Adjust in VR"), 18, 1,
				available ? ExpressiveTheme.Current.OnAccent : Dim, vrButton, center);
		}
	}

	private void PlacementSlider(string id, int y, string label, float value, float min, float max,
		Action<float> set, string format, string unit)
	{
		float normalized = (value - min) / (max - min);
		SliderRow(id, y, label, normalized, normalized, true, v => set(min + v * (max - min)),
			value.ToString(format, System.Globalization.CultureInfo.InvariantCulture) + unit);
	}

	private void DrawAbout()
	{
		Section(L.T("Mises à jour", "Updates"), 100);
		SwitchRow("updates", 136, 58, L.T("Vérifier automatiquement", "Check automatically"), L.T("Une fois par jour sur GitHub ; rien ne s'installe sans votre accord", "Once a day on GitHub; nothing installs without your OK"), Dim, Settings.Updates, usable: true, () =>
		{
			Settings.Updates = !Settings.Updates;
		});
		DrawUpdate(204);
		Line(276);
		Section(L.T("Projet", "Project"), 292);
		Updater updater = Updater;
		string page = ((updater != null && updater.State == 3) ? updater.Page : "https://github.com/meozlepetitdev/MixMic");
		ButtonRow("github", 328, 58, L.T("Code source, versions et aide", "Source code, releases and help"), "https://github.com/meozlepetitdev/MixMic".Replace("https://", ""), L.T("OUVRIR", "OPEN"), () =>
		{
			try
			{
				Process.Start(page);
			}
			catch (Exception)
			{
			}
		});
		Rectangle rectangle = new Rectangle(355, 408, 856, 104);
		if (Vis(rectangle))
		{
			Round(rectangle, 18f, Sub);
			Str(L.T("Paroles : LRCLIB  ·  Suppression du bruit : FastEnhancer  ·  Licence MIT", "Lyrics: LRCLIB  ·  Noise suppression: FastEnhancer  ·  MIT License"), 17, 1, Dim, new RectangleF(rectangle.X + 22, rectangle.Y + 14, 812f, 30f), near);
			Str(L.T("MixMic n'est affilié ni à Valve, ni à VRChat, ni à Spotify.", "MixMic is not affiliated with Valve, VRChat or Spotify."), 17, 1, Dim, new RectangleF(rectangle.X + 22, rectangle.Y + 44, 812f, 30f), near);
			Str(L.T("Traductions faites par une IA : les corrections sont les bienvenues sur GitHub.", "Translations were made by an AI: corrections are welcome on GitHub."), 17, 1, Dim, new RectangleF(rectangle.X + 22, rectangle.Y + 74, 812f, 30f), near);
		}
	}

	private void DrawUpdate(int y)
	{
		Updater updater = Updater;
		if (updater == null)
		{
			Label(y, 58, L.F("Version installée : {0}", "Installed version: {0}", Version), "", Dim, usable: true);
			return;
		}
		string sub = "";
		string text = null;
		Action action = null;
		Color subColor = Dim;
		string title;
		switch (updater.State)
		{
		case 1:
			title = L.T("Recherche d'une nouvelle version…", "Looking for a new version…");
			break;
		case 2:
			title = L.T("MixMic est à jour", "MixMic is up to date");
			sub = L.F("Version {0}", "Version {0}", Version);
			text = L.T("VÉRIFIER", "CHECK");
			action = updater.Check;
			break;
		case 3:
			title = L.F("Version {0} disponible", "Version {0} available", updater.Latest);
			subColor = Green;
			sub = L.F("{0:0.0} Mo · MixMic redémarrera tout seul", "{0:0.0} MB · MixMic will restart by itself", (double)updater.Size / 1048576.0);
			text = L.T("INSTALLER", "INSTALL");
			action = updater.Download;
			break;
		case 4:
			title = L.F("Téléchargement… {0} %", "Downloading… {0}%", (int)(updater.Progress * 100f));
			sub = L.T("Vérification de l'archive ensuite", "The archive is checked next");
			break;
		case 5:
			title = L.T("Installation…", "Installing…");
			break;
		case 6:
			title = L.T("Mise à jour impossible", "Update failed");
			sub = updater.Error;
			subColor = Warn;
			text = L.T("RÉESSAYER", "RETRY");
			action = updater.Check;
			break;
		default:
			title = L.F("Version installée : {0}", "Installed version: {0}", Version);
			sub = L.T("Pas encore vérifié", "Not checked yet");
			text = L.T("VÉRIFIER", "CHECK");
			action = updater.Check;
			break;
		}
		if (text == null)
		{
			Label(y, 58, title, sub, subColor, usable: true);
			return;
		}
		Label(y, 58, title, sub, subColor, usable: true);
		Rectangle rectangle = new Rectangle(867, y + 7, 344, 44);
		Action a = action;
		Add("update", rectangle, () =>
		{
			a();
		});
		if (Vis(rectangle))
		{
			bool flag = Hover("update", rectangle) > 0f;
			Round(rectangle, 16f, (updater.State == 3) ? Mix(AccentDark, Accent, flag ? 1 : 0) : Mix(Button, Hot, flag ? 1 : 0));
			Str(text, 19, 1, (updater.State == 3) ? White : Text, new RectangleF(rectangle.X, rectangle.Y - 1, rectangle.Width, rectangle.Height), center);
		}
	}

	private void DrawLanguages()
	{
		Section(L.T("Langue", "Language"), 100);
		SmallButton("langback", new Rectangle(1163, 94, 48, 44), "back", usable: true, () =>
		{
			langPicker = false;
		});
		if (Vis(new Rectangle(355, 138, 856, 28)))
		{
			Str(L.T("MixMic redémarre pour changer de langue.", "MixMic restarts to switch language."), 17, 1, Dim, new RectangleF(355f, 138f, 736f, 28f), near);
		}
		string[] array = new string[L.Codes.Length + 1];
		array[0] = "";
		Array.Copy(L.Codes, 0, array, 1, L.Codes.Length);
		for (int num = 0; num < array.Length; num++)
		{
			string code = array[num];
			string id = "lang_" + ((code == "") ? "auto" : code);
			Rectangle rectangle = new Rectangle(355 + num % 3 * 290, 180 + num / 3 * 58, 276, 48);
			bool flag = Settings.Lang == code;
			Add(id, rectangle, () =>
			{
				langPicker = false;
				if (code != Settings.Lang && SetLanguage != null)
				{
					SetLanguage(code);
				}
				Redraw();
			});
			if (Vis(rectangle))
			{
				float t = Hover(id, rectangle);
				Round(rectangle, 16f, flag ? Mix(Accent, White, t * 0.12f) : Mix(Button, Hot, t));
				Str((code == "") ? L.F("Windows ({0})", "Windows ({0})", L.Name(L.FromWindows())) : L.Name(code), 20, 1, flag ? ExpressiveTheme.Current.OnAccent : Text, new RectangleF(rectangle.X + 18, rectangle.Y - 1, rectangle.Width - 36, rectangle.Height), near);
			}
		}
	}

	private void DrawLatency()
	{
		string sub;
		if (engine.UseCable)
		{
			if (engine.LowLatency)
			{
				if (engine.FastBroken)
				{
					sub = L.T("Instable sur ce PC : repassée en mode normal", "Unstable on this PC: back to normal mode");
				}
				else
				{
					sub = ((engine.OutputPeriodMs < 9.0) ? L.T("Active : blocs de 2,7 ms. Si la voix grésille, choisissez Non", "On: 2.7 ms blocks. If your voice crackles, choose No") : L.T("Démarrage", "Starting"));
				}
			}
			else
			{
				sub = L.T("Désactivée : sortie par blocs de 10 ms", "Off: output in 10 ms blocks");
			}
		}
		else
		{
			sub = L.T("Pour la sortie par câble virtuel", "For the virtual cable output");
		}
		SwitchRow("lowlat", 96, 58, L.T("Sortie faible latence", "Low-latency output"), sub, engine.FastBroken ? Warn : Dim, engine.LowLatency, engine.UseCable, () =>
		{
			engine.LowLatency = !engine.LowLatency;
			engine.ResetFast();
		});
		Label(166, 58, L.T("Sortie audio de Windows", "Windows audio output"), OutputBluetooth ? L.T("Bluetooth : environ 200 ms de retard sur le son", "Bluetooth: about 200 ms of audio delay") : L.T("Pas de retard Bluetooth", "No Bluetooth delay"), OutputBluetooth ? Warn : Dim, usable: true);
		if (Vis(new Rectangle(867, 166, 344, 58)))
		{
			Str(DeviceTitle(OutputName), 20, 1, Text, new RectangleF(867f, 166f, 344f, 56f), far);
		}
		if (CableBuffer > 0)
		{
			Label(236, 58, L.T("Tampon de VB-Cable", "VB-Cable buffer"), (CableBuffer > 1024) ? L.T("1024 conseillé, dans le panneau VB-Cable", "1024 recommended, in the VB-Cable panel") : L.T("Réglage déjà bas", "Already low"), (CableBuffer > 1024) ? Warn : Dim, usable: true);
			if (Vis(new Rectangle(867, 236, 344, 58)))
			{
				Str(L.F("{0} échantillons ({1} ms)", "{0} samples ({1} ms)", CableBuffer, Math.Round((double)CableBuffer / 48.0)), 20, 1, Text, new RectangleF(867f, 236f, 344f, 56f), far);
			}
		}
		VoicePath(new Rectangle(355, 316, 856, 122));
		if (Vis(new Rectangle(355, 452, 856, 28)))
		{
			Str(L.T("Sans filtre, « Steam Streaming Microphone » dans VRChat donne la latence la plus basse.", "Without the filter, “Steam Streaming Microphone” in VRChat gives the lowest latency."), 17, 1, Dim, new RectangleF(355f, 452f, 856f, 28f), near);
		}
	}

	private void DrawAsk()
	{
		building.Clear();
		Rectangle rectangle = new Rectangle(453, 235, 660, 250);
		Rectangle rectangle2 = new Rectangle(rectangle.Right - 32 - 170, rectangle.Bottom - 32 - 48, 170, 48);
		Rectangle rectangle3 = new Rectangle(rectangle2.X - 14 - 170, rectangle2.Y, 170, 48);
		Add("askno", rectangle3, () =>
		{
			Answer(on: false);
		});
		Add("askyes", rectangle2, () =>
		{
			Answer(on: true);
		});
		g.FillRectangle(B(Color.FromArgb(200, 4, 7, 10)), Full);
		Round(rectangle, 18f, SideBg);
		Str(L.T("Démarrer MixMic avec Windows ?", "Start MixMic with Windows?"), 26, 2, White, new RectangleF(rectangle.X + 32, rectangle.Y + 30, rectangle.Width - 64, 40f), near);
		Str(L.T("Il se lancera réduit près de l'horloge, prêt pour SteamVR.", "It will start minimized next to the clock, ready for SteamVR."), 19, 1, Dim, new RectangleF(rectangle.X + 32, rectangle.Y + 86, rectangle.Width - 64, 30f), near);
		Str(L.T("Vous pourrez changer d'avis dans Paramètres.", "You can change this later in Settings."), 19, 1, Dim, new RectangleF(rectangle.X + 32, rectangle.Y + 116, rectangle.Width - 64, 30f), near);
		Round(rectangle3, 7f, Mix(Hot, ThumbHot, Hover("askno", rectangle3)));
		Str(L.T("NON", "NO"), 19, 1, Text, new RectangleF(rectangle3.X, rectangle3.Y - 1, rectangle3.Width, rectangle3.Height), center);
		Round(rectangle2, 10f, Mix(Accent, White, Hover("askyes", rectangle2) * 0.2f));
		Str(L.T("OUI", "YES"), 19, 2, Page, new RectangleF(rectangle2.X, rectangle2.Y - 1, rectangle2.Width, rectangle2.Height), center);
	}

	private void Answer(bool on)
	{
		AskStartup = false;
		Settings.StartupAsked = true;
		if (SetStartup != null)
		{
			SetStartup(on);
		}
		Redraw();
	}

	public static Bitmap Icon(int s, bool bar)
	{
		Bitmap bitmap = new Bitmap(s, s);
		using Graphics graphics = Graphics.FromImage(bitmap);
		using Pen pen = new Pen(White, (float)s * 0.06f);
		using GraphicsPath graphicsPath = RoundPath(new RectangleF(0f, 0f, s, s), (float)s * 0.2f);
		using LinearGradientBrush brush = new LinearGradientBrush(new Rectangle(-1, -1, s + 2, s + 2), Accent, AccentDark, 45f);
		using GraphicsPath graphicsPath2 = RoundPath(new RectangleF((float)s * 0.38f, (float)s * 0.14f, (float)s * 0.24f, (float)s * 0.42f), (float)s * 0.12f);
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		if (!bar)
		{
			graphics.FillPath(brush, graphicsPath);
		}
		LineCap startCap = (pen.EndCap = LineCap.Round);
		pen.StartCap = startCap;
		graphics.FillPath(Brushes.White, graphicsPath2);
		graphics.DrawArc(pen, (float)s * 0.27f, (float)s * 0.28f, (float)s * 0.46f, (float)s * 0.42f, 8f, 164f);
		graphics.DrawLine(pen, (float)s * 0.5f, (float)s * 0.71f, (float)s * 0.5f, (float)s * 0.85f);
		return bitmap;
	}
}
