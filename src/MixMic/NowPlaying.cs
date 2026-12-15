using System;

namespace MixMic;

internal class NowPlaying
{
	public string Title = "";

	public string Artist = "";

	public string Album = "";

	public bool Playing;

	public bool CanSeek;

	public double Position;

	public double Duration;

	public DateTime At;

	public double Current
	{
		get
		{
			double num = Position + (Playing ? (DateTime.UtcNow - At).TotalSeconds : 0.0);
			return Math.Max(0.0, (Duration > 0.0) ? Math.Min(Duration, num) : num);
		}
	}
}
