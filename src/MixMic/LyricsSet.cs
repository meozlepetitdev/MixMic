using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MixMic;

internal class LyricsSet
{
	public const int Searching = 0;

	public const int Synced = 1;

	public const int Plain = 2;

	public const int Instrumental = 3;

	public const int NotFound = 4;

	public const int Failed = 5;

	public string Key = "";

	public int State;

	public LyricLine[] Lines = new LyricLine[0];

	public string Error = "";

	private static readonly Regex Stamp = new Regex("\\[(\\d{1,3}):(\\d{1,2})(?:[.:](\\d{1,3}))?\\]");

	private static readonly Regex Word = new Regex("<\\d{1,3}:\\d{1,2}(?:[.:]\\d{1,3})?>");

	private static readonly Regex Offset = new Regex("^\\[offset:\\s*([+-]?\\d+)\\]", RegexOptions.IgnoreCase);

	public int LineAt(double t)
	{
		int num = 0;
		int num2 = Lines.Length - 1;
		int result = -1;
		while (num <= num2)
		{
			int num3 = (num + num2) / 2;
			if (Lines[num3].Time <= t)
			{
				result = num3;
				num = num3 + 1;
			}
			else
			{
				num2 = num3 - 1;
			}
		}
		return result;
	}

	public double Scroll(double t, double duration)
	{
		if (Lines.Length == 0)
		{
			return 0.0;
		}
		if (State != 1)
		{
			if (!(duration > 0.0))
			{
				return 0.0;
			}
			return Math.Max(0.0, Math.Min(Lines.Length - 1, t / duration * (double)Lines.Length - 0.5));
		}
		int num = LineAt(t);
		if (num < 0)
		{
			return -1.0 + Math.Max(0.0, Math.Min(1.0, 1.0 - (Lines[0].Time - t) / 0.35));
		}
		if (num + 1 >= Lines.Length)
		{
			return num;
		}
		double time = Lines[num + 1].Time;
		double num2 = time - t;
		return (double)num + ((num2 < 0.35) ? (1.0 - num2 / 0.35) : 0.0);
	}

	public static LyricLine[] ParseLrc(string lrc)
	{
		List<LyricLine> list = new List<LyricLine>();
		double num = 0.0;
		string[] array = lrc.Replace("\r", "").Split('\n');
		foreach (string text in array)
		{
			Match match = Offset.Match(text.Trim());
			if (match.Success)
			{
				num = (double)int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) / 1000.0;
				continue;
			}
			int j = 0;
			List<double> list2 = new List<double>();
			Match match2 = Stamp.Match(text);
			while (match2.Success && match2.Index == j)
			{
				string value = match2.Groups[3].Value;
				double item = (double)(int.Parse(match2.Groups[1].Value, CultureInfo.InvariantCulture) * 60 + int.Parse(match2.Groups[2].Value, CultureInfo.InvariantCulture)) + ((value == "") ? 0.0 : ((double)int.Parse(value, CultureInfo.InvariantCulture) / Math.Pow(10.0, value.Length)));
				list2.Add(item);
				for (j = match2.Index + match2.Length; j < text.Length && text[j] == ' ' && j + 1 < text.Length && text[j + 1] == '['; j++)
				{
				}
				match2 = match2.NextMatch();
			}
			if (list2.Count == 0)
			{
				continue;
			}
			string text2 = Word.Replace(text.Substring(j), "").Trim();
			foreach (double item2 in list2)
			{
				double num2 = item2;
				LyricLine lyricLine = new LyricLine();
				lyricLine.Time = Math.Max(0.0, num2 - num);
				lyricLine.Text = text2;
				list.Add(lyricLine);
			}
		}
		list.Sort((LyricLine a, LyricLine b) => a.Time.CompareTo(b.Time));
		while (list.Count > 0 && list[list.Count - 1].Text == "" && list.Count > 1 && list[list.Count - 2].Text == "")
		{
			list.RemoveAt(list.Count - 1);
		}
		return list.ToArray();
	}

	public static LyricLine[] ParsePlain(string text)
	{
		List<LyricLine> list = new List<LyricLine>();
		string[] array = text.Replace("\r", "").Split('\n');
		foreach (string text2 in array)
		{
			string text3 = text2.Trim();
			if (!(text3 == ""))
			{
				LyricLine lyricLine = new LyricLine();
				lyricLine.Time = -1.0;
				lyricLine.Text = text3;
				list.Add(lyricLine);
			}
		}
		return list.ToArray();
	}
}
