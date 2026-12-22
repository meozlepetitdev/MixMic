using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace MixMic;

// The UI owns two bounded crops. No file handles, full-size source or EXIF data
// survive image import. Only decoding and resampling run on the worker thread.
internal sealed class Wallpaper : IDisposable
{
	public static Wallpaper Current { get; private set; }
	public static string Location => Path.Combine(Settings.Dir, "background.jpg");
	public static bool Active => Current != null;
	public static int Revision { get; private set; }
	public readonly Color Seed;
	public readonly Bitmap Desktop;
	public readonly Bitmap Wrist;
	private Bitmap panelCache;
	private ExpressiveTheme cachedTheme;
	private float cachedDim = -1;

	private Wallpaper(Bitmap source)
	{
		Desktop = Crop(source, 1280, 720);
		try
		{
			Wrist = Crop(source, WristView.W, WristView.H);
			Seed = Dominant(Desktop);
		}
		catch { Dispose(); throw; }
	}

	public void Dispose()
	{
		panelCache?.Dispose();
		Desktop?.Dispose();
		Wrist?.Dispose();
	}

	public static void Use(Wallpaper next)
	{
		if (Current == next) return;
		Current?.Dispose();
		Current = next;
		Revision++;
	}

	private static Bitmap Crop(Image source, int width, int height)
	{
		var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
		try
		{
			using Graphics g = Graphics.FromImage(bitmap);
			g.Clear(Color.FromArgb(22, 23, 31));
			g.InterpolationMode = InterpolationMode.HighQualityBicubic;
			g.PixelOffsetMode = PixelOffsetMode.HighQuality;
			float factor = Math.Max(width / (float)source.Width, height / (float)source.Height);
			float w = width / factor, h = height / factor;
			g.DrawImage(source, new Rectangle(0, 0, width, height), (source.Width-w)/2, (source.Height-h)/2, w, h, GraphicsUnit.Pixel);
			return bitmap;
		}
		catch { bitmap.Dispose(); throw; }
	}

	// Choose a populated hue band instead of averaging opposite colours into grey.
	internal static Color Dominant(Bitmap bitmap,bool cover=false)
	{
		const int bins = 24;
		var weights = new double[bins];
		var red = new double[bins];
		var green = new double[bins];
		var blue = new double[bins];
		int best = 0;
		long grey = 0, count = 0;
		for (int y = 8; y < bitmap.Height; y += 16)
		for (int x = 8; x < bitmap.Width; x += 16)
		{
			Color c = bitmap.GetPixel(x, y);
			grey += c.R + c.G + c.B;
			count++;
			double saturation = c.GetSaturation(), light = c.GetBrightness();
			if (saturation < .13 || light < (cover?.19:.09) || light > .92) continue;
			int bin = (int)Math.Round(c.GetHue() / 15) % bins;
			double weight = saturation * saturation * (1 - Math.Abs(light - .5) * 1.65);
			weights[bin] += weight;
			red[bin] += c.R * weight;
			green[bin] += c.G * weight;
			blue[bin] += c.B * weight;
			if (weights[bin] > weights[best]) best = bin;
		}
		if (weights[best] < 2)
		{
			int tone = Math.Max(55, Math.Min(190, (int)(grey / (3 * count))));
			return Color.FromArgb(tone, tone, tone);
		}
		int Channel(double[] values) => Math.Min(255, (int)Math.Round(values[best] / weights[best]));
		return Color.FromArgb(Channel(red), Channel(green), Channel(blue));
	}

	public static bool ImageError(Exception e) => e is InvalidDataException || e is IOException || e is UnauthorizedAccessException ||
		e is ArgumentException || e is ExternalException || e is OutOfMemoryException || e is NotSupportedException;

	private static Bitmap Decode(string path)
	{
		using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
		if (file.Length == 0 || file.Length > 32L * 1024 * 1024) throw new InvalidDataException();
		using var source = Image.FromStream(file, false, false);
		Guid format = source.RawFormat.Guid;
		if (format != ImageFormat.Jpeg.Guid && format != ImageFormat.Png.Guid &&
			format != ImageFormat.Bmp.Guid && format != ImageFormat.Gif.Guid) throw new InvalidDataException();
		if ((long)source.Width * source.Height > 36000000 || source.Width > 16384 || source.Height > 16384)
			throw new InvalidDataException();
		if (Array.IndexOf(source.PropertyIdList, 0x112) >= 0)
		{
			byte[] data = source.GetPropertyItem(0x112).Value;
			if (data.Length > 0) source.RotateFlip(data[0] switch
			{
				2 => RotateFlipType.RotateNoneFlipX, 3 => RotateFlipType.Rotate180FlipNone,
				4 => RotateFlipType.Rotate180FlipX, 5 => RotateFlipType.Rotate90FlipX,
				6 => RotateFlipType.Rotate90FlipNone, 7 => RotateFlipType.Rotate270FlipX,
				8 => RotateFlipType.Rotate270FlipNone, _ => RotateFlipType.RotateNoneFlipNone
			});
		}
		double ratio = Math.Min(1, 1920.0 / Math.Max(source.Width, source.Height));
		return Crop(source, Math.Max(1, (int)Math.Round(source.Width * ratio)), Math.Max(1, (int)Math.Round(source.Height * ratio)));
	}

	public static Wallpaper Read(string path, bool save)
	{
		if (!save)
		{
			using var local = Decode(path);
			return new Wallpaper(local);
		}
		Directory.CreateDirectory(Settings.Dir);
		string temp = Path.Combine(Settings.Dir, Guid.NewGuid().ToString("N") + ".jpg");
		try
		{
			// Free the original before decoding the normalized copy. Use that copy
			// for both the first render and future launches so colors stay stable.
			using (var scaled = Decode(path)) scaled.Save(temp, ImageFormat.Jpeg);
			Wallpaper ready;
			using (var local = Decode(temp)) ready = new Wallpaper(local);
			try
			{
				if (File.Exists(Location)) File.Replace(temp, Location, null);
				else File.Move(temp, Location);
				return ready;
			}
			catch { ready.Dispose(); throw; }
		}
		finally { if (File.Exists(temp)) File.Delete(temp); }
	}

	public static void Remove()
	{
		File.Delete(Location);
		Use(null);
	}

	// Compose the scaled photo and readability layers once, not once per meter
	// change. Reuse the same allocation while dragging the dim slider.
	public void DrawPanel(Graphics g, ExpressiveTheme theme, float scale)
	{
		int width = (int)(1280 * scale);
		if (panelCache == null || panelCache.Width != width)
		{
			panelCache?.Dispose();
			panelCache = new Bitmap(width, (int)(720 * scale), PixelFormat.Format32bppPArgb);
			cachedTheme = null;
		}
		if (cachedTheme != theme || cachedDim != Settings.BackgroundDim)
		{
			using var layer = Graphics.FromImage(panelCache);
			layer.ScaleTransform(scale, scale);
			Draw(layer, theme, false);
			cachedDim = Settings.BackgroundDim;
			cachedTheme = theme;
		}
		g.ResetTransform(); // Caller restores the saved transform and rounded clip.
		g.DrawImageUnscaled(panelCache, 0, 0);
	}

	public void Draw(Graphics g, ExpressiveTheme theme, bool wrist)
	{
		Bitmap crop = wrist ? Wrist : Desktop;
		using var transform = g.Transform;
		if (transform.IsIdentity) g.DrawImageUnscaled(crop, 0, 0);
		else g.DrawImage(crop, 0, 0, crop.Width, crop.Height);
		Color tint = ExpressiveTheme.Blend(theme.Background, theme.Accent, .055f);
		float dim = Settings.BackgroundDim;
		if (wrist) dim = Math.Max(.72f, dim);
		using var shade = new SolidBrush(Color.FromArgb((int)(dim * 255), tint));
		g.FillRectangle(shade, 0, 0, crop.Width, crop.Height);
		if (!wrist)
		{
			// Titles sit directly on the image. Keep contrast even at zero dim.
			int top = (int)(255 * Math.Max(0, 1 - .20f / Math.Max(.01f, 1 - dim)));
			int title = (int)(255 * Math.Max(0, 1 - .31f / Math.Max(.01f, 1 - dim)));
			using var header = new LinearGradientBrush(new Rectangle(0, 0, 1, 280),
				Color.FromArgb(top, theme.Background), Color.FromArgb(0, theme.Background), 90f);
			header.InterpolationColors = new ColorBlend
			{
				Positions = new[] { 0f, .32f, .62f, 1f },
				Colors = new[] { Color.FromArgb(top, theme.Background), Color.FromArgb(top, theme.Background),
					Color.FromArgb(title, theme.Background), Color.FromArgb(0, theme.Background) }
			};
			g.FillRectangle(header, 0, 0, crop.Width, 279);
		}
	}
}
