using System;

namespace MixMic;

internal class VoiceChanger
{
	private const int Size = 8192;

	private const int Mask = 8191;

	private const int Marks = 256;

	private const int Delay = 1104;

	private const int MaxHalf = 400;

	private const int Hop = 240;

	private const int Breath = 240;

	private const int W = 240;

	private const int TauMin = 24;

	private const int TauMax = 172;

	public const double DelayMs = 23.0;

	public const int Custom = 3;

	private static readonly float[] PresetSemi = new float[3] { 0f, -4f, 4f };

	private static readonly float[] PresetTimbre = new float[3] { 0f, -11f, 12f };

	public volatile int Preset;

	public volatile float Semitones;

	public volatile float Timbre;

	public volatile bool Robot;

	private readonly float[] input = new float[8192];

	private readonly float[] env = new float[8192];

	private readonly float[] hp = new float[8192];

	private readonly float[] acc = new float[8192];

	private readonly float[] dec = new float[1024];

	private readonly float[] diff = new float[174];

	private readonly long[] markPos = new long[256];

	private readonly int[] markT = new int[256];

	private readonly int[] recent = new int[3];

	private readonly Random rnd = new Random(1);

	private long pos;

	private long markN;

	private long decN;

	private double synth;

	private double floor;

	private int period;

	private int sinceYin;

	private int hold;

	private int recentN;

	private float lp1;

	private float lp2;

	private float hpX;

	private float hpY;

	private float en;

	public float EffSemitones
	{
		get
		{
			int preset = Preset;
			if (preset != 1 && preset != 2)
			{
				return Semitones;
			}
			return PresetSemi[preset];
		}
	}

	public float EffTimbre
	{
		get
		{
			int preset = Preset;
			if (preset != 1 && preset != 2)
			{
				return Timbre;
			}
			return PresetTimbre[preset];
		}
	}

	public void Customize()
	{
		if (Preset != 3)
		{
			Semitones = EffSemitones;
			Timbre = EffTimbre;
			Preset = 3;
		}
	}

	public VoiceChanger()
	{
		Reset();
	}

	public void Reset()
	{
		Array.Clear(input, 0, 8192);
		Array.Clear(env, 0, 8192);
		Array.Clear(hp, 0, 8192);
		Array.Clear(acc, 0, 8192);
		Array.Clear(dec, 0, dec.Length);
		pos = (markN = (decN = 0L));
		synth = 0.0;
		period = (sinceYin = (hold = (recentN = 0)));
		lp1 = (lp2 = (hpX = (hpY = (en = 0f))));
		floor = 1E-06;
	}

	public void Process(float[] b, int n)
	{
		int preset = Preset;
		if (preset <= 0 || preset > 3)
		{
			return;
		}
		float alpha = (float)Math.Pow(2.0, (double)Math.Max(-12f, Math.Min(12f, EffSemitones)) / 12.0);
		float beta = 1f + Math.Max(-30f, Math.Min(30f, EffTimbre)) / 100f;
		int num = n / 2;
		for (int i = 0; i < num; i++)
		{
			float num2 = (b[2 * i] + b[2 * i + 1]) * 0.5f;
			input[pos & 0x1FFF] = num2;
			float num3 = num2 - hpX + 0.995f * hpY;
			hpX = num2;
			hpY = num3;
			en += 0.08f * (num3 * num3 - en);
			env[pos & 0x1FFF] = en;
			hp[pos & 0x1FFF] = num3;
			lp1 += 0.1227f * (num3 - lp1);
			lp2 += 0.1227f * (lp1 - lp2);
			if ((pos & 3) == 0)
			{
				dec[decN++ & 0x3FF] = lp2;
			}
			pos++;
			if (++sinceYin >= 240)
			{
				sinceYin = 0;
				period = Detect();
			}
		}
		Mark();
		long num4 = pos - 1104;
		while (synth - 400.0 < (double)num4)
		{
			Grain(alpha, beta);
		}
		long num5 = num4 - num;
		for (int j = 0; j < num; j++)
		{
			long num6 = num5 + j;
			float num7 = 0f;
			if (num6 >= 0)
			{
				int num8 = (int)(num6 & 0x1FFF);
				num7 = acc[num8];
				acc[num8] = 0f;
			}
			b[2 * j] = (b[2 * j + 1] = num7);
		}
	}

	private void Mark()
	{
		if (markN == 0)
		{
			markPos[0] = 0L;
			markT[0] = 0;
			markN = 1L;
		}
		while (true)
		{
			long num = markPos[(markN - 1) % 256];
			int num2 = markT[(markN - 1) % 256];
			int num3 = period;
			long num13;
			if (num3 > 0)
			{
				bool flag = num2 == 0;
				long num4 = num + num3;
				long num5 = (flag ? (num + num3 / 2) : (num4 - num3 / 5));
				long num6 = (flag ? (num + num3 * 3 / 2) : (num4 + num3 / 5));
				int num7 = Math.Min(num3, 400) / 2;
				if (num6 + num7 >= pos)
				{
					break;
				}
				double num8 = 1E-20;
				for (long num9 = num5; num9 <= num6; num9++)
				{
					num8 = Math.Max(num8, env[num9 & 0x1FFF]);
				}
				double num10 = 0.0;
				if (!flag)
				{
					for (int i = -num7; i < num7; i++)
					{
						float num11 = hp[(num + i) & 0x1FFF];
						num10 += (double)(num11 * num11);
					}
				}
				double num12 = double.MinValue;
				num13 = num4;
				for (long num14 = num5; num14 <= num6; num14++)
				{
					double num15 = (double)env[num14 & 0x1FFF] / num8;
					if (!flag)
					{
						double num16 = 0.0;
						double num17 = 0.0;
						for (int j = -num7; j < num7; j += 2)
						{
							float num18 = hp[(num + j) & 0x1FFF];
							float num19 = hp[(num14 + j) & 0x1FFF];
							num16 += (double)(num18 * num19);
							num17 += (double)(num19 * num19);
						}
						num15 = num16 / Math.Sqrt(num10 * 0.5 * num17 + 1E-20) + 0.3 * num15;
					}
					if (num15 > num12)
					{
						num12 = num15;
						num13 = num14;
					}
				}
			}
			else
			{
				num13 = num + 180 + rnd.Next(120);
				if (num13 >= pos)
				{
					break;
				}
			}
			markPos[markN % 256] = num13;
			markT[markN % 256] = num3;
			markN++;
		}
	}

	private void Grain(float alpha, float beta)
	{
		long num = (long)Math.Round(synth);
		long num2 = Math.Max(0L, markN - 256);
		long num3 = markN - 1;
		long num4 = pos - (long)Math.Ceiling(540.0) - 2;
		while (num3 > num2 && (markPos[num3 % 256] > num || markPos[num3 % 256] > num4))
		{
			num3--;
		}
		if (num3 + 1 < markN && markPos[(num3 + 1) % 256] <= num4 && markPos[(num3 + 1) % 256] - num < num - markPos[num3 % 256])
		{
			num3++;
		}
		long num5 = markPos[num3 % 256];
		int num6 = markT[num3 % 256];
		int num8;
		double num9;
		float num10;
		if (num6 > 0)
		{
			int num7 = num6;
			if (num3 + 1 < markN && markT[(num3 + 1) % 256] > 0)
			{
				num7 = (int)Math.Max((double)num6 * 0.7, Math.Min((double)num6 * 1.3, markPos[(num3 + 1) % 256] - num5));
			}
			num8 = Math.Min(num7, 400);
			num9 = (Robot ? 400.0 : ((double)num7)) / (double)alpha;
			num10 = (float)(1.0 / Math.Sqrt(alpha));
		}
		else
		{
			num8 = 240;
			num9 = 180 + rnd.Next(120);
			num10 = (float)(num9 / 240.0);
		}
		for (int i = -num8 + 1; i < num8; i++)
		{
			double num11 = (float)num5 + beta * (float)i;
			long num12 = (long)Math.Floor(num11);
			float num13 = (float)(num11 - (double)num12);
			float num14 = input[num12 & 0x1FFF] + (input[(num12 + 1) & 0x1FFF] - input[num12 & 0x1FFF]) * num13;
			float num15 = 0.5f + 0.5f * (float)Math.Cos(Math.PI * (double)i / (double)num8);
			acc[(num + i) & 0x1FFF] += num10 * num15 * num14;
		}
		synth += num9;
	}

	private int Detect()
	{
		if (decN < 413)
		{
			return 0;
		}
		long num = decN - 240 - 172 - 1;
		double num2 = 0.0;
		for (int i = 0; i < 240; i++)
		{
			float num3 = dec[(num + i) & 0x3FF];
			num2 += (double)(num3 * num3);
		}
		num2 /= 240.0;
		floor = ((num2 < floor) ? num2 : (floor * 1.0023));
		if (floor < 1E-11)
		{
			floor = 1E-11;
		}
		bool flag = num2 > floor * 8.0 && num2 > 1E-10;
		int num4 = 0;
		if (flag)
		{
			double num5 = 0.0;
			for (int j = 1; j <= 173; j++)
			{
				double num6 = 0.0;
				for (int k = 0; k < 240; k++)
				{
					float num7 = dec[(num + k) & 0x3FF] - dec[(num + k + j) & 0x3FF];
					num6 += (double)(num7 * num7);
				}
				num5 += num6;
				diff[j] = ((num5 > 0.0) ? ((float)(num6 * (double)j / num5)) : 1f);
			}
			int num8 = 0;
			for (int l = 24; l <= 172; l++)
			{
				if (diff[l] < 0.25f)
				{
					num8 = LocalMin(l);
					break;
				}
			}
			if (num8 == 0)
			{
				int num9 = 24;
				for (int m = 25; m <= 172; m++)
				{
					if (diff[m] < diff[num9])
					{
						num9 = m;
					}
				}
				if (diff[num9] < 0.5f)
				{
					num8 = num9;
					int num10 = LocalMin(num9 / 2);
					if (num10 >= 24 && diff[num10] < diff[num9] + 0.12f)
					{
						num8 = num10;
					}
				}
			}
			if (num8 > 0 && period > 0)
			{
				double num11 = (double)num8 * 4.0 / (double)period;
				if ((num11 > 1.8 && num11 < 2.2) || (num11 > 0.45 && num11 < 0.55))
				{
					int num12 = LocalMin((int)Math.Round((double)period / 4.0));
					if (num12 >= 24 && num12 <= 172 && diff[num12] < 0.5f)
					{
						num8 = num12;
					}
				}
			}
			if (num8 > 0)
			{
				double num13 = 0.0;
				if (num8 > 1 && num8 <= 172)
				{
					double num14 = diff[num8 - 1];
					double num15 = diff[num8];
					double num16 = diff[num8 + 1];
					double num17 = num14 - 2.0 * num15 + num16;
					if (num17 > 1E-09)
					{
						num13 = Math.Max(-0.5, Math.Min(0.5, 0.5 * (num14 - num16) / num17));
					}
				}
				num4 = (int)Math.Round(((double)num8 + num13) * 4.0);
			}
		}
		if (num4 > 0)
		{
			hold = 4;
			recent[recentN++ % 3] = num4;
			if (recentN >= 3)
			{
				int val = recent[0];
				int val2 = recent[1];
				int val3 = recent[2];
				num4 = Math.Max(Math.Min(val, val2), Math.Min(Math.Max(val, val2), val3));
			}
			return num4;
		}
		if (hold > 0 && flag && period > 0)
		{
			hold--;
			return period;
		}
		recentN = 0;
		hold = 0;
		return 0;
	}

	private int LocalMin(int tau)
	{
		tau = Math.Max(24, Math.Min(172, tau));
		while (tau < 172 && diff[tau + 1] < diff[tau])
		{
			tau++;
		}
		while (tau > 24 && diff[tau - 1] < diff[tau])
		{
			tau--;
		}
		return tau;
	}
}
