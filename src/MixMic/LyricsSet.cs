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
	public string Source = "";
	internal int VisualWord(int line,double time,bool reduced) =>
		line>=0 && line<Lines.Length && Lines[line].Animate(reduced) ? WordAt(line,time) : -1;

	public int State;

	public LyricLine[] Lines = new LyricLine[0];

	// Positive offsets advance only the captions, never the media clock.
	internal static double CaptionTime(double seconds)=>seconds+Settings.LyricOffsetMs*.001;

	internal float Interlude(int line,double time)
	{
		if(line< -1 || line+1>=Lines.Length || time<0)return -1;
		double start=0;
		if(line>=0)
		{
			var row=Lines[line];
			start=row.End;
			if(!row.Estimated && row.Words.Length>0)
				start=Math.Max(start,row.Words[row.Words.Length-1].End);
			if(start<=row.Time && !string.IsNullOrWhiteSpace(row.Text))return -1;
			start=Math.Max(start,row.Time);
		}
		double gap=Lines[line+1].Time-start;
		return gap>=3 && time>=start && time<start+gap ? (float)((time-start)/gap) : -1;
	}

	public string Error = "";

	private static readonly Regex Stamp = new Regex("\\[(\\d{1,3}):(\\d{1,2})(?:[.:](\\d{1,3}))?\\]");

	private static readonly Regex Word = new Regex("<(\\d{1,3}):(\\d{1,2})(?:[.:](\\d{1,3}))?>");

	private static readonly Regex Offset = new Regex("^\\[offset:\\s*([+-]?\\d+)\\]", RegexOptions.IgnoreCase);

	public bool Matches(NowPlaying now)
	{
		return now != null && Key == Lyrics.TrackKey(now);
	}

	public int WordAt(int lineIndex, double time)
	{
		if (lineIndex < 0 || lineIndex >= Lines.Length)
		{
			return -1;
		}
		LyricWord[] words = Lines[lineIndex].Words;
		int low = 0, high = words.Length - 1, result = -1;
		while (low <= high)
		{
			int mid = (low + high) / 2;
			if (words[mid].Time <= time)
			{
				result = mid;
				low = mid + 1;
			}
			else
			{
				high = mid - 1;
			}
		}
		return result;
	}

	public float WordProgress(int lineIndex, int wordIndex, double time)
	{
		if (lineIndex < 0 || lineIndex >= Lines.Length) return 0;
		LyricWord[] words = Lines[lineIndex].Words;
		if (wordIndex < 0 || wordIndex >= words.Length || double.IsNaN(time)) return 0;
		double start = words[wordIndex].Time;
		// Enhanced LRC supplies starts. The last word has no guaranteed end timestamp.
		double end = wordIndex + 1 < words.Length ? words[wordIndex + 1].Time :
			lineIndex + 1 < Lines.Length ? Lines[lineIndex + 1].Time : start + .75;
		double duration = words[wordIndex].End>start ? words[wordIndex].End-start :
			Math.Max(.05, Math.Min(1.6, end - start));
		return (float)Math.Max(0, Math.Min(1, (time - start) / duration));
	}

	private static double Timestamp(Match match)
	{
		string fraction = match.Groups[3].Value;
		return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * 60
			+ int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture)
			+ (fraction.Length == 0 ? 0 : int.Parse(fraction, CultureInfo.InvariantCulture) / Math.Pow(10, fraction.Length));
	}

	private static LyricWord[] ParseWords(string text, double shift, int trimmedLeading)
	{
		MatchCollection marks = Word.Matches(text);
		if (marks.Count < 2 || marks.Count > 128 || marks[0].Index != 0)
		{
			return new LyricWord[0];
		}
		List<LyricWord> words = new List<LyricWord>();
		double previous = -1;
		int offset = 0;
		for (int i = 0; i < marks.Count; i++)
		{
			Match mark = marks[i];
			double time = Timestamp(mark) + shift;
			if (time < previous || time < 0)
			{
				return new LyricWord[0];
			}
			previous = time;
			int start = mark.Index + mark.Length;
			int end = i + 1 < marks.Count ? marks[i + 1].Index : text.Length;
			int first = start, last = end;
			while (first < last && char.IsWhiteSpace(text[first])) first++;
			while (last > first && char.IsWhiteSpace(text[last - 1])) last--;
			if (last > first)
			{
				words.Add(new LyricWord
				{
					Time = time, End=i+1<marks.Count?Timestamp(marks[i+1])+shift:0,
					Start = offset + first - start - trimmedLeading, Length = last - first
				});
			}
			offset += end - start;
		}
		return words.Count >= 2 ? words.ToArray() : new LyricWord[0];
	}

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
		foreach (string line in array)
		{
			Match offset = Offset.Match(line.Trim());
			if (offset.Success && int.TryParse(offset.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int milliseconds))
			{
				num = milliseconds / 1000.0;
				break;
			}
		}
		int wordBudget = 16384;
		foreach (string text in array)
		{
			Match match = Offset.Match(text.Trim());
			if (match.Success)
			{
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
			string raw = text.Substring(j).Trim();
			string bare = Word.Replace(raw, "");
			string text2 = bare.Trim();
			int trimmedLeading = 0;
			while (trimmedLeading < bare.Length && char.IsWhiteSpace(bare[trimmedLeading])) trimmedLeading++;
			foreach (double item2 in list2)
			{
				if (list.Count >= 4096)
				{
					break;
				}
				double num2 = item2;
				LyricLine lyricLine = new LyricLine();
				lyricLine.Time = Math.Max(0.0, num2 - num);
				lyricLine.Text = text2;
				if (wordBudget > 0)
				{
					lyricLine.Words = ParseWords(raw, num2 - list2[0] - num, trimmedLeading);
					wordBudget -= lyricLine.Words.Length;
				}
				list.Add(lyricLine);
			}
		}
		list.Sort((LyricLine a, LyricLine b) => a.Time.CompareTo(b.Time));
		while (list.Count > 0 && list[list.Count - 1].Text == "" && list.Count > 1 && list[list.Count - 2].Text == "")
		{
			list.RemoveAt(list.Count - 1);
		}
		return LyricTiming.Prepare(list.ToArray());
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
