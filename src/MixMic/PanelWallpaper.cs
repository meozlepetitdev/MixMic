using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

namespace MixMic;

internal sealed partial class Panel
{
	public Action PickWallpaper;
	public bool PhotoBusy, PhotoError;

	internal void PreviewWallpaper()
	{
		Navigate(7);
		SettingsPage(4);
	}

	private void RemoveWallpaper()
	{
		try
		{
			Wallpaper.Remove();
			PhotoError = false;
		}
		catch (Exception error) when (Wallpaper.ImageError(error)) { PhotoError = true; }
		Redraw();
	}

	private void DrawWallpaperCover(Rectangle art)
	{
		Bitmap photo = Wallpaper.Current.Desktop;
		int side = photo.Height;
		g.DrawImage(photo, art, new Rectangle((photo.Width - side) / 2, 0, side, side), GraphicsUnit.Pixel);
	}

	private void DrawWallpaper()
	{
		bool active = Wallpaper.Active;
		bool editable = active && !PhotoBusy;
		Button("photo-back", new RectangleF(32, 124, 55, 50), "", () => SettingsPage(ParentPage), glyph: "back", persist: false);
		Text(L.T("Image de fond", "Background image"), new RectangleF(105, 121, 700, 57), 35, Theme.Text, true);

		Card(new RectangleF(32, 194, 610, 416), Theme.SurfaceLow, 36);
		Rectangle preview = new Rectangle(54, 216, 566, 294);
		GraphicsState state = g.Save();
		using (var clip = RoundPath(preview, 24)) g.SetClip(clip, CombineMode.Intersect);
		if (active)
		{
			g.DrawImage(Wallpaper.Current.Desktop, preview, new Rectangle(0, 28, 1280, 664), GraphicsUnit.Pixel);
			Card(new RectangleF(74, 434, 174, 56), Theme.Background, 28);
			Color[] tones = { Theme.Accent, Theme.Alternate, Theme.Container, Theme.Text };
			for (int i = 0; i < tones.Length; i++)
				Card(new RectangleF(88 + 38 * i, 446, 32, 32), tones[i], 16);
		}
		else
		{
			Card(preview, Theme.Container, 24);
			Card(new RectangleF(289, 260, 96, 96), Theme.PrimaryContainer, 36);
			Glyph(g, "photo", 337, 308, 49, Theme.OnPrimaryContainer);
			Text(L.T("Choisis une image sur ton PC", "Choose an image on your PC"),
				new RectangleF(70, 371, 534, 39), 24, Theme.Text, true, StringAlignment.Center);
			Text(L.T("JPG, PNG, BMP ou GIF fixe · 32 Mo max.", "JPG, PNG, BMP or still GIF · 32 MB max."),
				new RectangleF(70, 413, 534, 34), 18, Theme.Muted, false, StringAlignment.Center);
		}
		if (PhotoError && !PhotoBusy)
		{
			Card(new RectangleF(66, 228, 542, 62), Theme.Background, 18);
			Text(L.T("Échec du changement. Vérifie le fichier et sa taille.", "Change failed. Check the file and its size."),
				new RectangleF(74, 228, 526, 62), 17, Theme.Text, true, StringAlignment.Center, true);
		}
		g.Restore(state);

		bool canRemove = active || PhotoError && File.Exists(Wallpaper.Location);
		string action = PhotoBusy ? L.T("Chargement…", "Loading…") : active ?
			L.T("Changer l’image", "Change image") : L.T("Choisir une image", "Choose image");
		Button("choose-photo", new RectangleF(54, 530, canRemove ? 348 : 566, 58), action, PickWallpaper,
			filled: true, glyph: "photo", enabled: !PhotoBusy, persist: false);
		if (canRemove)
			Button("clear-photo", new RectangleF(414, 530, 206, 58), L.T("Retirer", "Remove"),
				RemoveWallpaper, glyph: "close", enabled: !PhotoBusy);

		Card(new RectangleF(660, 194, 588, 416), Theme.SurfaceLow, 36);
		SettingsToggleRow("photo-colors", new RectangleF(682, 216, 544, 79), 0, 2,
			L.T("Couleurs de l’image", "Image colors"), L.T("Adapter la palette au fond", "Match the palette to the image"),
			active && Settings.MatchImage, () => Settings.MatchImage = !Settings.MatchImage, editable);
		SettingsToggleRow("photo-wrist", new RectangleF(682, 299, 544, 79), 1, 2,
			L.T("Fond sur la montre", "Watch background"), Settings.WristAmoled
				? L.T("Masqué par le mode AMOLED", "Hidden by AMOLED mode")
				: L.T("Afficher aussi l’image au poignet", "Show the image on your wrist too"),
			active && Settings.WristImage && !Settings.WristAmoled, () => Settings.WristImage = !Settings.WristImage,
			editable && !Settings.WristAmoled);
		Slider("photo-dim", new RectangleF(697, 411, 514, 68), L.T("Assombrir le fond", "Darken background"),
			Settings.BackgroundDim, value => Settings.BackgroundDim = value, enabled: editable);
		Slider("photo-opacity", new RectangleF(697, 506, 514, 68), L.T("Opacité des cartes", "Card opacity"),
			Settings.CardOpacity, value => Settings.CardOpacity = value, enabled: editable);
	}
}
