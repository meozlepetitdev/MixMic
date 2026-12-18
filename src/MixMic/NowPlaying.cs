using System;

namespace MixMic;

internal class NowPlaying
{
	public string Title = "";

	public string Artist = "";

	public string Album = "";

	public bool Playing;

	public bool CanSeek;

	public bool CanToggle;

	public bool CanPrevious;

	public bool CanNext;

	public string AppId = "";

	public double Position;

	public double Duration;

	public DateTime At;

	public NowPlaying Copy()
	{
		return (NowPlaying)MemberwiseClone();
	}

	public double Current
	{
		get
		{
			double num = Position + (Playing ? (DateTime.UtcNow - At).TotalSeconds : 0.0);
			return Math.Max(0.0, (Duration > 0.0) ? Math.Min(Duration, num) : num);
		}
	}
}
