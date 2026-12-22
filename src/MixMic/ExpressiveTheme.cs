using System;
using System.Drawing;
using System.Globalization;

namespace MixMic;

internal sealed class ExpressiveTheme
{
	public static readonly string[] Keys = { "orchid", "soda", "forest", "dusk", "custom" };

	// The stored preset key remains compatible with installations using 1.4.
	private static readonly ExpressiveTheme Cobalt = new ExpressiveTheme(
		0x151622, 0x232637, 0x30344B, 0x3E4360, 0x606580, 0xE8E7F5, 0xC6C7DB, 0xC4C9FF, 0xBAEEE5);
	private static readonly ExpressiveTheme Soda = new ExpressiveTheme(
		0x101D23, 0x1C2C34, 0x273D47, 0x3E5762, 0x526B73, 0xE2F3F9, 0xC9DDE4, 0xA2D8F4, 0xEDD1FF);
	private static readonly ExpressiveTheme Forest = new ExpressiveTheme(
		0x151D17, 0x232F27, 0x2F4034, 0x405544, 0x587160, 0xE9F6EB, 0xCBDCCD, 0xC0EDB3, 0xF9D7A7);
	private static readonly ExpressiveTheme Dusk = new ExpressiveTheme(
		0x211522, 0x332333, 0x463046, 0x604160, 0x785873, 0xF9EAF8, 0xE3C9DE, 0xFBC5EF, 0xFDCFB3);

	private static Color customSeed;
	private static ExpressiveTheme customPalette;

	public Color Background { get; }
	public Color Surface { get; }
	public Color Container { get; }
	public Color Hover { get; }
	public Color Outline { get; }
	public Color Text { get; }
	public Color Muted { get; }
	public Color Accent { get; }
	public Color OnAccent { get; }
	public Color Alternate { get; }
	internal Color ControlAccent { get; }
	internal Color ControlContainer { get; }
	public Color Warning { get; }
	public Color SurfaceLow { get; }
	public Color SurfaceHigh { get; }
	public Color SurfaceHighest { get; }
	public Color PrimaryContainer { get; }
	public Color OnPrimaryContainer { get; }
	public Color SecondaryContainer { get; }
	public Color OnSecondaryContainer { get; }
	public Color TertiaryContainer { get; }
	public Color OnTertiaryContainer { get; }
	public Color ErrorContainer { get; }
	public Color OnErrorContainer { get; }
	public Color InverseSurface { get; }
	public Color InverseOnSurface { get; }
	public Color Focus { get; }
	public Color OutlineVariant { get; }

	private static Color photoSeed;
	private static ExpressiveTheme photoPalette;
	private ExpressiveTheme black;
	private static readonly ExpressiveTheme Amber = new ExpressiveTheme(
		0x030100, 0x231610, 0x34201A, 0x553229, 0x744A38, 0xEAC2A5, 0xC89E85, 0xFFAD80, 0xF5C693);
	internal static ExpressiveTheme AtWrist(DateTime time) => ForWrist(Settings.NightAt(time) ? Amber : Current);
	public static ExpressiveTheme Wrist
	{
		get => AtWrist(DateTime.Now);
	}
	internal static ExpressiveTheme Transition(ExpressiveTheme a,ExpressiveTheme b,float t) =>
		new ExpressiveTheme(Blend(a.Background,b.Background,t),Blend(a.Surface,b.Surface,t),
			Blend(a.Container,b.Container,t),Blend(a.Hover,b.Hover,t),Blend(a.Outline,b.Outline,t),
			Blend(a.Text,b.Text,t),Blend(a.Muted,b.Muted,t),Blend(a.Accent,b.Accent,t),Blend(a.Alternate,b.Alternate,t),
			Blend(a.ControlAccent,b.ControlAccent,t));

	internal static ExpressiveTheme FromCover(Color seed)
	{
		if (seed.GetSaturation()<.11f) return null;
		Color bg=Blend(Rgb(0x080910),seed,.115f);
		Color surface=Blend(Rgb(0x16161E),seed,.17f);
		Color tile=Blend(Rgb(0x282833),seed,.27f);
		Color accent=Blend(seed,Color.White,.45f);
		accent=Readable(bg,accent,Blend(seed,Color.White,.70f));
		// The clock and waveform have a companion hue. Controls keep their album tint.
		float hue=seed.GetHue();
		Color companion=hue>=205 && hue<315 ? Rgb(0xFFD8B8) :
			hue<60 || hue>=315 ? Rgb(0xA5F2D8) : Rgb(0xE2CCFF);
		return new ExpressiveTheme(bg,surface,tile,Blend(tile,accent,.19f),Blend(tile,accent,.36f),
			Blend(Color.White,seed,.065f),Blend(Color.White,seed,.27f),accent,Blend(companion,accent,.09f),
			Blend(seed,Color.White,.70f));
	}

	internal static ExpressiveTheme ForWrist(ExpressiveTheme t)
	{
			if (!Settings.WristAmoled) return t;
			return t.black ??= new ExpressiveTheme(Color.Black, Blend(Color.Black, t.Surface, .4f),
				Blend(Color.Black, t.Container, .58f), t.Hover, t.Outline, t.Text, t.Muted, t.Accent, t.Alternate,t.ControlAccent);
	}
	public static ExpressiveTheme Current
	{
		get
		{
			if (!Wallpaper.Active || !Settings.MatchImage) return Get(Settings.Theme);
			return ImagePalette;
		}
	}

	public static ExpressiveTheme ImagePalette
	{
		get
		{
			Color seed = Wallpaper.Current.Seed;
			if (photoPalette == null || photoSeed != seed)
			{
				photoSeed = seed;
				Color background = Blend(Rgb(0x111117), seed, .09f);
				Color neutral = Blend(Rgb(0x26252E), seed, .20f);
				Color accent = Blend(seed, Color.White, .59f);
				Color complement = Color.FromArgb(seed.G, seed.B, seed.R);
				photoPalette = new ExpressiveTheme(background, Blend(background, neutral, .65f), neutral,
					Blend(neutral, accent, .18f), Blend(neutral, accent, .36f),
					Blend(Color.White, seed, .06f), Blend(Color.White, seed, .23f),
					accent, Blend(complement, Color.White, .62f));
			}
			return photoPalette;
		}
	}

	private ExpressiveTheme(int background, int surface, int container, int hover, int outline, int text,
		int muted, int accent, int alternate)
		: this(Rgb(background), Rgb(surface), Rgb(container), Rgb(hover), Rgb(outline), Rgb(text),
			Rgb(muted), Rgb(accent), Rgb(alternate)) { }

	private ExpressiveTheme(Color background, Color surface, Color container, Color hover, Color outline,
		Color text, Color muted, Color accent, Color alternate, Color? controlAccent=null)
	{
		Background = background;
		Surface = surface;
		Container = container;
		Hover = hover;
		Outline = outline;
		Text = text;
		Muted = muted;
		Accent = accent;
		OnAccent = Readable(accent, Blend(background, accent, .14f), Color.Black);
		Alternate = alternate;
		ControlAccent = controlAccent ?? alternate;
		ControlContainer = Blend(background, ControlAccent, .24f);
		Warning = Rgb(0xFFB5AE);
		SurfaceLow = Blend(background, surface, .66f);
		SurfaceHigh = Blend(surface, container, .78f);
		SurfaceHighest = Blend(container, text, .07f);
		Color colorShadow = Blend(background, accent, .12f);
		PrimaryContainer = Blend(colorShadow, accent, .29f);
		OnPrimaryContainer = Readable(PrimaryContainer, Blend(accent, Color.White, .42f), Color.White);
		SecondaryContainer = Blend(SurfaceHighest, muted, .07f);
		OnSecondaryContainer = Readable(SecondaryContainer, text, Color.White);
		TertiaryContainer = Blend(background, alternate, .24f);
		OnTertiaryContainer = Readable(TertiaryContainer, Blend(alternate, Color.White, .37f), Color.White);
		ErrorContainer = Blend(background, Rgb(0xF36168), .26f);
		OnErrorContainer = Readable(ErrorContainer, Rgb(0xFFDAD6), Color.White);
		InverseSurface = text;
		InverseOnSurface = Readable(InverseSurface, container, Color.Black);
		Focus = Readable(SurfaceHighest, alternate, Color.White);
		OutlineVariant = Blend(SurfaceHighest, outline, .43f);
	}

	public static ExpressiveTheme Get(string key)
	{
		switch (key)
		{
		case "soda": return Soda;
		case "forest": return Forest;
		case "dusk": return Dusk;
		case "custom":
			Color seed = ParseSeed(Settings.CustomColor);
			if (customPalette == null || customSeed != seed)
			{
				customSeed = seed;
				Color background = Blend(Rgb(0x131317), seed, 0.13f);
				Color neutral = Blend(Rgb(0x24232C), seed, 0.18f);
				Color accent = Blend(seed, Color.White, 0.58f);
				Color alternate = Blend(Rgb(0xFFC2AD), seed, 0.16f);
				customPalette = new ExpressiveTheme(background, Blend(background, neutral, 0.7f), neutral,
					Blend(neutral, accent, 0.18f), Blend(neutral, accent, 0.33f),
					Blend(Color.White, seed, 0.08f), Blend(Color.White, seed, 0.24f), accent, alternate);
			}
			return customPalette;
		default:
			return Cobalt;
		}
	}

	public static string Name(string key)
	{
		return key switch
		{
			"soda" => L.T("Soda", "Soda"),
			"forest" => L.T("Forêt", "Forest"),
			"dusk" => L.T("Crépuscule", "Dusk"),
			"custom" => L.T("Perso", "Custom"),
			_ => "Cobalt"
		};
	}

	public static Color ParseSeed(string hex)
	{
		string value = (hex ?? "").Trim().TrimStart('#');
		return value.Length == 6 && int.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb)
			? Rgb(rgb) : Cobalt.Accent;
	}

	private static Color Rgb(int rgb) => Color.FromArgb(unchecked((int)0xFF000000) | rgb);

	private static double Luminance(Color color)
	{
		double Linear(byte component)
		{
			double normalized = component / 255.0;
			return normalized <= .04045 ? normalized / 12.92 : Math.Pow((normalized + .055) / 1.055, 2.4);
		}
		return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
	}

	private static Color Readable(Color surface, Color ink, Color fallback)
	{
		double baseLight = Luminance(surface);
		bool Passes(Color color)
		{
			double light = Luminance(color);
			return (Math.Max(baseLight, light) + .05) / (Math.Min(baseLight, light) + .05) >= 4.5;
		}
		if (Passes(ink)) return ink;
		float lower = 0, upper = 1;
		for (int i = 0; i < 9; i++)
		{
			float midpoint = (lower + upper) * .5f;
			if (Passes(Blend(ink, fallback, midpoint))) upper = midpoint;
			else lower = midpoint;
		}
		return Blend(ink, fallback, upper);
	}

	public static Color Blend(Color from, Color to, float amount)
	{
		amount = Math.Max(0, Math.Min(1, amount));
		return Color.FromArgb(
			(int)Math.Round(from.R + (to.R - from.R) * amount),
			(int)Math.Round(from.G + (to.G - from.G) * amount),
			(int)Math.Round(from.B + (to.B - from.B) * amount));
	}
}
