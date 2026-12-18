using System;
using System.Drawing;
using System.Globalization;

namespace MixMic;

internal sealed class ExpressiveTheme
{
	public static readonly string[] Keys = { "orchid", "soda", "forest", "dusk", "custom" };

	private static readonly ExpressiveTheme Orchid = new ExpressiveTheme(
		0x17131C, 0x231E29, 0x302837, 0x443650, 0x51445C, 0xF6EDF8, 0xCEC2D3, 0xDCC1FF, 0xFFB6A1);
	private static readonly ExpressiveTheme Soda = new ExpressiveTheme(
		0x141820, 0x1D2634, 0x26374A, 0x334D66, 0x41586B, 0xEEF4FF, 0xBBCBDF, 0xA6DBFF, 0xF7B6DC);
	private static readonly ExpressiveTheme Forest = new ExpressiveTheme(
		0x131A17, 0x1D2A22, 0x28382D, 0x384E3E, 0x415949, 0xEEF5EE, 0xB9CCBE, 0xBCEDB8, 0xF5D49E);
	private static readonly ExpressiveTheme Dusk = new ExpressiveTheme(
		0x1B1414, 0x2C2022, 0x3B292D, 0x533640, 0x624753, 0xFFF0EE, 0xDEC0C6, 0xFFC1A7, 0xE2B8FF);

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
	public Color Warning { get; }

	public static ExpressiveTheme Current => Get(Settings.Theme);

	private ExpressiveTheme(int background, int surface, int container, int hover, int outline, int text,
		int muted, int accent, int alternate)
		: this(Rgb(background), Rgb(surface), Rgb(container), Rgb(hover), Rgb(outline), Rgb(text),
			Rgb(muted), Rgb(accent), Rgb(alternate)) { }

	private ExpressiveTheme(Color background, Color surface, Color container, Color hover, Color outline,
		Color text, Color muted, Color accent, Color alternate)
	{
		Background = background;
		Surface = surface;
		Container = container;
		Hover = hover;
		Outline = outline;
		Text = text;
		Muted = muted;
		Accent = accent;
		OnAccent = Rgb(0x21182B);
		Alternate = alternate;
		Warning = Rgb(0xFFB5AE);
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
			return Orchid;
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
			_ => L.T("Orchidée", "Orchid")
		};
	}

	public static Color ParseSeed(string hex)
	{
		string value = (hex ?? "").Trim().TrimStart('#');
		return value.Length == 6 && int.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb)
			? Rgb(rgb) : Orchid.Accent;
	}

	private static Color Rgb(int rgb) => Color.FromArgb(unchecked((int)0xFF000000) | rgb);

	public static Color Blend(Color from, Color to, float amount)
	{
		amount = Math.Max(0, Math.Min(1, amount));
		return Color.FromArgb(
			(int)Math.Round(from.R + (to.R - from.R) * amount),
			(int)Math.Round(from.G + (to.G - from.G) * amount),
			(int)Math.Round(from.B + (to.B - from.B) * amount));
	}
}

internal static class ExpressiveMotion
{
	public const int MoveMilliseconds = 260;
	public const int PressMilliseconds = 210;

	public static float Spring(float time)
	{
		if (time <= 0f) return 0f;
		if (time >= 1f) return 1f;
		double phase = time * 10.1;
		return (float)(1 - Math.Exp(-time * 6.4) * (Math.Cos(phase) + 0.63 * Math.Sin(phase)));
	}

	public static float Ease(float time)
	{
		time = Math.Max(0f, Math.Min(1f, time));
		return 1f - (1f - time) * (1f - time) * (1f - time);
	}
}
