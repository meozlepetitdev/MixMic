using System;

namespace MixMic;

// Only UI positions are logarithmic. Windows sessions, the audio thread
// and existing settings all use linear amplitude.
internal static class MusicLevel
{
	private const double RangeDb = 40;

	public static float Gain(float position)
	{
		if (!(position > 0)) return 0;
		if (position >= 1) return 1;
		// 1..100% follows a straight line in dB. Fade to silence below 1%.
		double db = (Math.Max(.01, position) - 1) * RangeDb;
		return (float)(Math.Pow(10, db / 20) * Math.Min(1, position * 100));
	}

	public static int Percent(float gain)
	{
		if (!(gain > 0)) return 0;
		if (gain >= 1) return 100;
		double position = 1 + 20 * Math.Log10(gain) / RangeDb;
		return Math.Max(1, (int)Math.Round(position * 100));
	}

	public static float Snap(float position) =>
		(float)Math.Round(Math.Min(1f, Math.Max(0f, position)) * 100) / 100f;
}
