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

	internal static readonly Color Page = Hex("0a0f14");

	internal static readonly Color SideBg = Hex("22272b");

	internal static readonly Color Button = Hex("23262e");

	internal static readonly Color Hot = Hex("3d4450");

	internal static readonly Color Text = Hex("dee2e5");

	internal static readonly Color White = Color.White;

	internal static readonly Color Dim = Hex("8b929a");

	internal static readonly Color SideText = Hex("c8c8c8");

	internal static readonly Color BlueA = Hex("3a9aed");

	internal static readonly Color BlueB = Hex("245fcf");

	internal static readonly Color Glow = Hex("88ccf1");

	internal static readonly Color Green = Hex("2ead8c");

	internal static readonly Color Warn = Hex("d8b93a");

	internal static readonly Color Group = Hex("1f242c");

	internal static readonly Color GroupHot = Hex("222b37");

	internal static readonly Color Thumb = Hex("343945");

	internal static readonly Color ThumbHot = Hex("4a5362");

	internal static readonly Color Sub = Hex("15191f");

	internal static readonly Color Rule = Hex("171b21");

	internal static readonly Color Track = Hex("2f3540");

	private readonly Engine engine;

	private readonly Vr vr;

	private readonly Media media;

	private readonly Perf perf;

	private readonly Dictionary<string, float> anim = new Dictionary<string, float>();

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

	public bool PreviewWanted;

	public bool OutputBluetooth;

	public bool StartWithWindows;

	public Action<bool> SetStartup;

	public int EqTarget;

	private int srcPage;

	private int outPage;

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
		new int[3] { 0, 1, 3 },
		new int[1] { 8 },
		new int[1] { 2 },
		new int[3] { 4, 10, 5 },
		new int[3] { 7, 6, 9 }
	};

	public Lyrics Lyrics;

	private static readonly Rectangle LyricsBox = new Rectangle(355, 96, 856, 384);

	private static readonly int[][] Voices = new int[8][]
	{
		new int[3] { -5, -14, 0 },
		new int[3] { 5, 15, 0 },
		new int[3] { 7, 25, 0 },
		new int[3] { -10, -25, 0 },
		new int[3] { -12, -30, 0 },
		new int[3] { 12, 20, 0 },
		new int[3] { 0, 0, 1 },
		new int[3] { 3, 10, 1 }
	};

	private static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);

	public Updater Updater;

	public Action<string> SetLanguage;

	private bool langPicker;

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
					Pick("Segoe UI Variable Text Semiligh", "Segoe UI Semilight"),
					Pick("Segoe UI Variable Text", "Segoe UI"),
					Pick("Segoe UI Variable Text Semibold", "Segoe UI Semibold"),
					Pick("Segoe UI Variable Display Semil", "Segoe UI Semilight")
				}, 
			};
		}
	}

	private bool IsSpotify => string.Equals(engine.SourceApp, "Spotify", StringComparison.OrdinalIgnoreCase);

	private bool Controls
	{
		get
		{
			if (media.Now == null)
			{
				return IsSpotify;
			}
			return true;
		}
	}

	private static float EqCol => 77.2f;

	private Equalizer TargetEq
	{
		get
		{
			if (EqTarget != 0)
			{
				return engine.ListenEq;
			}
			return engine.Eq;
		}
	}

	private LyricsSet ShownLyrics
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
		if (t != 10)
		{
			engine.MonitorVoice = false;
		}
		if (t != 2)
		{
			PreviewWanted = false;
		}
		tab = t;
		langPicker = false;
		live.Clear();
		Redraw();
		switch (t)
		{
		case 0:
			Watch(new Rectangle(863, 457, 352, 62), () => Steps(engine.Enabled ? (engine.Peak * engine.Volume) : 0f) + 100 * (int)(engine.Volume * 400f));
			Watch(new Rectangle(863, 575, 352, 62), () => (int)(engine.DuckAmount * 400f));
			Watch(new Rectangle(530, 222, 690, 60), () =>
			{
				NowPlaying now = media.Now;
				return (now != null) ? ((int)(now.Current * 2.0) * 31 + (int)(seek * 2000f)) : (-1);
			});
			break;
		case 1:
			Watch(new Rectangle(1041, 144, 170, 336), () => Steps(engine.Peak) / 4);
			break;
		case 2:
			Watch(new Rectangle(355, 232, 856, 372), EqHash);
			break;
		case 3:
			Watch(new Rectangle(863, 161, 352, 62), () => Steps(engine.ListenPeak) + 100 * (int)(engine.ListenVolume * 400f));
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
			.Append((now == null) ? "" : (now.Title + now.Artist + now.Playing + now.Duration))
			.Append(cover?.GetHashCode() ?? 0)
			.Append(RoundCorners)
			.Append(engine.Eq.Enabled)
			.Append(PresetName(engine.Eq))
			.Append(engine.ListenEq.Enabled)
			.Append(PresetName(engine.ListenEq))
			.Append(EqTarget)
			.Append(PreviewWanted)
			.Append(engine.Preview)
			.Append(engine.LowLatency)
			.Append(engine.FastBroken)
			.Append(OutputName)
			.Append(OutputBluetooth)
			.Append(CableBuffer)
			.Append(StartWithWindows)
			.Append(Settings.CloseToTray)
			.Append(engine.SourceApp)
			.Append(engine.Listen)
			.Append(engine.ListenActive)
			.Append(engine.ListenOpen)
			.Append(engine.ListenDevice)
			.Append(srcPage)
			.Append(outPage)
			.Append(engine.SourceConflict)
			.Append(engine.AiVoiceOn)
			.Append(engine.AiActive)
			.Append(engine.AiError)
			.Append(Settings.Lyrics)
			.Append(Settings.Wrist)
			.Append(vr.Connected);
		LyricsSet shownLyrics = ShownLyrics;
		if (shownLyrics != null)
		{
			stringBuilder.Append(shownLyrics.Key).Append(shownLyrics.State).Append(shownLyrics.Error);
		}
		stringBuilder.Append(Settings.Updates).Append(Settings.Lang).Append(langPicker);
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
		string[] outputs = engine.Outputs;
		foreach (string value in outputs)
		{
			stringBuilder.Append(value);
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

	private float Anim(string key, float target, Rectangle r)
	{
		if (!anim.TryGetValue(key, out var value))
		{
			value = target;
		}
		value += (target - value) * 0.4f;
		if (Math.Abs(target - value) < 0.015f)
		{
			value = target;
		}
		else
		{
			r.Inflate(8, 8);
			next.Add(Rectangle.Intersect(r, Full));
		}
		anim[key] = value;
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

	private void BlueBar(RectangleF full, float width, float rad)
	{
		if (width < 1f)
		{
			return;
		}
		using LinearGradientBrush brush = new LinearGradientBrush(new RectangleF(full.X - 1f, full.Y, full.Width + 2f, full.Height), BlueB, BlueA, 0f);
		Shape(path, new RectangleF(full.X, full.Y, width, full.Height), rad);
		g.FillPath(brush, path);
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

	private void Heading(string s, int y)
	{
		if (Vis(new Rectangle(355, y, 856, 40)))
		{
			Str(s, 26, 2, Mix(Page, Text, 0.8f), new RectangleF(355f, y, 736f, 40f), near);
		}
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
			float num = Anim("s" + id, second ? 1 : 0, r);
			float num2 = (usable ? 1f : 0.4f);
			int px = ((r.Height >= 44) ? 22 : 19);
			Round(r, 7f, Mix(Page, Mix(Group, GroupHot, t), num2));
			Round(new RectangleF((float)r.X + num * (float)r.Width / 2f, r.Y, r.Width / 2, r.Height), 7f, Mix(Page, Mix(Thumb, ThumbHot, t), num2));
			Str(a, px, (!second) ? 1 : 0, Mix(Page, White, num2 * ((!second) ? 1f : ((hover == id + "0") ? 0.9f : 0.42f))), new RectangleF(r.X, r.Y - 1, r.Width / 2, r.Height), center);
			Str(b, px, second ? 1 : 0, Mix(Page, White, num2 * (second ? 1f : ((hover == id + "1") ? 0.9f : 0.42f))), new RectangleF(r.X + r.Width / 2, r.Y - 1, r.Width / 2, r.Height), center);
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
			Round(rectangle, 7f, Mix(Button, Hot, Hover(id, rectangle)));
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
		Round(r, 7f, Mix(Mix(Button, Hot, num), Mix(BlueB, BlueA, 0.35f * num), t));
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
		Label(y, 53, title, "", Dim, usable: true);
		Rectangle r = new Rectangle(867, y, 344, 53);
		Zone zone = Add(id, new Rectangle(r.X - 10, y - 6, 364, 65), null);
		zone.Slide = set;
		zone.Lo = (float)r.X + 26.5f;
		zone.Hi = (float)r.Right - 26.5f;
		if (Vis(r))
		{
			bool flag = active != null && active.Id == id;
			float num = Anim("h" + id, (hover == id || flag) ? 1 : 0, r);
			float num2 = Anim("p" + id, flag ? 1 : 0, r);
			float num3 = (float)r.X + 26.5f + 291f * value;
			float num4 = (float)y + 26.5f;
			RectangleF rectangleF = new RectangleF(r.X, num4 - 4.5f, 344f, 9f);
			Round(rectangleF, 4.5f, Mix(Page, Track, 0.7f + 0.3f * num));
			if (usable)
			{
				BlueBar(rectangleF, (num3 - (float)r.X) * (float)Steps(level) / 48f, 4.5f);
			}
			Dot(num3, num4 + 2f, 27f, Color.FromArgb((int)(40f + 30f * num), 0, 0, 0));
			Dot(num3, num4, 26.5f, Mix(Thumb, ThumbHot, num));
			Str(text ?? ((int)Math.Round(value * 100f)).ToString(), 20 - (int)(2f * num2), 1, usable ? Text : Dim, new RectangleF(num3 - 27f, num4 - 15f, 54f, 28f), center);
		}
	}

	private void BarButton(string id, float cx, float cy, string icon, bool toggled, Action click)
	{
		Rectangle r = new Rectangle((int)(cx - 29f), (int)(cy - 29f), 58, 58);
		Add(id, r, click);
		if (Vis(r))
		{
			float num = Hover(id, r);
			Dot(cx, cy + 2f, 30f, Color.FromArgb(70, 0, 0, 0));
			if (num > 0f)
			{
				Dot(cx, cy, 29f + 4f * num, Color.FromArgb((int)(110f * num), Glow));
				Dot(cx, cy, 29f + 1.2f * num, Mix(Hot, White, num));
			}
			Dot(cx, cy, 29f, Color.FromArgb(120, 150, 155, 165));
			Dot(cx, cy + 0.9f, 28.7f, Mix(Hot, Hex("585f6d"), toggled ? 1f : (0.2f * num)));
			Icon2(icon, cx, cy, 36f, Mix(Hot, White, toggled ? 0.95f : (0.68f + 0.27f * num)));
		}
	}

	private void SmallButton(string id, Rectangle r, string icon, bool usable, Action click)
	{
		if (usable)
		{
			Add(id, r, click);
		}
		if (Vis(r))
		{
			Round(r, 7f, Mix(Button, Hot, usable ? Hover(id, r) : 0f));
			Icon2(icon, (float)r.X + (float)r.Width / 2f, (float)r.Y + (float)r.Height / 2f, 24f, usable ? Text : Mix(Button, Text, 0.3f));
		}
	}

	private void Graph(Rectangle r, float[] data, Color color)
	{
		for (int i = 0; i <= 4; i++)
		{
			g.FillRectangle(B(Hex("23282f")), r.X, (float)r.Y + (float)(r.Height * i) / 4f, r.Width, 1f);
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
			case 3:
				DrawListen();
				break;
			case 4:
				DrawMic();
				break;
			case 5:
				DrawLatency();
				break;
			case 10:
				DrawChanger();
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
			3 => L.T("Écoute", "Listen"), 
			4 => L.T("Voix", "Voice"), 
			5 => L.T("Latence", "Latency"), 
			10 => L.T("Effets", "Effects"), 
			6 => L.T("Performances", "Performance"), 
			9 => L.T("À propos", "About"), 
			_ => L.T("Général", "General"), 
		};
	}

	private void DrawSide()
	{
		Rectangle rectangle = new Rectangle(0, 0, 286, 720);
		bool flag = Vis(rectangle);
		if (flag)
		{
			if (RoundCorners)
			{
				Round(rectangle, 21f, SideBg);
				g.FillRectangle(B(SideBg), 21, 0, 265, 720);
			}
			else
			{
				g.FillRectangle(B(SideBg), rectangle);
			}
			Str("MixMic", 26, 1, Text, new RectangleF(28f, 36f, 240f, 40f), near);
		}
		int num = GroupOf(tab);
		for (int i = 0; i < Groups.Length; i++)
		{
			int first = Groups[i][0];
			bool sel = i == num;
			string id = "tab" + first;
			Rectangle rectangle2 = new Rectangle(0, 98 + 51 * i, 286, 51);
			Add(id, rectangle2, () =>
			{
				if (!sel)
				{
					SetTab(first);
				}
			});
			if (flag)
			{
				float num2 = Hover(id, rectangle2);
				float num3 = (sel ? 1f : num2);
				if (num3 > 0f)
				{
					g.FillRectangle(B(Mix(SideBg, Hot, num3)), rectangle2);
				}
				Str(GroupName(i), 22, sel ? 1 : 0, Mix(SideText, White, num3), new RectangleF(28f, rectangle2.Y - 1, 246f, 51f), near);
			}
		}
		if (flag)
		{
			Dot(34f, 671f, 5f, vr.Connected ? Green : Hex("586170"));
			Str(vr.Status, 17, 1, Dim, new RectangleF(50f, 656f, 226f, 30f), near);
		}
	}

	private void DrawHeader()
	{
		int num = GroupOf(tab);
		int[] pages = Groups[num];
		Heading(GroupName(num), 48);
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

	private bool SourcePlaying()
	{
		SourceInfo[] sources = engine.Sources;
		foreach (SourceInfo sourceInfo in sources)
		{
			if (string.Equals(sourceInfo.Name, engine.SourceApp, StringComparison.OrdinalIgnoreCase))
			{
				return sourceInfo.Playing;
			}
		}
		return false;
	}

	private void DrawMusic()
	{
		NowPlaying now = media.Now;
		Bitmap cover = media.Cover;
		string text = SourceTitle();
		Rectangle r = new Rectangle(355, 116, 856, 180);
		Rectangle rectangle = new Rectangle(355, 125, 160, 160);
		if (Vis(r))
		{
			if (Vis(rectangle))
			{
				if (cover != null && now != null)
				{
					g.DrawImage(cover, rectangle);
				}
				else
				{
					Round(rectangle, 7f, Sub);
					Icon2("music", (float)rectangle.X + (float)rectangle.Width / 2f, (float)rectangle.Y + (float)rectangle.Height / 2f, 60f, Hot);
				}
			}
			string s;
			string s2;
			if (now != null && now.Title != "")
			{
				s = now.Title;
				s2 = now.Artist;
			}
			else if (engine.SourceIsCable)
			{
				s = text;
				s2 = (engine.CablePresent ? L.T("Envoyez une appli vers « CABLE Input » dans Windows", "Route an app to “CABLE Input” in Windows") : L.T("VB-Cable n'est pas installé", "VB-Cable is not installed"));
			}
			else if (!engine.SourceFound)
			{
				s = text;
				s2 = L.T("L'appli n'est pas lancée", "The app isn't running");
			}
			else
			{
				s = text;
				s2 = (SourcePlaying() ? L.T("Son en cours", "Playing sound") : L.T("Aucun son pour l'instant", "No sound yet"));
			}
			Str(s, 32, 3, White, new RectangleF(539f, 122f, Controls ? 440 : 660, 46f), near);
			Str(s2, 21, 1, Dim, new RectangleF(539f, 168f, Controls ? 440 : 660, 30f), near);
			if (Controls)
			{
				Round(new RectangleF(1009f, 126f, 202f, 68f), 34f, Button);
			}
		}
		if (Controls)
		{
			bool flag = now?.Playing ?? false;
			BarButton("prev", 1043f, 160f, "prev", toggled: false, () =>
			{
				if (media.Now != null)
				{
					media.Previous();
				}
				else
				{
					AppProcess.Command(engine.ProcessName, 12);
				}
			});
			BarButton("play", 1110f, 160f, flag ? "pause" : "play", flag, () =>
			{
				if (media.Now != null)
				{
					media.Toggle();
				}
				else
				{
					AppProcess.Command(engine.ProcessName, 14);
				}
			});
			BarButton("next", 1177f, 160f, "next", toggled: false, () =>
			{
				if (media.Now != null)
				{
					media.Next();
				}
				else
				{
					AppProcess.Command(engine.ProcessName, 11);
				}
			});
		}
		if (now != null && now.Duration > 0.0)
		{
			DrawProgress(now);
		}
		Line(310);
		ButtonRow("gosource", 326, 58, L.T("Source", "Source"), text + ((!engine.SourceIsCable && SourcePlaying()) ? L.T(" · joue en ce moment", " · playing now") : ""), L.T("CHANGER", "CHANGE"), () =>
		{
			SetTab(1);
		});
		string sub = Status(out var c);
		SwitchRow("send", 394, 58, L.T("Transmettre la musique", "Send music"), sub, c, engine.Enabled, usable: true, () =>
		{
			engine.Enabled = !engine.Enabled;
		});
		SliderRow("vol", 462, L.T("Volume de la musique", "Music volume"), engine.Volume, engine.Enabled ? (engine.Peak * engine.Volume) : 0f, engine.Enabled, (float v) =>
		{
			engine.Volume = v;
		});
		SwitchRow("duck", 526, 44, L.T("Atténuer la musique quand je parle", "Lower music when I speak"), "", Dim, engine.Duck, usable: true, () =>
		{
			engine.Duck = !engine.Duck;
		});
		SliderRow("amount", 580, L.T("Force de l'atténuation", "Lowering amount"), engine.DuckAmount, 0f, engine.Duck, (float v) =>
		{
			engine.DuckAmount = v;
		});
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
		Equalizer targetEq = TargetEq;
		int num = (targetEq.Enabled ? 7 : 3) + EqTarget * 101;
		float[] gains = targetEq.Gains;
		foreach (float num2 in gains)
		{
			num = num * 31 + (int)Math.Round(num2 * 2f);
		}
		return num * 31 + ((EqTarget == 0) ? ((int)Math.Round(engine.LimiterDb * 2f)) : 0);
	}

	private void DrawEq()
	{
		Equalizer eq = TargetEq;
		bool flag = EqTarget == 0;
		Choice("eqtarget", new Rectangle(867, 46, 344, 44), new string[2]
		{
			L.T("Micro", "Mic"),
			L.T("Écoute", "Listen")
		}, EqTarget, usable: true, (int v) =>
		{
			EqTarget = v;
			PreviewWanted = false;
			Redraw();
		});
		if (Vis(new Rectangle(355, 90, 856, 28)))
		{
			Str(flag ? L.T("Appliqué à la musique transmise. Votre voix n'est jamais modifiée.", "Applied to the music you send. Your voice is never changed.") : L.T("Appliqué à ce que vous entendez via MixMic (Musique › Écoute).", "Applied to what you hear through MixMic (Music › Listen)."), 17, 1, Dim, new RectangleF(355f, 90f, 856f, 28f), near);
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
				Round(rectangle, 7f, flag2 ? Mix(BlueB, BlueA, t) : Mix(Button, Hot, t));
				Str(L.Upper(p.Name), 18, 1, flag2 ? White : Text, new RectangleF(rectangle.X, rectangle.Y - 1, rectangle.Width, rectangle.Height), center);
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
			if (flag && engine.LimiterDb < -0.5f)
			{
				text2 = text2 + "   ·   " + L.F("Limiteur : {0} dB", "Limiter: {0} dB", engine.LimiterDb.ToString("0.0"));
			}
			Str(text2, 17, 1, (flag && engine.LimiterDb < -3f) ? Warn : Dim, new RectangleF(rectangle2.Right - 722, rectangle2.Y + 10, 480f, 28f), far);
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
				g.FillPolygon(B(Color.FromArgb(38, BlueA)), array);
			}
			PointF[] array2 = new PointF[num7];
			Array.Copy(array, array2, num7);
			g.DrawLines(P(enabled ? BlueA : Hex("3d4450"), 2.4f), array2);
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
					Round(new RectangleF(num11 - 3f, Math.Min(num13, num14), 6f, Math.Abs(num13 - num14)), 3f, enabled ? BlueA : Hot);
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
		if (flag)
		{
			string sub;
			if (engine.Preview && engine.ListenActive)
			{
				sub = L.T("Vous entendez la musique telle qu'elle est transmise", "You hear the music exactly as it is sent");
			}
			else
			{
				sub = (PreviewWanted ? L.T("En attente : lancez la lecture", "Waiting: start playback") : L.T("Entendre ce qui est transmis, le temps du réglage", "Hear what is sent while you adjust"));
			}
			SwitchRow("preview", 620, 58, L.T("Pré-écoute", "Preview"), sub, (engine.Preview && engine.ListenActive) ? Green : Dim, PreviewWanted, engine.SourceFound, () =>
			{
				PreviewWanted = !PreviewWanted;
			});
		}
		else
		{
			string sub2 = ListenText(out var c);
			SwitchRow("listen2", 620, 58, L.T("Écoute via MixMic", "Listen through MixMic"), sub2, c, engine.Listen, usable: true, () =>
			{
				engine.Listen = !engine.Listen;
			});
		}
	}

	private string ListenText(out Color c)
	{
		c = Dim;
		if (!engine.Listen)
		{
			if (!engine.SourceIsCable)
			{
				return L.T("L'appli source est baissée à 1 % et MixMic la joue à sa place", "The source app drops to 1% and MixMic plays it instead");
			}
			return L.T("Pour entendre ce qui arrive sur VB-Cable", "To hear what arrives on VB-Cable");
		}
		c = Warn;
		if (engine.SourceConflict)
		{
			return L.T("Source indisponible", "Source unavailable");
		}
		if (!engine.SourceFound)
		{
			if (!engine.SourceIsCable)
			{
				return L.T("L'appli source n'est pas lancée", "The source app isn't running");
			}
			return L.T("VB-Cable n'est pas installé", "VB-Cable is not installed");
		}
		c = Dim;
		if (!engine.ListenActive)
		{
			return L.T("En attente : lancez la lecture", "Waiting: start playback");
		}
		c = Green;
		if (!(engine.ListenOpen == ""))
		{
			return L.F("Active sur {0}", "Active on {0}", DeviceTitle(engine.ListenOpen));
		}
		return L.T("Active", "Active");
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

	private static string DeviceDetail(string d)
	{
		int num = d.IndexOf(" (");
		if (num <= 0)
		{
			return "";
		}
		return d.Substring(0, num);
	}

	private void DrawListen()
	{
		string sub = ListenText(out var c);
		SwitchRow("listen", 96, 58, L.T("Écouter la source via MixMic", "Listen to the source through MixMic"), sub, c, engine.Listen, usable: true, () =>
		{
			engine.Listen = !engine.Listen;
		});
		SliderRow("lvol", 166, L.T("Volume d'écoute", "Listening volume"), engine.ListenVolume, engine.ListenPeak, engine.Listen, (float v) =>
		{
			engine.ListenVolume = v;
		});
		SwitchRow("leq", 234, 58, L.T("Égaliseur d'écoute", "Listening equalizer"), engine.ListenEq.Enabled ? L.F("{0} · onglet Égaliseur, réglage Écoute", "{0} · Equalizer tab, Listen", PresetName(engine.ListenEq)) : L.T("Désactivé", "Off"), Dim, engine.ListenEq.Enabled, usable: true, () =>
		{
			engine.ListenEq.Enabled = !engine.ListenEq.Enabled;
		});
		Line(306);
		List<string> list = new List<string>();
		list.Add("");
		string[] outputs = engine.Outputs;
		foreach (string item in outputs)
		{
			list.Add(item);
		}
		if (engine.ListenDevice != "" && !list.Contains(engine.ListenDevice))
		{
			list.Add(engine.ListenDevice);
		}
		int num2 = (list.Count + 5 - 1) / 5;
		outPage = Math.Max(0, Math.Min(outPage, num2 - 1));
		Section(L.T("Sortie", "Output"), 324);
		Pager("out", 318, outPage, num2, () =>
		{
			outPage--;
		}, () =>
		{
			outPage++;
		});
		int num3 = 368;
		int num4 = outPage * 5;
		while (num4 < Math.Min(list.Count, (outPage + 1) * 5))
		{
			string d = list[num4];
			bool flag = d == engine.ListenDevice;
			string title;
			if (d == "")
			{
				title = (engine.SourceIsCable ? L.T("Sortie par défaut de Windows", "Windows default output") : L.T("Même sortie que l'appli", "Same output as the app"));
			}
			else
			{
				title = DeviceTitle(d);
			}
			string detail;
			if (d == "")
			{
				detail = ((engine.ListenActive && engine.ListenDevice == "" && engine.ListenOpen != "") ? L.F("En ce moment : {0}", "Right now: {0}", DeviceTitle(engine.ListenOpen)) : L.T("Automatique", "Automatic"));
			}
			else
			{
				detail = DeviceDetail(d);
			}
			ListRow("out" + num4, new Rectangle(355, num3, 856, 48), title, detail, Dim, flag, usable: true, -1f, () =>
			{
				engine.ListenDevice = d;
				engine.Dirty = true;
			});
			num4++;
			num3 += 56;
		}
	}

	private int LyricsHash()
	{
		LyricsSet shownLyrics = ShownLyrics;
		NowPlaying now = media.Now;
		if (shownLyrics == null || now == null || (shownLyrics.State != 1 && shownLyrics.State != 2))
		{
			return shownLyrics?.State ?? (-1);
		}
		return (int)Math.Round(shownLyrics.Scroll(now.Current, now.Duration) * 40.0) * 7 + shownLyrics.State;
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

	private void DrawLines(LyricsSet s, NowPlaying n, Rectangle box)
	{
		double num = s.Scroll(n.Current, n.Duration);
		int num2 = ((s.State == 1) ? s.LineAt(n.Current) : ((int)Math.Round(num)));
		float num3 = (float)box.Y + (float)box.Height / 2f - 4f;
		GraphicsState gstate = g.Save();
		g.SetClip(new RectangleF(box.X, box.Y + 6, box.Width, box.Height - 12), CombineMode.Intersect);
		int num4 = (int)Math.Floor(num);
		for (int i = num4 - 4; i <= num4 + 5; i++)
		{
			if (i >= 0 && i < s.Lines.Length)
			{
				float num5 = num3 + (float)((double)i - num) * 54f;
				float num6 = Math.Abs((float)((double)i - num));
				bool flag = i == num2;
				string s2 = ((s.Lines[i].Text == "") ? "♪" : s.Lines[i].Text);
				Color c = (flag ? White : Color.FromArgb((int)(255f * Math.Max(0.16f, 0.78f - 0.17f * num6)), Dim));
				Str(s2, flag ? 30 : 22, (!flag) ? 1 : 2, c, new RectangleF(box.X + 30, num5 - 27f, box.Width - 60, 54f), center);
			}
		}
		g.Restore(gstate);
		if (s.State == 2)
		{
			Str(L.T("Non synchronisées", "Not synced"), 15, 1, Dim, new RectangleF(box.Right - 262, box.Y + 10, 240f, 24f), far);
		}
		Str("LRCLIB", 15, 1, Mix(Sub, Dim, 0.7f), new RectangleF(box.X + 22, box.Bottom - 32, 200f, 24f), near);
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
		float num4 = Anim("s" + id, sel, r);
		float num5 = (usable ? 1f : 0.4f);
		Round(r, 7f, Mix(Page, Mix(Group, GroupHot, t), num5));
		Round(new RectangleF((float)r.X + num4 * num2, r.Y, num2, r.Height), 7f, Mix(Page, Mix(Thumb, ThumbHot, t), num5));
		for (int num6 = 0; num6 < num; num6++)
		{
			Str(labels[num6], 19, (num6 == sel) ? 1 : 0, Mix(Page, White, num5 * ((num6 == sel) ? 1f : ((hover == id + num6) ? 0.9f : 0.42f))), new RectangleF((float)r.X + (float)num6 * num2, r.Y - 1, num2, r.Height), center);
		}
	}

	private void DrawProgress(NowPlaying n)
	{
		Rectangle r = new Rectangle(529, 222, 692, 60);
		if (n.CanSeek)
		{
			double duration = n.Duration;
			string key = n.Title + n.Artist;
			Zone zone = Add("seek", new Rectangle(529, 214, 692, 44), null);
			zone.Lo = 539f;
			zone.Hi = 1211f;
			zone.Slide = (float v) =>
			{
				seek = v;
			};
			zone.Done = () =>
			{
				NowPlaying now = media.Now;
				if (seek >= 0f && now != null && now.Title + now.Artist == key)
				{
					media.Seek((double)seek * duration);
				}
				seek = -1f;
			};
		}
		if (Vis(r))
		{
			double num = ((seek >= 0f) ? ((double)seek * n.Duration) : n.Current);
			float num2 = (float)(672.0 * Math.Min(1.0, num / n.Duration));
			float num3 = Anim("kseek", (n.CanSeek && (hover == "seek" || seek >= 0f)) ? 1 : 0, r);
			RectangleF rectangleF = new RectangleF(539f, 231.5f, 672f, 9f);
			Round(rectangleF, 4.5f, Track);
			BlueBar(rectangleF, Math.Max(9f, num2), 4.5f);
			if (num3 > 0f)
			{
				Dot(539f + num2, 236f, 11f * num3, White);
			}
			Str(Time(num), 17, 1, Dim, new RectangleF(539f, 248f, 120f, 26f), near);
			Str(Time(n.Duration), 17, 1, Dim, new RectangleF(1091f, 248f, 120f, 26f), far);
		}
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
		return L.T("Active, 21 ms de latence", "On, 21 ms of latency");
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
				Round(rectangle, 7f, Mix(Mix(Button, Hot, num5), Mix(BlueB, BlueA, 0.35f * num5), num4));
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
		VoiceChange(604);
	}

	private void VoiceChange(int y)
	{
		int num = (CanDenoise ? engine.Changer.Preset : 0);
		Color subColor = Dim;
		string sub;
		if (!CanDenoise)
		{
			subColor = Warn;
			sub = (engine.CablePresent ? L.T("Nécessite la sortie par câble virtuel", "Requires the virtual cable output") : L.T("Nécessite VB-Cable pour le micro Steam Link", "Requires VB-Cable for the Steam Link mic"));
		}
		else if (num == 0)
		{
			sub = L.T("Voix méconnaissable mais naturelle", "Unrecognizable but natural voice");
		}
		else
		{
			subColor = Green;
			sub = L.T("Active, 23 ms de latence", "On, 23 ms of latency");
		}
		Label(y, 58, L.T("Changeur de voix", "Voice changer"), sub, subColor, CanDenoise);
		Choice("vchg", new Rectangle(867, y + 7, 344, 44), new string[4]
		{
			L.T("Non", "No"),
			L.T("Grave", "Deeper"),
			L.T("Aiguë", "Higher"),
			L.T("Perso", "Manual")
		}, num, CanDenoise, (int v) =>
		{
			if (v == 3)
			{
				engine.Changer.Customize();
			}
			else
			{
				engine.Changer.Preset = v;
			}
		});
	}

	private void DrawChanger()
	{
		VoiceChanger vc = engine.Changer;
		float effSemitones = vc.EffSemitones;
		float effTimbre = vc.EffTimbre;
		VoiceChange(96);
		Line(168);
		SliderRow("vcpitch", 184, L.T("Hauteur, en demi-tons", "Pitch, in semitones"), (effSemitones + 12f) / 24f, 0f, CanDenoise, (float num5) =>
		{
			vc.Customize();
			vc.Semitones = (float)Math.Round(num5 * 24f - 12f);
		}, Signed(effSemitones));
		SliderRow("vctimbre", 258, L.T("Timbre, en %", "Timbre, in %"), (effTimbre + 30f) / 60f, 0f, CanDenoise, (float num5) =>
		{
			vc.Customize();
			vc.Timbre = (float)Math.Round(num5 * 60f - 30f);
		}, Signed(effTimbre));
		SwitchRow("vcrobot", 332, 58, L.T("Voix de robot", "Robot voice"), L.T("Hauteur fixe, comme une machine", "Flat pitch, like a machine"), Dim, vc.Robot, CanDenoise, () =>
		{
			vc.Robot = !vc.Robot;
		});
		SwitchRow("vcmon", 404, 58, L.T("M'entendre", "Hear myself"), L.T("Avec un casque, sinon effet Larsen", "Use headphones, or it will howl"), engine.MonitorVoice ? Warn : Dim, engine.MonitorVoice, CanDenoise, () =>
		{
			engine.MonitorVoice = !engine.MonitorVoice;
		});
		Section(L.T("Préréglages", "Presets"), 472);
		string[] array = new string[8]
		{
			L.T("Homme", "Man"),
			L.T("Femme", "Woman"),
			L.T("Enfant", "Child"),
			L.T("Géant", "Giant"),
			L.T("Monstre", "Monster"),
			L.T("Lutin", "Elf"),
			L.T("Robot", "Robot"),
			L.T("Androïde", "Android")
		};
		int num = 205;
		int num2 = (int)Math.Round(effSemitones);
		int num3 = (int)Math.Round(effTimbre);
		for (int num4 = 0; num4 < Voices.Length; num4++)
		{
			int[] v = Voices[num4];
			bool flag = CanDenoise && vc.Preset == 3 && num2 == v[0] && num3 == v[1] && vc.Robot == (v[2] == 1);
			PresetButton("vp" + num4, new Rectangle(355 + num4 % 4 * (num + 12), 508 + num4 / 4 * 56, num, 46), array[num4], flag, () =>
			{
				vc.Customize();
				vc.Semitones = v[0];
				vc.Timbre = v[1];
				vc.Robot = v[2] == 1;
			});
		}
		if (AiVoice.Available)
		{
			Color subColor = Dim;
			string sub = L.T("Modèle privé, sur ce PC uniquement", "Private model, on this PC only");
			if (engine.AiError != "")
			{
				subColor = Warn;
				sub = engine.AiError;
			}
			else if (engine.AiVoiceOn && CanDenoise)
			{
				subColor = (engine.AiActive ? Green : Dim);
				sub = (engine.AiActive ? L.F("Active, {0} ms de latence en plus", "On, {0} ms of extra latency", (int)Math.Round(15.291666666666666)) : L.T("En attente de la voix", "Waiting for your voice"));
			}
			SwitchRow("vcai", 624, 58, L.T("Voix IA (expérimental)", "AI voice (experimental)"), sub, subColor, engine.AiVoiceOn && CanDenoise, CanDenoise, () =>
			{
				engine.AiVoiceOn = !engine.AiVoiceOn;
			});
		}
		else if (Vis(new Rectangle(355, 618, 856, 28)))
		{
			Str(L.T("Bouger un curseur passe en Perso. M'entendre s'arrête hors de cette page.", "Moving a slider switches to Manual. Hear myself stops outside this page."), 17, 1, Dim, new RectangleF(355f, 618f, 856f, 28f), near);
		}
	}

	private void PresetButton(string id, Rectangle r, string label, bool on, Action click)
	{
		Add(id, r, click);
		if (Vis(r))
		{
			Round(r, 7f, on ? BlueB : Mix(Button, Hot, Hover(id, r)));
			Str(label, 19, 1, on ? White : Text, new RectangleF(r.X, r.Y - 1, r.Width, r.Height), center);
		}
	}

	private static string Signed(float v)
	{
		int num = (int)Math.Round(v);
		if (num <= 0)
		{
			if (num >= 0)
			{
				return "0";
			}
			return "−" + -num;
		}
		return "+" + num;
	}

	private void VoicePath(Rectangle box)
	{
		if (Vis(box))
		{
			bool voiceThroughApp = engine.VoiceThroughApp;
			double a = Math.Max(0.0, engine.VoiceDelayMs - 20.0 - engine.OutputLatencyMs - (engine.DenoiseActive ? 21.333333333333332 : 0.0));
			Round(box, 18f, Sub);
			Str(L.T("Trajet de la voix", "Voice path"), 18, 2, Mix(Page, Text, 0.8f), new RectangleF(box.X + 24, box.Y + 10, 300f, 28f), near);
			Str(voiceThroughApp ? L.F("Latence ajoutée : {0} ms", "Added latency: {0} ms", (int)Math.Round(engine.VoiceDelayMs)) : L.T("Aucune latence ajoutée", "No added latency"), 18, 1, Dim, new RectangleF(box.Right - 384, box.Y + 10, 360f, 28f), far);
			g.FillRectangle(B(Hot), box.X + 30, box.Y + 53, 606, 2);
			Node(box.X + 24, box.Y, MicName(), voiceThroughApp ? "20 ms" : L.T("Entrée", "Input"), on: true);
			Node(box.X + 226, box.Y, engine.DenoiseActive ? L.T("Bruit supprimé", "Noise removed") : L.T("Sans filtre", "No filter"), engine.DenoiseActive ? "21 ms" : "", engine.DenoiseActive);
			Node(box.X + 428, box.Y, engine.Enabled ? L.T("Voix et musique", "Voice and music") : L.T("Voix", "Voice"), voiceThroughApp ? ((int)Math.Round(a) + " ms") : "", voiceThroughApp || engine.Enabled);
			Node(box.X + 630, box.Y, engine.UseCable ? "CABLE Output" : "Steam Streaming Mic", voiceThroughApp ? ((int)Math.Round(engine.OutputLatencyMs) + " ms" + ((engine.OutputPeriodMs < 9.0) ? L.T(", faible latence", ", low latency") : "")) : L.T("Micro de VRChat", "VRChat mic"), engine.MicFound);
		}
	}

	private void Node(float x, float top, string title, string sub, bool on)
	{
		Dot(x + 7f, top + 54f, 9f, Sub);
		Dot(x + 7f, top + 54f, 6.5f, on ? BlueA : Hex("586170"));
		Str(title, 19, 1, on ? Text : Dim, new RectangleF(x, top + 66f, 190f, 28f), near);
		Str(sub, 16, 1, Dim, new RectangleF(x, top + 92f, 190f, 24f), near);
	}

	private void DrawLoad()
	{
		if (!Vis(new Rectangle(355, 100, 856, 600)))
		{
			return;
		}
		BigGraph(new Rectangle(355, 100, 420, 204), L.T("Processeur", "CPU"), L.F("{0} threads", "{0} threads", Environment.ProcessorCount), perf.CpuNow, perf.Cpu, BlueA);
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
				g.FillRectangle(B(Heat(num3, BlueA)), x, (float)(rectangle.Y + 96) - num4, width, num4);
			}
		}
		Str(L.T("Mémoire", "Memory"), 17, 1, Dim, new RectangleF(rectangle.X + 22, rectangle.Y + 108, 120f, 26f), near);
		Str(L.F("{0} / {1} Go", "{0} / {1} GB", perf.RamUsedGo.ToString("0.0"), perf.RamTotalGo.ToString("0.0")), 17, 1, Text, new RectangleF(rectangle.Right - 222, rectangle.Y + 108, 200f, 26f), far);
		Meter(rectangle.X + 22, rectangle.Y + 138, 376f, perf.RamPct, Heat(perf.RamPct, BlueA));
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
			Meter(rectangle3.X + 190, num7 + 14f, 380f, procRow.Cpu, BlueA);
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
		if (langPicker)
		{
			DrawLanguages();
			return;
		}
		ButtonRow("lang", 96, 58, L.T("Langue", "Language"), (Settings.Lang == "") ? L.T("Celle de Windows", "Same as Windows") : L.T("Choisie à la main", "Chosen manually"), L.Name(L.Code), () =>
		{
			langPicker = true;
		});
		Line(168);
		Section("Windows", 184);
		SwitchRow("startup", 220, 58, L.T("Démarrer avec Windows", "Start with Windows"), L.T("Démarre réduit dans la zone de notification", "Starts minimized in the notification area"), Dim, StartWithWindows, usable: true, () =>
		{
			if (SetStartup != null)
			{
				SetStartup(!StartWithWindows);
			}
		});
		SwitchRow("tray", 288, 58, L.T("Fermer dans la zone de notification", "Close to the notification area"), Settings.CloseToTray ? L.T("Le bouton Fermer garde MixMic actif ; Quitter depuis son icône", "Close keeps MixMic running; quit from its icon") : L.T("Le bouton Fermer quitte MixMic", "Close quits MixMic"), Dim, Settings.CloseToTray, usable: true, () =>
		{
			Settings.CloseToTray = !Settings.CloseToTray;
		});
		Line(360);
		Section("SteamVR", 376);
		SwitchRow("auto", 412, 58, L.T("Lancer au démarrage de SteamVR", "Launch with SteamVR"), vr.Connected ? L.T("S'ouvre et se ferme avec SteamVR", "Opens and closes with SteamVR") : L.T("Disponible quand SteamVR est lancé", "Available when SteamVR is running"), Dim, Auto, vr.Connected, () =>
		{
			vr.SetAutoLaunch(!Auto);
			Auto = vr.AutoLaunch;
		});
		Line(484);
		Section("VRChat", 500);
		Label(536, 58, "Noise Suppression", NoiseSuppression ? L.T("À désactiver dans VRChat, sinon la musique est filtrée", "Turn it off in VRChat, or the music gets filtered") : L.T("La musique ne sera pas filtrée", "The music won't be filtered"), Dim, usable: true);
		if (Vis(new Rectangle(867, 536, 344, 58)))
		{
			Str(NoiseSuppression ? L.T("Activée", "On") : L.T("Désactivée", "Off"), 22, 1, NoiseSuppression ? Warn : Green, new RectangleF(867f, 536f, 344f, 56f), far);
		}
		Label(604, 58, "Microphone", L.T("À choisir une seule fois dans VRChat", "Choose it once in VRChat"), Dim, usable: true);
		if (Vis(new Rectangle(867, 604, 344, 58)))
		{
			Str(engine.UseCable ? "CABLE Output" : "Steam Streaming Microphone", 20, 1, Text, new RectangleF(867f, 604f, 344f, 56f), far);
		}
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
			Round(rectangle, 7f, (updater.State == 3) ? Mix(BlueB, BlueA, flag ? 1 : 0) : Mix(Button, Hot, flag ? 1 : 0));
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
				Round(rectangle, 7f, flag ? Mix(BlueB, BlueA, t) : Mix(Button, Hot, t));
				Str((code == "") ? L.F("Windows ({0})", "Windows ({0})", L.Name(L.FromWindows())) : L.Name(code), 20, 1, flag ? White : Text, new RectangleF(rectangle.X + 18, rectangle.Y - 1, rectangle.Width - 36, rectangle.Height), near);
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
		Round(rectangle2, 7f, Mix(BlueB, BlueA, Hover("askyes", rectangle2)));
		Str(L.T("OUI", "YES"), 19, 1, White, new RectangleF(rectangle2.X, rectangle2.Y - 1, rectangle2.Width, rectangle2.Height), center);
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
		using LinearGradientBrush brush = new LinearGradientBrush(new Rectangle(-1, -1, s + 2, s + 2), BlueA, BlueB, 45f);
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
