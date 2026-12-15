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

	public static bool Updates = true;

	public static int Wrist;

	public static string Lang = "";

	public static string LastUpdateCheck = "";

	private static string FilePath => Path.Combine(Dir, "settings.txt");

	private static float F(Dictionary<string, string> d, string k, float def)
	{
		if (!d.TryGetValue(k, out var value) || !float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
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
		e.ListenVolume = F(dictionary, "listenVolume", e.ListenVolume);
		e.Enabled = B(dictionary, "enabled", def: false);
		e.Duck = B(dictionary, "duck", def: true);
		e.VoiceMuted = B(dictionary, "mute", def: false);
		e.Denoise = B(dictionary, "denoise", def: false);
		e.Cable = B(dictionary, "cable", def: false);
		e.Eq.Enabled = B(dictionary, "eq", def: false);
		e.ListenEq.Enabled = B(dictionary, "listenEq", def: false);
		e.LowLatency = B(dictionary, "lowLatency", def: true);
		e.Listen = B(dictionary, "listen", def: false);
		CloseToTray = B(dictionary, "closeToTray", def: true);
		StartupAsked = B(dictionary, "startupAsked", def: false);
		Lyrics = B(dictionary, "lyrics", def: false);
		Updates = B(dictionary, "updates", def: true);
		if (dictionary.TryGetValue("mic", out var value))
		{
			e.MicId = value;
		}
		if (dictionary.TryGetValue("source", out value) && value != "")
		{
			e.SourceApp = value;
		}
		if (dictionary.TryGetValue("listenDevice", out value))
		{
			e.ListenDevice = value;
		}
		if (dictionary.TryGetValue("wrist", out value))
		{
			int.TryParse(value, out Wrist);
		}
		Wrist = Math.Max(0, Math.Min(2, Wrist));
		int result = 0;
		if (dictionary.TryGetValue("voiceChanger", out value))
		{
			int.TryParse(value, out result);
		}
		e.Changer.Preset = Math.Max(0, Math.Min(3, result));
		e.Changer.Semitones = Math.Max(-12f, Math.Min(12f, F(dictionary, "vcPitch", 0f)));
		e.Changer.Timbre = Math.Max(-30f, Math.Min(30f, F(dictionary, "vcTimbre", 0f)));
		e.Changer.Robot = B(dictionary, "vcRobot", def: false);
		e.AiVoiceOn = B(dictionary, "aiVoice", def: false);
		if (dictionary.TryGetValue("lang", out value))
		{
			Lang = value;
		}
		if (dictionary.TryGetValue("lastUpdateCheck", out value))
		{
			LastUpdateCheck = value;
		}
		Gains(dictionary, "eqGains", e.Eq);
		Gains(dictionary, "listenEqGains", e.ListenEq);
	}

	public static void Save(Engine e)
	{
		CultureInfo invariantCulture = CultureInfo.InvariantCulture;
		try
		{
			Directory.CreateDirectory(Dir);
			File.WriteAllLines(FilePath, new string[30]
			{
				"volume=" + e.Volume.ToString(invariantCulture),
				"voice=" + e.VoiceVolume.ToString(invariantCulture),
				"duckAmount=" + e.DuckAmount.ToString(invariantCulture),
				"listenVolume=" + e.ListenVolume.ToString(invariantCulture),
				"enabled=" + (e.Enabled ? 1 : 0),
				"duck=" + (e.Duck ? 1 : 0),
				"mute=" + (e.VoiceMuted ? 1 : 0),
				"denoise=" + (e.Denoise ? 1 : 0),
				"cable=" + (e.Cable ? 1 : 0),
				"eq=" + (e.Eq.Enabled ? 1 : 0),
				"listenEq=" + (e.ListenEq.Enabled ? 1 : 0),
				"lowLatency=" + (e.LowLatency ? 1 : 0),
				"listen=" + (e.Listen ? 1 : 0),
				"closeToTray=" + (CloseToTray ? 1 : 0),
				"startupAsked=" + (StartupAsked ? 1 : 0),
				"lyrics=" + (Lyrics ? 1 : 0),
				"wrist=" + Wrist,
				"voiceChanger=" + e.Changer.Preset,
				"vcPitch=" + e.Changer.Semitones.ToString(invariantCulture),
				"vcTimbre=" + e.Changer.Timbre.ToString(invariantCulture),
				"vcRobot=" + (e.Changer.Robot ? 1 : 0),
				"aiVoice=" + (e.AiVoiceOn ? 1 : 0),
				"updates=" + (Updates ? 1 : 0),
				"lang=" + Lang,
				"lastUpdateCheck=" + LastUpdateCheck,
				"eqGains=" + Gains(e.Eq),
				"listenEqGains=" + Gains(e.ListenEq),
				"source=" + e.SourceApp,
				"listenDevice=" + e.ListenDevice,
				"mic=" + e.MicId
			});
		}
		catch (IOException)
		{
		}
	}
}
