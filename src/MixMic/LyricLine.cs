namespace MixMic;

internal class LyricLine
{
	public double Time;

	public string Text;

	public LyricWord[] Words = new LyricWord[0];
}

internal struct LyricWord
{
	public double Time;

	public string Text;
}
