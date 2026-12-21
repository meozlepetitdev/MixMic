using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace MixMic;

internal static class WallpaperTests
{
	private static void Assert(bool ok, string detail)
	{
		if (!ok) throw new Exception(detail);
	}

	[STAThread]
	private static void Main()
	{
		L.Set("fr");
		Settings.Dir = Path.Combine(Path.GetTempPath(), "MixMic-theme-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Settings.Dir);
		try { Check(); }
		finally
		{
			Wallpaper.Use(null);
			Directory.Delete(Settings.Dir, true);
		}
		Console.WriteLine("Wallpaper tests passed");
	}

	private static void Check()
	{
		Settings.ReduceMotion = true;
		Settings.Theme = "forest";
		var original = ExpressiveTheme.Current;
		string file = Path.Combine(Settings.Dir, "source.png");
		using (var bitmap = new Bitmap(1280, 720))
		{
			using var art = new MaterialPaint.AlbumLandscape();
			using var graphics = Graphics.FromImage(bitmap);
			graphics.Clear(Color.FromArgb(22, 185, 74));
			bitmap.Save(file, ImageFormat.Png);
			Wallpaper.Use(Wallpaper.Read(file, true));
			Assert(Wallpaper.Current.Seed.G > 160 && Wallpaper.Current.Seed.R < 40, "Dominant green");
			art.Draw(graphics, new Rectangle(0, -235, 1280, 1280), ExpressiveTheme.Get("dusk"));
			bitmap.Save(file, ImageFormat.Png);
		}
		Wallpaper.Use(Wallpaper.Read(file, true));
		Color seed = Wallpaper.Current.Seed;
		Assert(Wallpaper.Current.Desktop.Size == new Size(1280, 720), "Desktop crop");
		Assert(Wallpaper.Current.Wrist.Size == new Size(WristView.W, WristView.H), "Watch crop");
		var palette = ExpressiveTheme.Current;
		Assert(palette != original && palette == ExpressiveTheme.Current, "Cached palette");
		string bad = Path.Combine(Settings.Dir, "bad.jpg");
		File.WriteAllText(bad, "not a photo");
		bool rejected = false;
		try { using var image = Wallpaper.Read(bad, true); }
		catch (Exception error) when (Wallpaper.ImageError(error)) { rejected = true; }
		Assert(rejected, "Invalid image accepted");
		Wallpaper.Use(null);
		Wallpaper.Use(Wallpaper.Read(Wallpaper.Location, false));
		Assert(Wallpaper.Current.Seed == seed, "Previous wallpaper not restored");
		Program.Shots(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "demo-photo"));

		using var engine = new Engine("Spotify", "Steam Streaming Microphone");
		using var media = new Media();
		using var perf = new Perf();
		using var panel = new Panel(engine, new Vr(), media, perf);
		panel.PreviewWallpaper();
		void Refresh() { do { panel.Update(); } while (panel.Busy); }
		void Click(int x, int y)
		{
			Refresh();
			panel.Pointer(new Point(x, y), true);
			panel.Up();
			Refresh();
		}
		panel.PreviewAppearance(false);
		Click(371, 257);
		Assert(Settings.Theme == "orchid" && !Settings.MatchImage, "Choose cobalt");
		Click(681, 257);
		Assert(Settings.Theme == "forest", "Choose forest");
		Click(1145, 257);
		Assert(Settings.MatchImage && Settings.Theme == "forest", "Restore wallpaper palette");
		panel.SetScale(1.25f);
		Refresh();
		Assert(panel.Image.Width == 1600, "VR panel scale");
		panel.Image.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "demo-photo", "palettes-vr.png"));
		panel.SetScale(1);
		panel.Updater = new Updater { State = Updater.Available, Latest = "1.8.3" };
		panel.DismissUpdate = () => Settings.DismissedVersion = panel.Updater.Latest;
		Refresh();
		panel.Image.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "demo-photo", "notification.png"));
		Click(516, 59);
		Assert(panel.Tab == 9, "Open updates");
		panel.PreviewAppearance(false);
		Click(831, 61);
		Assert(panel.PendingVersion == "", "Dismiss update");
		panel.Updater.Latest = "1.8.4";
		Assert(panel.PendingVersion == "1.8.4", "Next update is visible");
		panel.Updater = null;
		Click(1050, 152);
		Click(945, 250);
		Assert(!Settings.MatchImage && ExpressiveTheme.Current == original, "Manual palette");
		Click(945, 340);
		Assert(!Settings.WristImage, "Watch toggle");
		Settings.BackgroundDim = .61f;
		Settings.CardOpacity = .32f;
		Settings.Save(engine);
		Settings.DismissedVersion = "";
		Settings.MatchImage = Settings.WristImage = true;
		Settings.BackgroundDim = Settings.CardOpacity = 0;
		Settings.Load(engine);
		Assert(Settings.DismissedVersion == "1.8.3", "Dismissal persisted");
		Assert(!Settings.MatchImage && !Settings.WristImage && Settings.BackgroundDim == .61f &&
			Settings.CardOpacity == .32f, "Preferences not saved");
		Click(504, 550);
		Assert(!Wallpaper.Active && !File.Exists(Wallpaper.Location) && File.Exists(file), "Remove only cached copy");
		panel.Image.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "demo-photo", "empty.png"));

		using var white = new Bitmap(432, 768);
		using (var g = Graphics.FromImage(white)) g.Clear(Color.White);
		white.Save(file, ImageFormat.Png);
		Wallpaper.Use(Wallpaper.Read(file, true));
		Settings.BackgroundDim = Settings.CardOpacity = 0;
		Settings.MatchImage = true;
		Refresh();
		Assert(panel.Image.GetPixel(300, 75).R < 100 && panel.Image.GetPixel(530, 150).R < 115,
			"Bright wallpaper behind header");
		Assert(Wallpaper.Current.Seed.GetSaturation() < .01, "Grayscale fallback");
		using var wrist = new WristView(engine, media);
		var time = new DateTime(2026, 12, 21, 12, 0, 0);
		wrist.Render(time);
		int solid = wrist.Image.GetPixel(200, 125).ToArgb();
		Settings.WristImage = true;
		Assert(wrist.Render(time) && wrist.Image.GetPixel(200, 125).ToArgb() != solid, "Watch wallpaper refresh");
		var desktop = ExpressiveTheme.Current;
		Settings.WristAmoled = true;
		Assert(wrist.Render(time) && wrist.Image.GetPixel(200, 125).ToArgb() == Color.Black.ToArgb(),
			"Pure black watch with a bright wallpaper");
		Assert(ExpressiveTheme.Current == desktop && Settings.WristImage, "Desktop and image preference unchanged");
		Settings.WristAmoled = false;
		Assert(wrist.Render(time) && wrist.Image.GetPixel(200, 125).ToArgb() != solid, "Restored wallpaper");
	}
}
