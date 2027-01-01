using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace MixMic;

internal static class Settings
{
	public static string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MixMic");

	public static bool CloseToTray = true;

	public static bool StartupAsked;

	public static bool Lyrics;
	public static volatile bool LyricFlow, LyricsOnline=true;
	public static volatile int LyricOffsetMs;

	public static bool Updates = true;

	public static int Wrist;

	public static string Theme = "orchid";

	public static string CustomColor = "#C4C9FF";

	public static bool MatchImage = true;
	public static bool WristImage = true;
	public static bool WristAmoled;
	public static bool WristAlwaysOn;
	public static bool WristGestures=true;
	public static bool WristPeek=true;
	public static bool SmartWrist = true;
	public static bool SmartGlance = true;
	public static bool SmartIsland = true, IslandColors = true, IslandTrackers = true, IslandSocket = true;
	public static bool IslandVrChat, IslandSound = true;
	public static volatile bool SignalAlerts;
	public static volatile string HideProfile="";
	public static volatile string SignalTrusted="";
	public static volatile bool SmartDnd, GroupMessages=true;
	public static float WristBrightness=1f;
	public static volatile bool Streamer, QuietNight=true, SoundPulse;
	public static bool AvatarOsc;
	public static bool FreeWrist;
	public static int PoseLeadHundredths;
	public static int WristDelay100=1000, WristSmoothing=2;
	public static bool HybridWatch=true;
	public static bool SleepMode, LiveGlance=true;
	public static float IslandSize=1.18f;
	public static volatile float IslandGain=.6f;
	public static volatile int SilentSounds, CustomSounds, ClockStyle;
	public static volatile string SoundDevice="";
	internal static int Option(Dictionary<string,string> data,string key,int max)
		=>data.TryGetValue(key,out var s) && int.TryParse(s,out int value) && value>=0 && value<=max ? value:0;
	public static WatchVisual Visual = WatchVisual.Wave;
	public static WatchLight Light = WatchLight.Auto;
	public static bool NightAt(DateTime time) => Light == WatchLight.Night ||
		(Light == WatchLight.Auto && (time.Hour >= 22 || time.Hour < 7));
	public static WatchFace Face;
	public static readonly WatchLayout[] Faces = new WatchLayout[4];
	public static WatchLayout Layout => Faces[(int)Face] ??= WatchLayout.Default(Face);
	public static float BackgroundDim = .43f;
	public static float CardOpacity = .73f;
	public static bool ReduceMotion;
	public static int BatteryAlert = 15;
	public static bool BatteryAlertsEnabled = true;
	public static bool TrackingAlerts;

	public static WristPlacement WristLeft = WristPlacement.Default;

	public static WristPlacement WristRight = WristPlacement.Default;

	private static readonly Dictionary<string,WristPlacement> profiles=new Dictionary<string,WristPlacement>();
	private static readonly string[] models={"","",""};
	internal static string Model(int hand)=>models[hand];
	internal static string MountKey(string marker)=>"mount."+marker+"."+BitConverter.ToString(
		System.Text.Encoding.UTF8.GetBytes(Model(marker[5]=='L'?1:2))).Replace("-","");
	internal static WristPlacement Mount(string key)=>profiles.TryGetValue(key,out var v)?v:null;
	internal static void SetMount(string key,WristPlacement p)
	{
		if(p==null)profiles.Remove(key);
		else profiles[key]=p;
	}
	internal static WristPlacement AutoTrim(string marker)
	{
		string key="trim."+marker+"."+BitConverter.ToString(
			System.Text.Encoding.UTF8.GetBytes(Model(marker[5]=='L'?1:2))).Replace("-","");
		if(!profiles.TryGetValue(key,out var trim))
			profiles[key]=trim=WristPlacement.Neutral;
		return trim;
	}
	private static string ProfileKey(int hand,string model)=> "profile"+hand+"."+BitConverter.ToString(
		System.Text.Encoding.UTF8.GetBytes(model)).Replace("-","");

	internal static bool SelectModel(int hand,string model)
	{
		if((hand!=1 && hand!=2) || string.IsNullOrWhiteSpace(model))return false;
		model=model.Trim().Replace("\r"," ").Replace("\n"," ");
		if(model.Length>72)model=model.Substring(0,72);
		if(models[hand]==model)return false;
		var current=hand==1?WristLeft:WristRight;
		if(models[hand]!="")profiles[ProfileKey(hand,models[hand])]=current.Copy();
		if(!profiles.TryGetValue(ProfileKey(hand,model),out var saved))
			saved=models[hand]==""?current:WristPlacement.Default;
		if(hand==1)WristLeft=saved.Copy();else WristRight=saved.Copy();
		models[hand]=model;
		return true;
	}

	private static void LoadProfiles(Dictionary<string,string> data)
	{
		profiles.Clear();
		for(int hand=1;hand<=2;hand++)
			models[hand]=data.TryGetValue("controller"+hand,out var model) && model.Length<=72?model:"";
		foreach(string key in data.Keys)
			if(profiles.Count<64 && key.Length<=450 &&
				System.Text.RegularExpressions.Regex.IsMatch(key,@"^(?:profile[12]\.[A-F0-9]+|(?:trim|mount|stereo)\.MMW[234]_[LR]_[A-F0-9]{48}\.[A-F0-9]*)$"))
				profiles[key]=Placement(data,key);
	}

	public static string Lang = "";

	public static string NotifiedVersion = "", DismissedVersion = "";
	public static string LastUpdateCheck = "";

	private static string FilePath => Path.Combine(Dir, "settings.txt");

	private static float F(Dictionary<string, string> d, string k, float def)
	{
		if (!d.TryGetValue(k, out var value) || !float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result)
			|| float.IsNaN(result) || float.IsInfinity(result))
		{
			return def;
		}
		return Math.Max(0f, Math.Min(1f, result));
	}

	private static bool B(Dictionary<string, string> d, string k, bool def)
	{
		if (!d.TryGetValue(k, out var value))
		{
			return def;
		}
		return value == "1";
	}

	private static void Gains(Dictionary<string, string> d, string k, Equalizer e)
	{
		float[] array = new float[10];
		if (d.TryGetValue(k, out var value))
		{
			string[] array2 = value.Split('/');
			for (int i = 0; i < Math.Min(array2.Length, array.Length); i++)
			{
				if (float.TryParse(array2[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
				{
					array[i] = result;
				}
			}
		}
		e.SetGains(array);
	}

	private static string Gains(Equalizer e)
	{
		return string.Join("/", Array.ConvertAll(e.Gains, (float x) => x.ToString(CultureInfo.InvariantCulture)));
	}

	private static WristPlacement Placement(Dictionary<string, string> d, string key)
	{
		WristPlacement p = key.StartsWith("profile",StringComparison.Ordinal) || key.StartsWith("wrist",StringComparison.Ordinal) ? WristPlacement.Default : WristPlacement.Neutral;
		if (!d.TryGetValue(key, out string value)) return p;
		string[] parts = value.Split('/');
		if (parts.Length != 7) return p;
		float[] v = new float[7];
		for (int i = 0; i < v.Length; i++)
		{
			if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]) || float.IsNaN(v[i]) || float.IsInfinity(v[i])) return p;
		}
		p.X = Math.Max(-0.2f, Math.Min(0.2f, v[0]));
		p.Y = Math.Max(-0.2f, Math.Min(0.2f, v[1]));
		p.Z = Math.Max(-0.2f, Math.Min(0.2f, v[2]));
		p.Pitch = Math.Max(-180f, Math.Min(180f, v[3]));
		p.Yaw = Math.Max(-180f, Math.Min(180f, v[4]));
		p.Roll = Math.Max(-180f, Math.Min(180f, v[5]));
		p.Scale = Math.Max(0.75f, Math.Min(1.5f, v[6]));
		return p;
	}

	private static string Placement(WristPlacement p)
	{
		return string.Join("/", Array.ConvertAll(new float[] { p.X, p.Y, p.Z, p.Pitch, p.Yaw, p.Roll, p.Scale }, x => x.ToString(CultureInfo.InvariantCulture)));
	}

	public static void Migrate()
	{
		string path = Path.Combine(Path.GetDirectoryName(Dir), "SpotiMic");
		if (Directory.Exists(Dir) || !Directory.Exists(path))
		{
			return;
		}
		try
		{
			Directory.CreateDirectory(Dir);
			string[] files = Directory.GetFiles(path);
			foreach (string text in files)
			{
				string fileName = Path.GetFileName(text);
				if (!fileName.EndsWith(".vrmanifest"))
				{
					File.Copy(text, Path.Combine(Dir, (fileName == "restore-spotify.txt") ? "restore-source.txt" : fileName));
				}
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}

	public static string Peek(string key)
	{
		try
		{
			string[] array = File.ReadAllLines(FilePath);
			foreach (string text in array)
			{
				if (text.StartsWith(key + "="))
				{
					return text.Substring(key.Length + 1);
				}
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
		return null;
	}

	public static void Load(Engine e)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		try
		{
			string[] array = File.ReadAllLines(FilePath);
			foreach (string text in array)
			{
				int num = text.IndexOf('=');
				if (num > 0)
				{
					dictionary[text.Substring(0, num)] = text.Substring(num + 1);
				}
			}
		}
		catch (IOException)
		{
		}
		e.Volume = F(dictionary, "volume", e.Volume);
		e.VoiceVolume = F(dictionary, "voice", e.VoiceVolume);
		e.DuckAmount = F(dictionary, "duckAmount", e.DuckAmount);
		e.DuckSensitivity = F(dictionary, "duckSensitivity", .5f);
		e.DuckRecovery = F(dictionary, "duckRecovery", .5f);
		e.SmartGain = B(dictionary, "smartGain", false);
		e.GainStrength = F(dictionary, "gainStrength", .75f);
		e.Enabled = B(dictionary, "enabled", def: false);
		e.Duck = B(dictionary, "duck", def: true);
		e.VoiceMuted = B(dictionary, "mute", def: false);
		e.Denoise = B(dictionary, "denoise", def: false);
		e.VoiceLevel = B(dictionary,"voiceLevel",false);
		e.VoiceClean = B(dictionary,"voiceClean",false);
		e.SmartGate = B(dictionary,"smartGate",false);
		e.RememberMics = B(dictionary,"rememberMics",false);
		e.Profiles.Load(dictionary.TryGetValue("micProfiles",out var micProfiles)?micProfiles:null);
		e.VoiceChange = B(dictionary, "voiceChange", false);
		e.VoicePitch = dictionary.TryGetValue("voicePitch", out var pitchText) &&
			int.TryParse(pitchText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pitch) &&
			pitch >= -40 && pitch <= 40 ? pitch : -15;
		e.VoiceTone = dictionary.TryGetValue("voiceTone", out var toneText) &&
			int.TryParse(toneText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int tone) &&
			tone >= -8 && tone <= 8 ? tone : -3;
		e.Cable = B(dictionary, "cable", def: false);
		e.Eq.Enabled = B(dictionary, "eq", def: false);
		e.LowLatency = B(dictionary, "lowLatency", def: true);
		CloseToTray = B(dictionary, "closeToTray", def: true);
		StartupAsked = B(dictionary, "startupAsked", def: false);
		Lyrics = B(dictionary, "lyrics", def: false);
		LyricFlow = B(dictionary, "lyricFlow", false);
		LyricOffsetMs=dictionary.TryGetValue("lyricOffsetMs",out var offsetText) &&
			int.TryParse(offsetText,out int lyricMs) && Math.Abs((long)lyricMs)<=5000 ? lyricMs : 0;
		LyricsOnline = B(dictionary, "lyricsOnline", true);
		Updates = B(dictionary, "updates", def: true);
		if (dictionary.TryGetValue("theme", out var theme) && Array.IndexOf(new string[] { "orchid", "soda", "forest", "dusk", "custom" }, theme) >= 0) Theme = theme;
		if (dictionary.TryGetValue("customColor", out var color) && color.Length == 7 && color[0] == '#' && int.TryParse(color.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _)) CustomColor = color;
		MatchImage = B(dictionary, "matchImage", true);
		WristImage = B(dictionary, "wristImage", true);
		WristAmoled = B(dictionary, "wristAmoled", false);
		WristAlwaysOn = B(dictionary, "wristAlwaysOn", false);
		WristGestures = B(dictionary, "wristGestures", true);
		WristPeek = B(dictionary, "wristPeek", true);
		SmartWrist = B(dictionary, "smartWrist", true);
		SmartGlance = B(dictionary, "smartGlance", true);
		SmartIsland = B(dictionary,"smartIsland",true);
		IslandColors = B(dictionary,"islandColors",true);
		IslandTrackers = B(dictionary,"islandTrackers",true);
		IslandSocket = B(dictionary,"islandSocket",true);
		IslandVrChat = B(dictionary,"islandVrChat",false);
		SignalAlerts = B(dictionary,"signalAlerts",false);
		HideProfile = dictionary.TryGetValue("signalHideProfile",out var selected) && SignalList.IsId(selected) ? selected.ToLowerInvariant() : "";
		SignalTrusted = dictionary.TryGetValue("signalTrusted",out var trusted) ? SignalLocal.Normalize(trusted) : "";
		IslandSound = B(dictionary,"islandSound",true);
		SmartDnd=B(dictionary,"smartDnd",false);
		GroupMessages=B(dictionary,"groupMessages",true);
		float brightness=F(dictionary,"wristBrightness",1);
		WristBrightness=float.IsNaN(brightness)?1:Math.Max(.2f,Math.Min(1,brightness));
		LoadProfiles(dictionary);
		Streamer=B(dictionary,"streamer",false);
		QuietNight=B(dictionary,"quietNight",true);
		SoundPulse=B(dictionary,"soundPulse",false);
		AvatarOsc=B(dictionary,"avatarOsc",false);
		FreeWrist=B(dictionary,"freeWrist",!AvatarOsc);
		PoseLeadHundredths=dictionary.TryGetValue("poseLead100",out var savedLead) &&
			int.TryParse(savedLead,out int nLead) && nLead>=0 && nLead<=2500 ? nLead : 0;
		WristDelay100=dictionary.TryGetValue("wristDelay100",out var delay) &&
			int.TryParse(delay,out int delay100) && delay100>=0 && delay100<=4000 ? delay100 : 1000;
		WristSmoothing=dictionary.ContainsKey("wristSmoothing")?Option(dictionary,"wristSmoothing",3):2;
		HybridWatch=B(dictionary,"hybridWatch",true);
		SleepMode=B(dictionary,"sleepMode",false);
		LiveGlance=B(dictionary,"liveGlance",true);
		IslandSize=F(dictionary,"islandSize",1.18f);
		if(!(IslandSize>=1 && IslandSize<=1.45f))IslandSize=1.18f;
		IslandGain=F(dictionary,"islandGain",.6f);
		if(float.IsNaN(IslandGain))IslandGain=.6f;
		IslandGain=Math.Max(0,Math.Min(1,IslandGain));
		SilentSounds=Option(dictionary,"silentSounds",65535);
		CustomSounds=Option(dictionary,"customSounds",65535);
		ClockStyle=Option(dictionary,"clockStyle",3);
		SoundDevice=dictionary.TryGetValue("soundDevice",out var deviceName)?deviceName:"";
		Visual = dictionary.TryGetValue("watchVisual", out var vis) && int.TryParse(vis,out int v) && v >= 0 && v <= 3 ? (WatchVisual)v : WatchVisual.Wave;
		Light = dictionary.TryGetValue("watchLight", out var light) && int.TryParse(light,out int l) && l >= 0 && l <= 2 ? (WatchLight)l : WatchLight.Auto;
		Face = dictionary.TryGetValue("watchFace", out var face) && int.TryParse(face, out int index) &&
			index >= 0 && index < Faces.Length ? (WatchFace)index : WatchFace.Music;
		for (int i = 0; i < Faces.Length; i++)
		{
			dictionary.TryGetValue("watchLayout" + i, out var saved);
			Faces[i] = WatchLayout.Parse((WatchFace)i, saved);
		}
		BackgroundDim = F(dictionary, "backgroundDim", .43f);
		CardOpacity = F(dictionary, "cardOpacity", .73f);
		if (float.IsNaN(BackgroundDim)) BackgroundDim = .43f;
		if (float.IsNaN(CardOpacity)) CardOpacity = .73f;
		ReduceMotion = B(dictionary, "reduceMotion", def: false);
		BatteryAlertsEnabled = B(dictionary, "batteryAlertsEnabled", def: true);
		TrackingAlerts = B(dictionary, "trackingAlerts", def: false);
		BatteryAlert = dictionary.TryGetValue("batteryAlert", out var battery) &&
			int.TryParse(battery, out int limit) && (limit == 10 || limit == 15 || limit == 20 || limit == 25)
			? limit : 15;
		TrackerMap.Load(dictionary.TryGetValue("trackerMap", out var roles) ? roles : "");
		WristLeft = Placement(dictionary, "wristLeft");
		WristRight = Placement(dictionary, "wristRight");
		if (dictionary.TryGetValue("mic", out var value))
		{
			e.MicId = value;
		}
		if (dictionary.TryGetValue("source", out value) && value != "")
		{
			e.SourceApp = value;
		}
		if (dictionary.TryGetValue("wrist", out value))
		{
			int.TryParse(value, out Wrist);
		}
		Wrist = Math.Max(0, Math.Min(2, Wrist));
		if (dictionary.TryGetValue("lang", out value))
		{
			Lang = value;
		}
		if (dictionary.TryGetValue("lastUpdateCheck", out value))
		{
			LastUpdateCheck = value;
		}
		if (dictionary.TryGetValue("notifiedVersion", out value)) NotifiedVersion = value;
		if (dictionary.TryGetValue("dismissedVersion", out value)) DismissedVersion = value;
		Gains(dictionary, "eqGains", e.Eq);
	}

	public static void Save(Engine e)
	{
		CultureInfo invariantCulture = CultureInfo.InvariantCulture;
		try
		{
			Directory.CreateDirectory(Dir);
			var lines=new List<string>
			{
				"volume=" + e.Volume.ToString(invariantCulture),
				"voice=" + e.VoiceVolume.ToString(invariantCulture),
				"duckAmount=" + e.DuckAmount.ToString(invariantCulture),
				"duckSensitivity=" + e.DuckSensitivity.ToString(invariantCulture),
				"duckRecovery=" + e.DuckRecovery.ToString(invariantCulture),
				"smartGain=" + (e.SmartGain ? 1 : 0),
				"gainStrength=" + e.GainStrength.ToString(invariantCulture),
				"enabled=" + (e.Enabled ? 1 : 0),
				"duck=" + (e.Duck ? 1 : 0),
				"mute=" + (e.VoiceMuted ? 1 : 0),
				"denoise=" + (e.Denoise ? 1 : 0),
				"voiceLevel=" + (e.VoiceLevel ? 1 : 0),
				"voiceClean=" + (e.VoiceClean ? 1 : 0),
				"smartGate=" + (e.SmartGate ? 1 : 0),
				"rememberMics=" + (e.RememberMics ? 1 : 0),
				"micProfiles=" + e.Profiles.Save(e),
				"voiceChange=" + (e.VoiceChange ? 1 : 0),
				"voicePitch=" + e.VoicePitch.ToString(invariantCulture),
				"voiceTone=" + e.VoiceTone.ToString(invariantCulture),
				"cable=" + (e.Cable ? 1 : 0),
				"eq=" + (e.Eq.Enabled ? 1 : 0),
				"lowLatency=" + (e.LowLatency ? 1 : 0),
				"closeToTray=" + (CloseToTray ? 1 : 0),
				"startupAsked=" + (StartupAsked ? 1 : 0),
				"lyrics=" + (Lyrics ? 1 : 0),
				"lyricFlow="+(LyricFlow?1:0),
				"lyricOffsetMs="+LyricOffsetMs,
				"lyricsOnline="+(LyricsOnline?1:0),
				"wrist=" + Wrist,
				"theme=" + Theme,
				"customColor=" + CustomColor,
				"matchImage=" + (MatchImage ? 1 : 0),
				"wristImage=" + (WristImage ? 1 : 0),
				"wristAmoled=" + (WristAmoled ? 1 : 0),
				"wristAlwaysOn=" + (WristAlwaysOn ? 1 : 0),
				"wristGestures=" + (WristGestures ? 1 : 0),
				"wristPeek=" + (WristPeek ? 1 : 0),
				"smartWrist=" + (SmartWrist ? 1 : 0),
				"smartGlance=" + (SmartGlance ? 1 : 0),
				"smartIsland=" + (SmartIsland ? 1 : 0),
				"islandColors=" + (IslandColors ? 1 : 0),
				"islandTrackers=" + (IslandTrackers ? 1 : 0),
				"islandSocket=" + (IslandSocket ? 1 : 0),
				"islandVrChat=" + (IslandVrChat ? 1 : 0),
				"signalAlerts=" + (SignalAlerts ? 1 : 0),
				"signalHideProfile="+HideProfile,
				"signalTrusted="+SignalTrusted,
				"islandSound=" + (IslandSound ? 1 : 0),
				"smartDnd="+(SmartDnd?1:0),
				"groupMessages="+(GroupMessages?1:0),
				"wristBrightness="+WristBrightness.ToString(invariantCulture),
				"streamer="+(Streamer?1:0),
				"quietNight="+(QuietNight?1:0),
				"soundPulse="+(SoundPulse?1:0),
				"avatarOsc="+(AvatarOsc?1:0),
				"freeWrist="+(FreeWrist?1:0),
				"poseLead100="+PoseLeadHundredths.ToString(invariantCulture),
				"wristDelay100="+WristDelay100.ToString(invariantCulture),
				"wristSmoothing="+WristSmoothing.ToString(invariantCulture),
				"hybridWatch="+(HybridWatch?1:0),
				"sleepMode="+(SleepMode?1:0),
				"liveGlance="+(LiveGlance?1:0),
				"islandSize="+IslandSize.ToString(invariantCulture),
				"islandGain="+IslandGain.ToString(invariantCulture),
				"silentSounds="+SilentSounds,
				"customSounds="+CustomSounds,
				"soundDevice="+SoundDevice,
				"clockStyle="+ClockStyle,
				"watchVisual=" + (int)Visual,
				"watchLight=" + (int)Light,
				"watchFace=" + (int)Face,
				"watchLayout0=" + (Faces[0] ?? WatchLayout.Default(WatchFace.Music)).Code,
				"watchLayout1=" + (Faces[1] ?? WatchLayout.Default(WatchFace.Analog)).Code,
				"watchLayout2=" + (Faces[2] ?? WatchLayout.Default(WatchFace.Digital)).Code,
				"watchLayout3=" + (Faces[3] ?? WatchLayout.Default(WatchFace.Minimal)).Code,
				"backgroundDim=" + BackgroundDim.ToString(invariantCulture),
				"cardOpacity=" + CardOpacity.ToString(invariantCulture),
				"reduceMotion=" + (ReduceMotion ? 1 : 0),
				"batteryAlertsEnabled=" + (BatteryAlertsEnabled ? 1 : 0),
				"trackingAlerts=" + (TrackingAlerts ? 1 : 0),
				"batteryAlert=" + BatteryAlert,
				"trackerMap=" + TrackerMap.Serialize(),
				"wristLeft=" + Placement(WristLeft),
				"wristRight=" + Placement(WristRight),
				"updates=" + (Updates ? 1 : 0),
				"lang=" + Lang,
				"lastUpdateCheck=" + LastUpdateCheck,
				"notifiedVersion=" + NotifiedVersion,
				"dismissedVersion=" + DismissedVersion,
				"eqGains=" + Gains(e.Eq),
				"source=" + e.SourceApp,
				"mic=" + e.MicId
			};
			for(int hand=1;hand<=2;hand++)
			{
				if(models[hand]=="")continue;
				lines.Add("controller"+hand+"="+models[hand]);
				profiles[ProfileKey(hand,models[hand])]=(hand==1?WristLeft:WristRight).Copy();
			}
			foreach(var profile in profiles)
			{
				if(profile.Key.StartsWith("trim.",StringComparison.Ordinal) && profile.Value.Matches(WristPlacement.Neutral))continue;
				lines.Add(profile.Key+"="+Placement(profile.Value));
			}
			File.WriteAllLines(FilePath,lines);
		}
		catch (IOException)
		{
		}
	}
}
