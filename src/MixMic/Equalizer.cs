using System;

namespace MixMic;

internal class Equalizer
{
	public class Preset
	{
		public string Name;

		public string Hint;

		public float[] Gains;
	}

	public const int Bands = 10;

	public const int Rate = 48000;

	public const float Range = 12f;

	private const double Q = 1.41;

	public static readonly double[] Freq = new double[10] { 31.25, 62.5, 125.0, 250.0, 500.0, 1000.0, 2000.0, 4000.0, 8000.0, 16000.0 };

	public static readonly string[] Labels = new string[10] { "31", "62", "125", "250", "500", "1k", "2k", "4k", "8k", "16k" };

	public static readonly Preset[] Presets;

	private volatile float[] target = new float[10];

	private volatile bool enabled;

	public volatile float PreampDb;

	private readonly double[] cur = new double[10];

	private readonly double[,] c = new double[10, 5];

	private readonly double[,] z = new double[10, 4];

	private double pre = 1.0;

	private double preGoal = 1.0;

	private bool running;

	private static readonly double[] tmp;

	public bool Enabled
	{
		get
		{
			return enabled;
		}
		set
		{
			enabled = value;
		}
	}

	public float[] Gains => (float[])target.Clone();

	private static Preset P(string name, string hint, params float[] g)
	{
		Preset preset = new Preset();
		preset.Name = name;
		preset.Hint = hint;
		preset.Gains = g;
		return preset;
	}

	public void SetGains(float[] g)
	{
		float[] array = new float[10];
		for (int i = 0; i < 10; i++)
		{
			array[i] = Math.Max(-12f, Math.Min(12f, g[i]));
		}
		target = array;
	}

	public static bool Same(float[] a, float[] b)
	{
		for (int i = 0; i < 10; i++)
		{
			if (Math.Abs(a[i] - b[i]) > 0.01f)
			{
				return false;
			}
		}
		return true;
	}

	private static void Bell(double f, double db, double[] o)
	{
		double num = Math.Pow(10.0, db / 40.0);
		double num2 = Math.PI * 2.0 * f / 48000.0;
		double num3 = Math.Cos(num2);
		double num4 = Math.Sin(num2) / 2.82;
		double num5 = 1.0 + num4 / num;
		o[0] = (1.0 + num4 * num) / num5;
		o[1] = -2.0 * num3 / num5;
		o[2] = (1.0 - num4 * num) / num5;
		o[3] = -2.0 * num3 / num5;
		o[4] = (1.0 - num4 / num) / num5;
	}

	public static double Response(float[] gains, double f)
	{
		double num = Math.PI * 2.0 * f / 48000.0;
		double num2 = 0.0;
		double[] array = new double[5];
		double num3 = Math.Cos(num);
		double num4 = Math.Sin(num);
		double num5 = Math.Cos(2.0 * num);
		double num6 = Math.Sin(2.0 * num);
		for (int i = 0; i < 10; i++)
		{
			if (!((double)Math.Abs(gains[i]) < 0.01))
			{
				Bell(Freq[i], gains[i], array);
				double num7 = array[0] + array[1] * num3 + array[2] * num5;
				double num8 = (0.0 - array[1]) * num4 - array[2] * num6;
				double num9 = 1.0 + array[3] * num3 + array[4] * num5;
				double num10 = (0.0 - array[3]) * num4 - array[4] * num6;
				num2 += 10.0 * Math.Log10((num7 * num7 + num8 * num8) / (num9 * num9 + num10 * num10));
			}
		}
		return num2;
	}

	public static double Preamp(float[] gains)
	{
		double num = 0.0;
		for (int i = 0; i <= 48; i++)
		{
			num += Response(gains, 100.0 * Math.Pow(80.0, (double)i / 48.0));
		}
		return Math.Max(-9.0, Math.Min(6.0, (0.0 - num) / 49.0));
	}

	public void Process(float[] b, int n)
	{
		float[] array = target;
		bool flag = enabled;
		bool flag2 = false;
		bool flag3 = true;
		float[] array2 = new float[10];
		for (int i = 0; i < 10; i++)
		{
			double num = (flag ? array[i] : 0f);
			double num2 = num - cur[i];
			if (Math.Abs(num2) > 1E-06)
			{
				cur[i] += Math.Max(-0.5, Math.Min(0.5, num2));
				lock (tmp)
				{
					Bell(Freq[i], cur[i], tmp);
					for (int j = 0; j < 5; j++)
					{
						c[i, j] = tmp[j];
					}
				}
				flag2 = true;
			}
			if (Math.Abs(cur[i]) > 1E-06)
			{
				flag3 = false;
			}
			array2[i] = (float)cur[i];
		}
		if (flag2)
		{
			double num3 = Preamp(array2);
			PreampDb = (float)num3;
			preGoal = Math.Pow(10.0, num3 / 20.0);
		}
		if (!flag3 && !running)
		{
			Array.Clear(z, 0, z.Length);
			running = true;
		}
		if (flag3 && running && Math.Abs(pre - 1.0) < 0.0001)
		{
			running = false;
			pre = (preGoal = 1.0);
		}
		if (!running)
		{
			return;
		}
		double num4 = (preGoal - pre) / (double)Math.Max(1, n / 2);
		for (int k = 0; k < n; k += 2)
		{
			double num5 = b[k];
			double num6 = b[k + 1];
			for (int l = 0; l < 10; l++)
			{
				if (cur[l] != 0.0)
				{
					double num7 = c[l, 0] * num5 + z[l, 0];
					z[l, 0] = c[l, 1] * num5 - c[l, 3] * num7 + z[l, 1];
					z[l, 1] = c[l, 2] * num5 - c[l, 4] * num7;
					num5 = num7;
					num7 = c[l, 0] * num6 + z[l, 2];
					z[l, 2] = c[l, 1] * num6 - c[l, 3] * num7 + z[l, 3];
					z[l, 3] = c[l, 2] * num6 - c[l, 4] * num7;
					num6 = num7;
				}
			}
			pre += num4;
			num5 *= pre;
			num6 *= pre;
			b[k] = (float)num5;
			b[k + 1] = (float)num6;
		}
		for (int m = 0; m < 10; m++)
		{
			for (int num8 = 0; num8 < 4; num8++)
			{
				if (Math.Abs(z[m, num8]) < 1E-25)
				{
					z[m, num8] = 0.0;
				}
			}
		}
	}

	static Equalizer()
	{
		Preset[] array = new Preset[8];
		string name = L.T("Plat", "Flat");
		string hint = L.T("Aucune correction", "No correction");
		float[] g = new float[10];
		array[0] = P(name, hint, g);
		array[1] = P("VRChat", L.T("Retire l'infra-basse, plus net une fois compressé", "Removes sub-bass, cleaner once compressed"), -12f, -7f, -2f, 0f, 0f, 1f, 2f, 3f, 1f, -4f);
		array[2] = P(L.T("Basses", "Bass"), L.T("Plus de rondeur", "Fuller sound"), 6f, 5f, 4f, 2f, 0f, 0f, 0f, 0f, 0f, 0f);
		array[3] = P(L.T("Aigus", "Treble"), L.T("Plus de brillance", "More sparkle"), 0f, 0f, 0f, 0f, 0f, 0f, 2f, 4f, 5f, 6f);
		array[4] = P(L.T("Chant", "Vocals"), L.T("Les voix du morceau en avant", "Brings the song's vocals forward"), -3f, -2f, -1f, 1f, 3f, 4f, 3f, 1f, 0f, -1f);
		array[5] = P(L.T("Électro", "Electro"), L.T("Basses et aigus marqués", "Strong bass and treble"), 5f, 4f, 1f, 0f, -2f, 0f, 1f, 2f, 4f, 4f);
		array[6] = P(L.T("Rock", "Rock"), L.T("Guitares et batterie présentes", "Punchy guitars and drums"), 4f, 3f, 2f, 0f, -1f, -1f, 1f, 3f, 4f, 4f);
		array[7] = P(L.T("Douceur", "Soft"), L.T("Moins agressif, pour l'écoute longue", "Less harsh, for long listening"), 0f, 0f, 1f, 1f, 0f, -1f, -3f, -4f, -4f, -5f);
		Presets = array;
		tmp = new double[5];
	}
}
