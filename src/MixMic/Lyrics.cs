using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;

namespace MixMic;

internal class Lyrics : IDisposable
{
	private const int CacheLimit = 16;

	private const int MaxCachedLyricsCharacters = 65536;

	public static string ApiBase = "https://lrclib.net";

	private readonly Media media;

	private readonly Thread thread;

	private readonly AutoResetEvent wake = new AutoResetEvent(initialState: false);

	private volatile bool stop;

	private readonly Dictionary<string, LyricsSet> cache = new Dictionary<string, LyricsSet>();

	private readonly Queue<string> order = new Queue<string>();

	private DateTime retryAt;

	public volatile bool Enabled;

	public volatile LyricsSet Current;

	public int Requests;

	private static readonly Regex Noise = new Regex("\\s*[\\(\\[][^\\)\\]]*\\b(official|video|audio|lyrics?|visuali[sz]er|clip|mv|hd|4k|remaster(ed)?|feat\\.?|ft\\.?|explicit|version)\\b[^\\)\\]]*[\\)\\]]", RegexOptions.IgnoreCase);

	private static readonly Regex Suffix = new Regex("\\s+-\\s+(\\d{4}\\s+)?(remaster(ed)?|live|radio edit|mono|stereo|single version|album version)\\b.*$", RegexOptions.IgnoreCase);

	private static readonly Regex Feat = new Regex("\\s+(feat\\.?|ft\\.?|featuring)\\s+.*$", RegexOptions.IgnoreCase);

	public Lyrics(Media m)
	{
		media = m;
		thread = new Thread(Run);
		thread.IsBackground = true;
		thread.Name = "Paroles";
	}

	public void Start()
	{
		thread.Start();
	}

	public void Dispose()
	{
		stop = true;
		wake.Set();
		if (thread.IsAlive)
		{
			thread.Join(2000);
		}
	}

	public void Wake()
	{
		wake.Set();
	}

	public static string TrackKey(NowPlaying n)
	{
		return n.Title + "\n" + n.Artist + "\n" + n.Album + "\n" + Math.Round(n.Duration);
	}

	private void Run()
	{
		while (!stop)
		{
			try
			{
				Step();
			}
			catch (Exception ex)
			{
				LyricsSet current = Current;
				if (current != null && current.State == 0)
				{
					Current = Fail(current.Key, ex.Message);
				}
				retryAt = DateTime.UtcNow.AddSeconds(30.0);
			}
			wake.WaitOne(400);
		}
	}

	private static LyricsSet Fail(string key, string error)
	{
		LyricsSet lyricsSet = new LyricsSet();
		lyricsSet.Key = key;
		lyricsSet.State = 5;
		lyricsSet.Error = error;
		return lyricsSet;
	}

	private void Step()
	{
		NowPlaying now = media.Now;
		if (!Enabled || now == null || now.Title == "")
		{
			Current = null;
			return;
		}
		string text = TrackKey(now);
		LyricsSet current = Current;
		if (current != null && current.Key == text && (current.State != 5 || DateTime.UtcNow < retryAt))
		{
			return;
		}
		if (cache.TryGetValue(text, out var value))
		{
			Current = value;
		}
		else
		{
			if (DateTime.UtcNow < retryAt && current != null && current.State == 5)
			{
				return;
			}
			LyricsSet lyricsSet = new LyricsSet();
			lyricsSet.Key = text;
			lyricsSet.State = 0;
			Current = lyricsSet;
			LyricsSet lyricsSet2 = Fetch(now, text);
			if (lyricsSet2.State == 5)
			{
				if (retryAt < DateTime.UtcNow.AddSeconds(30.0))
				{
					retryAt = DateTime.UtcNow.AddSeconds(30.0);
				}
			}
			else
			{
				Remember(text, lyricsSet2);
			}
			NowPlaying now2 = media.Now;
			if (Enabled && now2 != null && TrackKey(now2) == text)
			{
				Current = lyricsSet2;
			}
		}
	}

	private void Remember(string key, LyricsSet r)
	{
		if (!cache.ContainsKey(key))
		{
			cache[key] = r;
			order.Enqueue(key);
			while (order.Count > CacheLimit)
			{
				cache.Remove(order.Dequeue());
			}
		}
	}

	private LyricsSet Fetch(NowPlaying n, string key)
	{
		double duration = n.Duration;
		bool flag = duration >= 1.0 && duration <= 3600.0;
		string text = CleanTitle(n.Title);
		string text2 = CleanArtist(n.Artist);
		int num = text.IndexOf(" - ");
		string text3 = ((num > 0) ? text.Substring(num + 3).Trim() : null);
		string text4 = ((num > 0) ? text.Substring(0, num).Trim() : null);
		object obj = null;
		if (n.Artist != "")
		{
			obj = Get(n.Title, n.Artist, n.Album, flag ? duration : 0.0);
			if (obj == null && n.Album != "")
			{
				obj = Get(n.Title, n.Artist, "", flag ? duration : 0.0);
			}
			if (obj == null)
			{
				obj = Pick(Search("track_name=" + Uri.EscapeDataString(text) + "&artist_name=" + Uri.EscapeDataString(text2)), duration, flag);
			}
		}
		if (obj == null && text3 != null)
		{
			obj = Pick(Search("track_name=" + Uri.EscapeDataString(text3) + "&artist_name=" + Uri.EscapeDataString(text4)), duration, flag);
		}
		if (obj == null)
		{
			obj = Pick(Search("q=" + Uri.EscapeDataString((text3 ?? text) + " " + (text4 ?? text2))), duration, flag);
		}
		return Build(obj, key);
	}

	private object Get(string track, string artist, string album, double duration)
	{
		string url = ApiBase + "/api/get?track_name=" + Uri.EscapeDataString(track) + "&artist_name=" + Uri.EscapeDataString(artist) + ((album != "") ? ("&album_name=" + Uri.EscapeDataString(album)) : "") + ((duration > 0.0) ? ("&duration=" + Math.Round(duration).ToString(CultureInfo.InvariantCulture)) : "");
		string text = Call(url);
		if (text != null)
		{
			return Net.Json(text);
		}
		return null;
	}

	private object[] Search(string query)
	{
		string text = Call(ApiBase + "/api/search?" + query);
		object obj;
		if (text != null)
		{
			obj = Net.Json(text) as object[];
			if (obj == null)
			{
				return new object[0];
			}
		}
		else
		{
			obj = new object[0];
		}
		return (object[])obj;
	}

	private string Call(string url)
	{
		Requests++;
		string result = Net.Get(url, "application/json", out var status, out var retryAfter);
		string message;
		switch (status)
		{
		case 200:
			return result;
		case 400:
		case 404:
			return null;
		case 429:
			retryAt = DateTime.UtcNow.AddSeconds(Math.Max(30, retryAfter));
			throw new Exception(L.T("LRCLIB est très demandé : nouvel essai bientôt", "LRCLIB is busy: retrying soon"));
		default:
			message = L.F("LRCLIB ne répond pas ({0})", "LRCLIB isn't responding ({0})", status);
			break;
		case 0:
			message = L.T("Pas de connexion à LRCLIB", "Can't reach LRCLIB");
			break;
		}
		throw new Exception(message);
	}

	private static object Pick(object[] list, double d, bool hasD)
	{
		object result = null;
		int num = -1;
		double num2 = double.MaxValue;
		foreach (object obj in list)
		{
			double num3 = (hasD ? Math.Abs(Net.Num(obj, "duration") - d) : 0.0);
			if (!hasD || num3 <= 3.0)
			{
				int num4;
				if (string.IsNullOrEmpty(Net.Str(obj, "syncedLyrics")))
				{
					num4 = ((!string.IsNullOrEmpty(Net.Str(obj, "plainLyrics"))) ? 2 : (Net.Bool(obj, "instrumental") ? 1 : 0));
				}
				else
				{
					num4 = 3;
				}
				if (num4 != 0 && (num4 > num || (num4 == num && num3 < num2)))
				{
					result = obj;
					num = num4;
					num2 = num3;
				}
			}
		}
		return result;
	}

	private static LyricsSet Build(object rec, string key)
	{
		LyricsSet lyricsSet = new LyricsSet();
		lyricsSet.Key = key;
		lyricsSet.State = 4;
		if (rec == null)
		{
			return lyricsSet;
		}
		string text = Net.Str(rec, "syncedLyrics");
		string text2 = Net.Str(rec, "plainLyrics");
		if (!string.IsNullOrEmpty(text) && text.Length <= MaxCachedLyricsCharacters)
		{
			lyricsSet.Lines = LyricsSet.ParseLrc(text);
			if (lyricsSet.Lines.Length > 0)
			{
				lyricsSet.State = 1;
				return lyricsSet;
			}
		}
		if (!string.IsNullOrEmpty(text2) && text2.Length <= MaxCachedLyricsCharacters)
		{
			lyricsSet.Lines = LyricsSet.ParsePlain(text2);
			if (lyricsSet.Lines.Length > 0)
			{
				lyricsSet.State = 2;
				return lyricsSet;
			}
		}
		if (Net.Bool(rec, "instrumental"))
		{
			lyricsSet.State = 3;
		}
		return lyricsSet;
	}

	public static string CleanTitle(string t)
	{
		t = Noise.Replace(t, "");
		t = Suffix.Replace(t, "");
		t = Feat.Replace(t, "");
		return t.Trim();
	}

	public static string CleanArtist(string a)
	{
		a = Regex.Replace(a, "\\s*-\\s*Topic$|VEVO$|\\s+Official$", "", RegexOptions.IgnoreCase);
		string[] array = new string[6] { ", ", " & ", " feat", " ft.", " x ", ";" };
		foreach (string value in array)
		{
			int num = a.IndexOf(value, StringComparison.OrdinalIgnoreCase);
			if (num > 0)
			{
				a = a.Substring(0, num);
			}
		}
		return a.Trim();
	}
}
