using System;

namespace MixMic;

internal class Limiter
{
	private const double Ceiling = 0.891;

	private readonly double release = 1.0 - Math.Exp(-0.0001388888888888889);

	private double gain = 1.0;

	public volatile float ReductionDb;

	public void Process(float[] b, int n)
	{
		double num = 1.0;
		for (int i = 0; i < n; i += 2)
		{
			double num2 = Math.Max(Math.Abs(b[i]), Math.Abs(b[i + 1]));
			if (num2 * gain > 0.891)
			{
				gain = 0.891 / num2;
			}
			else
			{
				gain += (1.0 - gain) * release;
			}
			if (gain < num)
			{
				num = gain;
			}
			if (gain < 1.0)
			{
				b[i] = (float)((double)b[i] * gain);
				b[i + 1] = (float)((double)b[i + 1] * gain);
			}
		}
		ReductionDb = (float)(20.0 * Math.Log10(num));
	}
}
