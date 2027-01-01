using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace MixMic;

internal class Lyrics : IDisposable
{
	private const int CacheLimit = 16;

	private const int MaxCachedLyricsCharacters = 65536;

	public static string ApiBase = "https://lrclib.net";

	private readonly Media media;
	private volatile string imported;
	private bool lastRemote;
	private sealed class Lookup
	{
		internal string Key,Id;
		internal volatile LyricsSet Result;
	}
	private volatile Lookup pending;
	private volatile bool fetching;
	private long limitedUntil;
	private volatile string link;
	internal void LinkTrack(NowPlaying track,string url)
	{
		if(!Settings.LyricsOnline || track==null || string.IsNullOrEmpty(url) || url.Length>512)throw new InvalidDataException();
		var match=Regex.Match(url.Trim(),@"\A(?:https://open\.spotify\.com/(?:intl-[a-z]{2}/)?track/|spotify:track:)([a-zA-Z0-9]{22})(?:\?[^\s]*)?\z");
		if(!match.Success)throw new InvalidDataException();
		link=match.Groups[1].Value+"\n"+TrackKey(track);
		imported=TrackKey(track);Wake();
	}

	private static string LocalPath(string key)
	{
		using var sha=SHA256.Create();
		string file=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-","");
		return Path.Combine(Settings.Dir,"lyrics",file+".txt");
	}
	private static LyricsSet LocalSet(string key,string data)
	{
		if(data.Length>TimedText.Limit)throw new InvalidDataException();
		if(data.TrimStart().StartsWith("<",StringComparison.Ordinal))return TimedText.Parse(data,key,"TTML · local");
		if(data.Length>MaxCachedLyricsCharacters)throw new InvalidDataException();
		var rows=LyricsSet.ParseLrc(data);
		if(rows.Length==0)throw new InvalidDataException();
		return new LyricsSet{Key=key,Source="LRC · local",State=LyricsSet.Synced,Lines=rows};
	}
	internal void Import(NowPlaying track,string path)
	{
		if(track==null || string.IsNullOrEmpty(track.Title) || new FileInfo(path).Length>TimedText.Limit)
			throw new InvalidDataException();
		string key=TrackKey(track), data=File.ReadAllText(path,new UTF8Encoding(false,true));
		LocalSet(key,data);
		string dest=LocalPath(key);
		Directory.CreateDirectory(Path.GetDirectoryName(dest));
		File.WriteAllText(dest,data);
		imported=key;Wake();
	}
	internal void RemoveLocal(NowPlaying track)
	{
		string key=TrackKey(track);
		File.Delete(LocalPath(key));imported=key;Wake();
	}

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
			wake.WaitOne(Enabled?400:2000);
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
			pending=null;
			Current = null;
			return;
		}
		string text = TrackKey(now);
		string requested=link;
		string id=requested!=null && requested.Substring(23)==text?requested.Substring(0,22):null;
		bool localChanged=imported==text;
		if(localChanged)imported=null;
		LyricsSet current = Current;
		bool same=!localChanged && lastRemote==Settings.LyricsOnline &&
			current != null && current.Key == text;
		if (same && current.State!=0 && (current.State != 5 || DateTime.UtcNow < retryAt))
		{
			return;
		}
		if(!same)pending=null;
		lastRemote=Settings.LyricsOnline;
		string path=LocalPath(text);
		if(!same && File.Exists(path) && new FileInfo(path).Length<=TimedText.Limit)
		{
			try{Current=LocalSet(text,File.ReadAllText(path));return;}
			catch(Exception ex) when(ex is IOException || ex is InvalidDataException || ex is System.Xml.XmlException){}
		}
		if(!Settings.LyricsOnline){Current=new LyricsSet{Key=text,State=LyricsSet.NotFound};return;}
		string lookup=text+"\n"+id;
		if (cache.TryGetValue(lookup, out var value))
		{
			Current = value;
		}
		else
		{
			// A slow request must not block a local import or a track change.
			if(!same || current.State!=0)Current=new LyricsSet{Key=text,State=0};
			if(pending==null)
			{
				if(fetching)return;
				var request=new Lookup{Key=text,Id=id};
				pending=request;
				fetching=true;
				System.Threading.Tasks.Task.Run(()=>Resolve(request,now));
				return;
			}
			var lyricsSet2=pending.Result;
			if(lyricsSet2==null)return;
			pending=null;
			if(lyricsSet2.Source=="" && lyricsSet2.State!=LyricsSet.NotFound)lyricsSet2.Source="LRCLIB";
			if (lyricsSet2.State == 5)
			{
				if (retryAt < DateTime.UtcNow.AddSeconds(30.0))
				{
					retryAt = DateTime.UtcNow.AddSeconds(30.0);
				}
			}
			else
			{
				Remember(lookup, lyricsSet2);
			}
			NowPlaying now2 = media.Now;
			if (Enabled && now2 != null && TrackKey(now2) == text && Settings.LyricsOnline)
			{
				Current = lyricsSet2;
			}
		}
	}

	private void Resolve(Lookup request,NowPlaying track)
	{
		try
		{
			if(stop || pending!=request)return;
			bool useDisk=request.Id==null && ApiBase=="https://lrclib.net" && RedBase=="https://lrc.red/";
			if(useDisk && Cached(request.Key) is LyricsSet saved){request.Result=saved;return;}
			// A pasted Spotify link explicitly requests AMLL.
			var result=TimedText.Community(request.Id,request.Key);
			if(!Active(request))return;
			if(result==null)
			{
				try { result=Fetch(track,request.Key); }
				catch(Exception ex){ result=Fail(request.Key,ex.Message); }
				if(!Active(request))return;
				if(result.State!=LyricsSet.Instrumental &&
				   !Array.Exists(result.Lines,l=>!l.Estimated && l.Words.Length>0))
				{
					var red=Red(track,request.Key);
					if(red!=null && (result.State!=LyricsSet.Synced ||
						Array.Exists(red.Lines,l=>!l.Estimated && l.Words.Length>0)))result=red;
				}
			}
			if(Active(request))
			{
				request.Result=result;
				if(useDisk && result.State==LyricsSet.Synced && result==downloaded)
					CacheText(request.Key,downloadedText);
			}
		}
		catch(Exception ex){request.Result=Fail(request.Key,ex.Message);}
		finally
		{
			// A quick off/on toggle can cancel the job between two worker ticks.
			if(request.Result==null)Interlocked.CompareExchange(ref pending,null,request);
			downloaded=null;downloadedText=null;
			fetching=false;Wake();
		}
	}

	private bool Active(Lookup request) => !stop && pending==request && Settings.LyricsOnline && Enabled;

	internal static void OpenRed()
	{
		try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://lrc.red/"){UseShellExecute=true}); }
		catch(System.ComponentModel.Win32Exception) {}
	}

	internal string RedBase="https://lrc.red/";
	private DateTime redRetry;
	private string RedGet(string path,int limit)
	{
		var data=Net.Get(RedBase+path,null,out int status,out int wait,2500,limit);
		if(status==429)redRetry=DateTime.UtcNow.AddSeconds(Math.Max(60,wait));
		return status==200 ? data : null;
	}

	internal static string RedMatch(NowPlaying track,string json)
	{
		if(!(Net.Json(json) is IDictionary<string,object> root) ||
		   !root.TryGetValue("hits",out var hits) || !(hits is object[] rows))return null;
		string best=null;
		double score=double.PositiveInfinity;
		foreach(var row in rows)
		{
			string code=Net.Str(row,"isrc")??"";
			if(!Regex.IsMatch(code,@"\A[A-Z]{2}[A-Z0-9]{3}[0-9]{7}\z"))continue;
			string title=Net.Str(row,"title")??"", artist=Net.Str(row,"artist")??"";
			if(!string.Equals(CleanArtist(artist),CleanArtist(track.Artist),StringComparison.OrdinalIgnoreCase))continue;
			bool exact=string.Equals(title,track.Title,StringComparison.OrdinalIgnoreCase);
			if(!exact && !string.Equals(Feat.Replace(title,"").Trim(),Feat.Replace(track.Title,"").Trim(),StringComparison.OrdinalIgnoreCase))continue;
			double delta=track.Duration>0 ? Math.Abs(Net.Num(row,"duration")-track.Duration) : 0;
			if(!(delta<=4))continue;
			double rank=delta+(exact?0:5)+(string.Equals(track.Album,Net.Str(row,"album"),StringComparison.OrdinalIgnoreCase)?0:1);
			if(rank<score){score=rank;best=code;}
		}
		return best;
	}

	private LyricsSet Red(NowPlaying track,string key)
	{
		if(RedBase==null || DateTime.UtcNow<redRetry ||
		   string.IsNullOrWhiteSpace(track.Artist) || string.IsNullOrWhiteSpace(track.Title))return null;
		try
		{
			string q=track.Title+" "+CleanArtist(track.Artist);
			if(q.Length>400)return null;
			string json=RedGet("search.json?q="+Uri.EscapeDataString(q),131072);
			if(string.IsNullOrEmpty(json) || stop || !Settings.LyricsOnline || pending?.Key!=key)return null;
			string code=RedMatch(track,json);
			if(code==null)return null;
			string xml=RedGet("s/"+code+".ttml",TimedText.Limit);
			if(string.IsNullOrEmpty(xml))return null;
			var red=TimedText.Parse(xml.TrimStart('\uFEFF'),key,"lrc.red");
			downloadedText="ttml\n"+xml;
			return downloaded=red;
		}
		catch(Exception ex) when(ex is IOException || ex is InvalidDataException || ex is System.Xml.XmlException ||
			ex is ArgumentException || ex is InvalidOperationException || ex is FormatException || ex is OverflowException)
		{return null;}
	}

	// Only the single background lookup owns these references. Persist the
	// selected source document, never the derived animation or a failed search.
	private LyricsSet downloaded;
	private string downloadedText;
	private static string CacheFile(string key)=>Path.Combine(Settings.Dir,"lyrics-cache",Path.GetFileNameWithoutExtension(LocalPath(key))+".timed");
	internal static LyricsSet Cached(string key)
	{
		try
		{
			var info=new FileInfo(CacheFile(key));
			if(!info.Exists || info.Length>524288 || info.LastWriteTimeUtc<DateTime.UtcNow.AddDays(-7))return null;
			string text=File.ReadAllText(info.FullName,new UTF8Encoding(false,true));
			int split=text.IndexOf('\n');
			if(split<0)return null;
			string data=text.Substring(split+1);
			switch(text.Substring(0,split))
			{
				case "ttml":return TimedText.Parse(data.TrimStart('\uFEFF'),key,"lrc.red");
				case "yaml":return ReadLyricsFile(data,key);
				case "lrc":
					if(data.Length>MaxCachedLyricsCharacters)return null;
					var lines=LyricsSet.ParseLrc(data);
					return lines.Length==0?null:new LyricsSet{Key=key,Source="LRCLIB",State=LyricsSet.Synced,Lines=lines};
			}
		}
		catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException ||
			ex is System.Xml.XmlException || ex is ArgumentException || ex is InvalidOperationException || ex is FormatException || ex is OverflowException){}
		return null;
	}

	internal static void CacheText(string key,string text)
	{
		if(string.IsNullOrEmpty(text) || Encoding.UTF8.GetByteCount(text)>524288)return;
		try
		{
			string file=CacheFile(key);
			var dir=Directory.CreateDirectory(Path.GetDirectoryName(file));
			File.WriteAllText(file+".tmp",text);
			if(File.Exists(file))File.Replace(file+".tmp",file,null);
			else File.Move(file+".tmp",file);
			var files=dir.GetFiles("*.timed");
			Array.Sort(files,(a,b)=>b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
			for(int i=0;i<files.Length;i++)
				if((i>=32 || files[i].LastWriteTimeUtc<DateTime.UtcNow.AddDays(-7)) &&
					Regex.IsMatch(files[i].Name,@"\A[A-F0-9]{64}\.timed\z"))files[i].Delete();
		}
		catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException){}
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
		var result=Build(obj,key);
		if(result.State==LyricsSet.Synced)
		{
			downloaded=result;
			downloadedText=result.Source=="LRCLIB · Word Sync" ? "yaml\n"+Net.Str(obj,"lyricsfile") : "lrc\n"+Net.Str(obj,"syncedLyrics");
		}
		return result;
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
		if(stop || !Enabled || !Settings.LyricsOnline || pending==null)throw new OperationCanceledException();
		if(DateTime.UtcNow.Ticks<Interlocked.Read(ref limitedUntil))
			throw new Exception(L.T("LRCLIB est très demandé", "LRCLIB is busy"));
		Requests++;
		string result = Net.Get(url, "application/json", out var status, out var retryAfter,3500,2097152);
		string message;
		switch (status)
		{
		case 200:
			return result;
		case 400:
		case 404:
			return null;
		case 429:
			Interlocked.Exchange(ref limitedUntil,DateTime.UtcNow.AddSeconds(Math.Max(30, retryAfter)).Ticks);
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
					num4 = Net.Bool(obj,"hasWordSync") ? 4 : 3;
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
		var timed=ReadLyricsFile(Net.Str(rec,"lyricsfile"),key);
		if(timed!=null)return timed;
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

	// Bounded reader for LRCLIB block sequences. Never expand YAML aliases or tags.
	// Unsupported documents fall back to syncedLyrics.
	private sealed class Cue
	{
		internal string Text;
		internal int Start=-1,End=-1;
	}

	internal static LyricsSet ReadLyricsFile(string yaml,string key)
	{
		if(string.IsNullOrEmpty(yaml) || yaml.Length>524288 || !yaml.Contains("words:"))return null;
		var lines=new List<LyricLine>();
		var words=new List<Cue>();
		Cue line=null,word=null;
		int indent=-1,section=-1,count=0;
		bool found=false,inside=false;
		bool Flush()
		{
			if(line==null)return true;
			if(line.Start<0 && words.Count>0)line.Start=words[0].Start;
			if(line.Start<0 || string.IsNullOrWhiteSpace(line.Text) || line.Text.Length>2048 ||
				lines.Count>=2048 || lines.Count>0 && line.Start<lines[lines.Count-1].Time*1000-.01)return false;
			var row=new LyricLine{Text=line.Text,Time=line.Start/1000d,End=Math.Max(0,line.End)/1000d};
			int cursor=0;
			var spans=new List<LyricWord>();
			for(int i=0;i<words.Count;i++)
			{
				var w=words[i];
				string token=w.Text?.Trim();
				if(string.IsNullOrEmpty(token) || w.Start<0 || i>0 && w.Start<words[i-1].Start)return false;
				int pos=line.Text.IndexOf(token,cursor,StringComparison.Ordinal);
				if(pos<0)return false;
				cursor=pos+token.Length;
				int end=w.End>w.Start?w.End:i+1<words.Count?words[i+1].Start:line.End;
				spans.Add(new LyricWord{Time=w.Start/1000d,End=Math.Max(0,end)/1000d,Start=pos,Length=token.Length});
			}
			row.Words=spans.ToArray();
			found|=spans.Count>0;
			lines.Add(row);
			words.Clear();
			return true;
		}
		using var reader=new StringReader(yaml);
		string raw;
		while((raw=reader.ReadLine())!=null)
		{
			if(raw.Length>4096)return null;
			string s=raw.TrimStart(' ');
			int depth=raw.Length-s.Length;
			if(!inside){inside=depth==0 && s.TrimEnd()=="lines:";continue;}
			if(s.Length==0 || s.StartsWith("#"))continue;
			if(s.StartsWith("- ") || s=="-")
			{
				if(indent<0)indent=depth;
				if(depth==indent)
				{
					if(!Flush())return null;
					line=new Cue(); word=null;section=-1;
				}
				else if(section>=0 && depth>=section)
				{
					if(++count>16384 || words.Count>=512)return null;
					words.Add(word=new Cue());
				}
				else return null;
				s=s.Substring(1).TrimStart();depth+=2;
			}
			else if(depth<=indent)break;
			else if(depth<=section){word=null;section=-1;}
			if(line==null)return null;
			if(s.TrimEnd()=="words:"){section=depth;continue;}
			int colon=s.IndexOf(':');
			if(colon<0)continue;
			string field=s.Substring(0,colon),v=s.Substring(colon+1).Trim();
			var target=word??line;
			if(field=="text")
			{
				if(v.Length>=2 && v[0]=='\'' && v[v.Length-1]=='\'')v=v.Substring(1,v.Length-2).Replace("''","'");
				else if(v.StartsWith("\""))
				{
					try{v=Net.Json(v) as string;}catch(ArgumentException){return null;}
				}
				target.Text=v;
			}
			else if(field=="start_ms" || field=="end_ms")
			{
				if(!int.TryParse(v,out int ms) || ms<0 || ms>86400000)return null;
				if(field=="start_ms")target.Start=ms;else target.End=ms;
			}
		}
		if(!Flush() || !found)return null;
		return new LyricsSet{Key=key,Source="LRCLIB · Word Sync",State=LyricsSet.Synced,Lines=lines.ToArray()};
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
