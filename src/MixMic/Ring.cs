using System;

namespace MixMic;

internal class Ring
{
	private const int Cap = 48000;

	private readonly float[] buf = new float[96000];

	private readonly int min;

	private readonly int limit;

	private readonly int max;

	private int target;

	private int calm;

	private long write;

	private double read;

	private bool primed;

	public int Underruns;

	public double DelayMs
	{
		get
		{
			lock (buf)
			{
				return primed ? (((double)write - read) / 48.0) : 0.0;
			}
		}
	}

	public Ring(int min, int limit, int max)
	{
		this.min = (target = min);
		this.limit = limit;
		this.max = max;
	}

	public static Ring Music()
	{
		return new Ring(2880, 4800, 14400);
	}

	public static Ring Voice()
	{
		return new Ring(720, 3840, 5760);
	}

	public void Write(float[] b, int n)
	{
		lock (buf)
		{
			int num = 0;
			while (num < n)
			{
				int num2 = (int)(write % 48000) * 2;
				buf[num2] = b[num];
				buf[num2 + 1] = b[num + 1];
				num += 2;
				write++;
			}
			if ((double)write - read > (double)max)
			{
				read = write - target;
			}
		}
	}

	private int Silent(int count)
	{
		long num = (long)read + 1;
		int num2 = 0;
		while (num2 < count)
		{
			int num3 = (int)(num % 48000) * 2;
			if (Math.Abs(buf[num3]) > 0.0015f || Math.Abs(buf[num3 + 1]) > 0.0015f)
			{
				break;
			}
			num2++;
			num++;
		}
		return num2;
	}

	public void Read(float[] b, int n)
	{
		lock (buf)
		{
			int num = n / 2;
			double num2 = (double)write - read;
			if (!primed && num2 >= (double)(target + num))
			{
				primed = true;
				read = write - target - num;
				num2 = target + num;
			}
			int i = 0;
			if (primed)
			{
				int num3 = (int)(num2 - (double)num - (double)target);
				if (num3 > 240)
				{
					int num4 = Silent(num3);
					if (num4 >= 48)
					{
						read += num4;
						num2 -= (double)num4;
					}
				}
				double num5 = Math.Max(-1.0, Math.Min(1.0, (num2 - (double)num - (double)target) / 960.0));
				double num6 = 1.0 + num5 * 0.004;
				for (; i < n; i += 2)
				{
					if ((double)write - read < 2.0)
					{
						primed = false;
						Underruns++;
						target = Math.Min(limit, target + 480);
						calm = 0;
						break;
					}
					long num7 = (long)read;
					float num8 = (float)(read - (double)num7);
					int num9 = (int)(num7 % 48000) * 2;
					int num10 = (int)((num7 + 1) % 48000) * 2;
					b[i] = buf[num9] + (buf[num10] - buf[num9]) * num8;
					b[i + 1] = buf[num9 + 1] + (buf[num10 + 1] - buf[num9 + 1]) * num8;
					read += num6;
				}
				calm += num;
				if (calm > 960000)
				{
					calm = 0;
					target = Math.Max(min, target - 120);
				}
			}
			if (i < n)
			{
				Array.Clear(b, i, n - i);
			}
		}
	}
}
