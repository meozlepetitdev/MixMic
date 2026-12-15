using System;
using System.Collections.Generic;
using System.Threading;

namespace MixMic;

internal static class SelfTest
{
	public static double Level(List<float> s, double freq)
	{
		double num = Math.PI * 2.0 * freq / 48000.0;
		double num2 = 0.0;
		double num3 = 0.0;
		for (int i = 0; i < s.Count; i++)
		{
			num2 += (double)s[i] * Math.Cos(num * (double)i);
			num3 += (double)s[i] * Math.Sin(num * (double)i);
		}
		if (s.Count != 0)
		{
			return 2.0 * Math.Sqrt(num2 * num2 + num3 * num3) / (double)s.Count;
		}
		return 0.0;
	}

	public static Action<float[], int> Tone(double freq, double amp)
	{
		long p = 0L;
		return (float[] b, int n) =>
		{
			int num = 0;
			while (num < n)
			{
				b[num] = (b[num + 1] = (float)(amp * Math.Sin(Math.PI * 2.0 * freq * (double)p / 48000.0)));
				num += 2;
				p++;
			}
		};
	}

	public static List<float> RecordMic(string device, int ms, out string error)
	{
		List<float> rec = new List<float>();
		Func<IAudioClient> open = () => Wasapi.Client(Wasapi.Find(1, device));
		using (Capture capture = new Capture(open, loopback: false, (float[] b, int n) =>
		{
			lock (rec)
			{
				for (int i = 0; i < n; i += 2)
				{
					rec.Add(b[i]);
				}
			}
		}))
		{
			Thread.Sleep(ms);
			error = capture.Error;
		}
		return rec;
	}

	public static bool Mix(string device)
	{
		using Render render = new Render(device, Tone(700.0, 0.01));
		using Render render2 = new Render(device, Tone(1900.0, 0.01));
		Thread.Sleep(400);
		List<float> list = RecordMic(device, 1200, out var error);
		double num = Level(list, 700.0);
		double num2 = Level(list, 1900.0);
		double num3 = Level(list, 3100.0);
		Console.WriteLine("erreurs: micro={0} r1={1} r2={2}", error, render.Error, render2.Error);
		Console.WriteLine("{0} echantillons | 700Hz={1:F5} | 1900Hz={2:F5} | controle 3100Hz={3:F6}", list.Count, num, num2, num3);
		return num > 0.0005 && num2 > 0.0005 && num3 < num / 10.0;
	}
}
