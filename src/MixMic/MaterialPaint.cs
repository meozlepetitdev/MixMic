using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

namespace MixMic;

internal static class MaterialPaint
{
	private static readonly PrivateFontCollection LocalFonts = new PrivateFontCollection();
	private static readonly Dictionary<(int Size, bool Strong), Font> Fonts = new Dictionary<(int, bool), Font>();
	private static readonly FontFamily Regular = Load("Text");
	private static readonly FontFamily Strong = Load("Display");

	private static FontFamily Load(string role)
	{
		try
		{
			using Stream file = typeof(MaterialPaint).Assembly.GetManifestResourceStream("Material." + role + ".ttf");
			if (file == null) return null;
			using var copy = new MemoryStream();
			file.CopyTo(copy);
			byte[] data = copy.ToArray();
			// GDI+ keeps a reference to the buffer for the life of the font collection.
			IntPtr buffer = Marshal.AllocHGlobal(data.Length);
			try
			{
				Marshal.Copy(data, 0, buffer, data.Length);
				LocalFonts.AddMemoryFont(buffer, data.Length);
			}
			catch
			{
				Marshal.FreeHGlobal(buffer);
				throw;
			}
			foreach (FontFamily family in LocalFonts.Families)
			{
				if (family.Name == "MixMic Flex " + role) return family;
				family.Dispose();
			}
		}
		catch (ArgumentException) { }
		catch (ExternalException) { }
		return null;
	}

	public static Font Font(int size, bool strong)
	{
		var key = (size, strong);
		if (!Fonts.TryGetValue(key, out Font font))
		{
			FontFamily family = strong ? Strong : Regular;
			font = family == null
				? new Font("Segoe UI", size, strong ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel)
				: new Font(family, size, FontStyle.Regular, GraphicsUnit.Pixel);
			Fonts[key] = font;
		}
		return font;
	}

	public static GraphicsPath Round(RectangleF area, float radius) => Round(area, radius, radius);

	public static GraphicsPath Round(RectangleF area, float leftRadius, float rightRadius) =>
		Round(area, leftRadius, rightRadius, rightRadius, leftRadius);

	public static GraphicsPath Round(RectangleF area, float topLeft, float topRight, float bottomRight, float bottomLeft)
	{
		var path = new GraphicsPath();
		float diameter = Math.Min(area.Width, area.Height);
		if (diameter <= 0f || Math.Max(Math.Max(topLeft, topRight), Math.Max(bottomRight, bottomLeft)) < .5f)
		{
			path.AddRectangle(area);
			return path;
		}
		// Subpixel diameters represent square corners while keeping a continuous outline.
		float Corner(float radius) => Math.Max(.05f, Math.Min(radius * 2f, diameter));
		float tl = Corner(topLeft), tr = Corner(topRight), br = Corner(bottomRight), bl = Corner(bottomLeft);
		path.AddArc(area.Left, area.Top, tl, tl, 180, 90);
		path.AddArc(area.Right - tr, area.Top, tr, tr, 270, 90);
		path.AddArc(area.Right - br, area.Bottom - br, br, br, 0, 90);
		path.AddArc(area.Left, area.Bottom - bl, bl, bl, 90, 90);
		path.CloseFigure();
		return path;
	}

	public static void Fill(Graphics g, RectangleF area, float radius, Color color) => Fill(g, area, radius, radius, color);

	public static void Fill(Graphics g, RectangleF area, float leftRadius, float rightRadius, Color color)
		=> Fill(g, area, leftRadius, rightRadius, rightRadius, leftRadius, color);

	public static void Fill(Graphics g, RectangleF area, float topLeft, float topRight, float bottomRight, float bottomLeft, Color color)
	{
		if (area.Width <= 0 || area.Height <= 0) return;
		using var brush = new SolidBrush(color);
		using GraphicsPath path = Round(area, topLeft, topRight, bottomRight, bottomLeft);
		g.FillPath(brush, path);
	}

	public static void Stroke(Graphics g, RectangleF area, float radius, Color color, float weight = 1.5f)
		=> Stroke(g, area, radius, radius, color, weight);

	public static void Stroke(Graphics g, RectangleF area, float leftRadius, float rightRadius, Color color, float weight = 1.5f) =>
		Stroke(g, area, leftRadius, rightRadius, rightRadius, leftRadius, color, weight);

	public static void Stroke(Graphics g, RectangleF area, float topLeft, float topRight, float bottomRight,
		float bottomLeft, Color color, float weight = 1.5f)
	{
		if (area.Width <= 0 || area.Height <= 0) return;
		using GraphicsPath path = Round(area, topLeft, topRight, bottomRight, bottomLeft);
		using var pen = new Pen(color, weight);
		g.DrawPath(pen, path);
	}

	public static void Text(Graphics g, string value, RectangleF area, int size, Color color, bool strong,
		StringAlignment alignment = StringAlignment.Near, bool wrap = false)
	{
		if (string.IsNullOrEmpty(value)) return;
		using var format = new StringFormat(StringFormat.GenericTypographic)
		{
			Alignment = alignment,
			LineAlignment = StringAlignment.Center,
			Trimming = wrap ? StringTrimming.EllipsisWord : StringTrimming.EllipsisCharacter,
			FormatFlags = wrap ? StringFormatFlags.LineLimit : StringFormatFlags.NoWrap
		};
		using var brush = new SolidBrush(color);
		g.DrawString(value, Font(size, strong), brush, area, format);
	}

	public static void Icon(Graphics g, string id, float x, float y, float size, Color color)
	{
		GraphicsState transform = g.Save();
		g.TranslateTransform(x, y);
		g.ScaleTransform(size / 24f, size / 24f);
		using var pen = new Pen(color, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
		using var fill = new SolidBrush(color);
		void Line(float x1, float y1, float x2, float y2) => g.DrawLine(pen, x1, y1, x2, y2);
		void Points(params PointF[] points) => g.DrawLines(pen, points);
		void Box(float bx, float by, float w, float h, float radius)
		{
			using var path = Round(new RectangleF(bx, by, w, h), radius);
			g.DrawPath(pen, path);
		}
		switch (id)
		{
		case "grid":
			for (int j = -1; j <= 1; j += 2)
				for (int k = -1; k <= 1; k += 2)
					g.FillEllipse(fill, j * 4 - 3, k * 4 - 3, 6, 6);
			break;
		case "timer":
			g.DrawEllipse(pen, -7, -5, 14, 14);
			Line(-2, -9, 2, -9);
			Line(6, -4, 8, -6);
			Line(0, 2, 0, -2);
			break;
		case "vibrate":
			Box(-4, -7, 8, 14, 2);
			Line(-7, -4, -7, 4);
			Line(7, -4, 7, 4);
			Line(-10, -2, -10, 2);
			Line(10, -2, 10, 2);
			break;
		case "photo":
			Box(-9, -8, 18, 16, 3);
			g.FillEllipse(fill, -6, -5, 4, 4);
			Points(new PointF(-8, 5), new PointF(-3, 1), new PointF(0, 4), new PointF(5, -2), new PointF(9, 2));
			break;
		case "music":
			Points(new PointF(-2, 5), new PointF(-2, -7), new PointF(7, -9), new PointF(7, 3));
			g.FillEllipse(fill, -8, 2, 7, 6);
			g.FillEllipse(fill, 1, 0, 7, 6);
			break;
		case "prev":
		case "next":
		{
			int direction = id == "next" ? 1 : -1;
			g.FillPolygon(fill, new[] { new PointF(-6 * direction, -6), new PointF(4 * direction, 0), new PointF(-6 * direction, 6) });
			Line(6 * direction, -6, 6 * direction, 6);
			break;
		}
		case "play":
			g.FillPolygon(fill, new[] { new PointF(-4, -7), new PointF(8, 0), new PointF(-4, 7) });
			break;
		case "pause":
			Line(-3.5f, -6, -3.5f, 6);
			Line(3.5f, -6, 3.5f, 6);
			break;
		case "sliders":
		case "mix":
		case "eq":
			Line(-8, -6, 8, -6);
			Line(-8, 0, 8, 0);
			Line(-8, 6, 8, 6);
			g.FillEllipse(fill, -6, -9, 6, 6);
			g.FillEllipse(fill, 1, -3, 6, 6);
			g.FillEllipse(fill, -3, 3, 6, 6);
			break;
		case "voice":
		case "mic":
		case "mic-off":
			Box(-3, -9, 6, 12, 3);
			g.DrawArc(pen, -7, -6, 14, 14, 0, 180);
			Line(0, 8, 0, 10);
			if (id == "mic-off") Line(-9, -9, 9, 9);
			break;
		case "lyrics":
		case "caption":
			Box(-10, -7, 20, 14, 4);
			Line(-6, -2, -1, -2);
			Line(2, -2, 6, -2);
			Line(-6, 2, 6, 2);
			break;
		case "settings":
			g.DrawEllipse(pen, -6.5f, -6.5f, 13, 13);
			g.DrawEllipse(pen, -2, -2, 4, 4);
			for (int i = 0; i < 8; i++)
			{
				double a = i * Math.PI / 4;
				float dx = (float)Math.Cos(a), dy = (float)Math.Sin(a);
				Line(dx * 7.5f, dy * 7.5f, dx * 9.5f, dy * 9.5f);
			}
			break;
		case "watch":
			Box(-6, -6, 12, 12, 4);
			Line(-3, -6, -2, -10);
			Line(3, -6, 2, -10);
			Line(-3, 6, -2, 10);
			Line(3, 6, 2, 10);
			Points(new PointF(0, -3), new PointF(0, 0), new PointF(2, 1));
			break;
		case "palette":
			g.DrawEllipse(pen, -8, -8, 16, 16);
			g.FillEllipse(fill, -5, -4, 3, 3);
			g.FillEllipse(fill, 0, -5, 3, 3);
			g.FillEllipse(fill, 2, 0, 3, 3);
			g.FillEllipse(fill, -3, 3, 3, 3);
			break;
		case "headset":
		case "vr":
			Box(-10, -5, 20, 11, 4);
			Line(-5, 0, -3, 0);
			Line(3, 0, 5, 0);
			break;
		case "battery":
			Box(-9, -5, 16, 10, 2);
			Line(10, -2, 10, 2);
			break;
		case "back":
		case "left":
		case "right":
		case "arrow":
		{
			int sign = id == "back" || id == "left" ? -1 : 1;
			Points(new PointF(-3 * sign, -6), new PointF(3 * sign, 0), new PointF(-3 * sign, 6));
			break;
		}
		case "up":
		case "down":
		{
			int sign = id == "up" ? -1 : 1;
			Points(new PointF(-6, -3 * sign), new PointF(0, 3 * sign), new PointF(6, -3 * sign));
			break;
		}
		case "check":
			Points(new PointF(-6, 0), new PointF(-2, 4), new PointF(7, -5));
			break;
		case "plus":
			Line(0, -7, 0, 7);
			goto case "minus";
		case "minus":
			Line(-7, 0, 7, 0);
			break;
		case "volume":
			Points(new PointF(0, -6), new PointF(-4, -3), new PointF(-8, -3), new PointF(-8, 3), new PointF(-4, 3), new PointF(0, 6), new PointF(0, -6));
			g.DrawArc(pen, -2, -6, 16, 12, -60, 120);
			break;
		case "source":
			Box(-8, -6, 16, 11, 2);
			Line(-4, 8, 4, 8);
			break;
		case "close":
			Line(-5, -5, 5, 5);
			Line(5, -5, -5, 5);
			break;
		default:
			for (int i = -2; i < 3; i++)
			{
				float height = i == 0 ? 8 : Math.Abs(i) == 1 ? 5 : 2;
				Line(i * 3.7f, -height, i * 3.7f, height);
			}
			break;
		}
		g.Restore(transform);
	}

	// One raster per view. Rebuild only when the palette or tile size changes.
	internal sealed class AlbumLandscape : IDisposable
	{
		private Bitmap tile;
		private ExpressiveTheme palette;

		public void Clear()
		{
			tile?.Dispose();
			tile = null;
			palette = null;
		}

		public void Dispose() => Clear();

		public void Draw(Graphics target, Rectangle area, ExpressiveTheme theme)
		{
			if (tile == null || palette != theme || tile.Size != area.Size)
			{
				tile?.Dispose();
				tile = new Bitmap(area.Width, area.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
				palette = theme;
				using Graphics canvas = Graphics.FromImage(tile);
				canvas.SmoothingMode = SmoothingMode.AntiAlias;
				canvas.ScaleTransform(area.Width / 300f, area.Height / 300f);
				Paint(canvas, theme);
			}
			target.DrawImage(tile, area);
		}

		private static void Paint(Graphics g, ExpressiveTheme t)
		{
			using var sky = new LinearGradientBrush(new Rectangle(0, 0, 300, 300),
				ExpressiveTheme.Blend(t.Background, t.Accent, .24f), t.Accent, 90f);
			g.FillRectangle(sky, 0, 0, 300, 300);
			using var light = new SolidBrush(t.Alternate);
			g.FillEllipse(light, 106, 66, 104, 104);
			void Star(float x, float y, float r)
			{
				using var p = new GraphicsPath();
				p.AddBezier(x, y-r, x+1, y-2, x+2, y-1, x+r, y);
				p.AddBezier(x+r, y, x+2, y+1, x+1, y+2, x, y+r);
				p.AddBezier(x, y+r, x-1, y+2, x-2, y+1, x-r, y);
				p.AddBezier(x-r, y, x-2, y-1, x-1, y-2, x, y-r);
				g.FillPath(light, p);
			}
			Star(81, 81, 16);
			Star(99, 58, 6);
			Star(224, 97, 10);
			void Hill(Color color, int y, int a, int b, int c, int d, int e, int f)
			{
				using var p = new GraphicsPath();
				p.AddBezier(0, y, 65, a, 87, b, 150, c);
				p.AddBezier(150, c, 213, d, 256, e, 300, f);
				p.AddLine(300, f, 300, 300);
				p.AddLine(300, 300, 0, 300);
				using var brush = new SolidBrush(color);
				g.FillPath(brush, p);
			}
			Hill(t.Accent, 124, 92, 178, 158, 138, 82, 126);
			Hill(t.PrimaryContainer, 184, 232, 139, 151, 163, 206, 163);
			Hill(t.OnAccent, 179, 150, 236, 210, 184, 121, 164);
			Hill(ExpressiveTheme.Blend(t.PrimaryContainer, t.Accent, .45f), 197, 271, 207, 226, 245, 219, 180);
			Hill(t.PrimaryContainer, 210, 285, 221, 240, 259, 244, 202);
		}
	}

	// A fixed wave conveys playback without a continuous animation timer.
	public static void Wave(Graphics g, float x, float end, float y, float scale, Color color)
	{
		float length = end - x;
		if (length <= 0) return;
		float step = 36 * scale, height = 16 * scale;
		using var path = new GraphicsPath();
		for (float start = x; start < end; start += step)
		{
			// Subdivide the final cubic at the playhead. Completed cycles stay fixed.
			float span = Math.Min(step, end - start);
			float u = span / step;
			path.AddBezier(start, y, start + span / 3, y - height * u,
				start + span * 2 / 3, y + height * u * (3 * u - 2),
				start + span, y + 3 * height * u * (1 - u) * (2 * u - 1));
		}
		using var pen = new Pen(color, 6 * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round };
		g.DrawPath(pen, path);
	}

	public static void TransportIcon(Graphics g, float x, float y, float size, Color ink, float progress)
	{
		float p = Math.Max(0, Math.Min(1, progress));
		float unit = size / 24;
		PointF Vertex(float ax, float ay, float bx, float by) =>
			new PointF(x + (ax + (bx - ax) * p) * unit, y + (ay + (by - ay) * p) * unit);
		using var brush = new SolidBrush(ink);
		using var rim = new Pen(ink, unit * 1.65f) { LineJoin = LineJoin.Round };
		void Half(PointF[] points)
		{
			g.FillPolygon(brush, points);
			g.DrawPolygon(rim, points);
		}
		Half(new[] { Vertex(-4,-7,-5,-6), Vertex(2,-3.5f,-2,-6),
			Vertex(2,3.5f,-2,6), Vertex(-4,7,-5,6) });
		Half(new[] { Vertex(2,-3.5f,2,-6), Vertex(8,0,5,-6),
			Vertex(8,0,5,6), Vertex(2,3.5f,2,6) });
	}

	public const int RosettePoints = 112;
	public static GraphicsPath Rosette(RectangleF area, float bloom = 1, PointF[] curve = null)
	{
		const int points = RosettePoints;
		curve ??= new PointF[points];
		float cx = area.X + area.Width / 2f, cy = area.Y + area.Height / 2f;
		for (int i = 0; i < points; i++)
		{
			double theta = i * 2 * Math.PI / points;
			float lobe = .995f + .074f * Math.Min(1.09f, Math.Max(0, bloom)) *
				((float)Math.Cos(theta * 10) - 1);
			curve[i] = new PointF(cx + (float)Math.Cos(theta) * area.Width * lobe / 2f,
				cy + (float)Math.Sin(theta) * area.Height * lobe / 2f);
		}
		var path = new GraphicsPath();
		path.AddPolygon(curve);
		return path;
	}
}
