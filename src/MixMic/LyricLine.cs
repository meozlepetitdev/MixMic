namespace MixMic;

internal class LyricLine
{
	public double Time;

	public string Text;

	public LyricWord[] Words = new LyricWord[0];

	public bool TryWordRange(int word, out int start, out int length)
	{
		start = length = 0;
		if (word < 0 || word >= Words.Length || Text == null) return false;
		start = Words[word].Start;
		length = Words[word].Length;
		return start >= 0 && length > 0 && start <= Text.Length - length;
	}
}

internal struct LyricWord
{
	public double Time;

	public int Start;
	public int Length;
}
