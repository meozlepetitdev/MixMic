using System;

namespace MixMic;

internal class Fft
{
	private readonly int n;

	private readonly float[] cos;

	private readonly float[] sin;

	private readonly int[] rev;

	public Fft(int size)
	{
		n = size;
		cos = new float[n / 2];
		sin = new float[n / 2];
		rev = new int[n];
		int i;
		for (i = 0; 1 << i < n; i++)
		{
		}
		for (int j = 0; j < n / 2; j++)
		{
			cos[j] = (float)Math.Cos(Math.PI * 2.0 * (double)j / (double)n);
			sin[j] = (float)(0.0 - Math.Sin(Math.PI * 2.0 * (double)j / (double)n));
		}
		for (int k = 0; k < n; k++)
		{
			int num = 0;
			for (int l = 0; l < i; l++)
			{
				if (((k >> l) & 1) != 0)
				{
					num |= 1 << i - 1 - l;
				}
			}
			rev[k] = num;
		}
	}

	public void Forward(float[] re, float[] im)
	{
		for (int i = 0; i < n; i++)
		{
			int num = rev[i];
			if (num > i)
			{
				float num2 = re[i];
				re[i] = re[num];
				re[num] = num2;
				num2 = im[i];
				im[i] = im[num];
				im[num] = num2;
			}
		}
		for (int num3 = 2; num3 <= n; num3 <<= 1)
		{
			int num4 = num3 >> 1;
			int num5 = n / num3;
			for (int j = 0; j < n; j += num3)
			{
				int num6 = 0;
				int num7 = 0;
				while (num6 < num4)
				{
					int num8 = j + num6;
					int num9 = num8 + num4;
					float num10 = cos[num7];
					float num11 = sin[num7];
					float num12 = re[num9] * num10 - im[num9] * num11;
					float num13 = re[num9] * num11 + im[num9] * num10;
					re[num9] = re[num8] - num12;
					im[num9] = im[num8] - num13;
					re[num8] += num12;
					im[num8] += num13;
					num6++;
					num7 += num5;
				}
			}
		}
	}
}
