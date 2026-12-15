using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace MixMic;

internal static class L
{
	public static readonly string[] Codes;

	private static readonly string[] Names;

	private static Dictionary<string, string> table;

	public static string Code { get; private set; }

	public static bool Fr => Code == "fr";

	static L()
	{
		Codes = new string[14]
		{
			"fr", "en", "de", "es", "it", "pt", "pl", "nl", "tr", "ru",
			"uk", "ja", "ko", "zh"
		};
		Names = new string[14]
		{
			"Français", "English", "Deutsch", "Español", "Italiano", "Português (Brasil)", "Polski", "Nederlands", "Türkçe", "Русский",
			"Українська", "日本語", "한국어", "简体中文"
		};
		Set("");
	}

	public static string Name(string code)
	{
		int num = Array.IndexOf(Codes, code);
		if (num >= 0)
		{
			return Names[num];
		}
		return code;
	}

	public static string FromWindows()
	{
		CultureInfo currentUICulture = CultureInfo.CurrentUICulture;
		if (currentUICulture.Name.StartsWith("zh") && !currentUICulture.Name.Contains("Hans") && !(currentUICulture.Name == "zh-CN") && !(currentUICulture.Name == "zh-SG"))
		{
			return "en";
		}
		string twoLetterISOLanguageName = currentUICulture.TwoLetterISOLanguageName;
		if (Array.IndexOf(Codes, twoLetterISOLanguageName) < 0)
		{
			return "en";
		}
		return twoLetterISOLanguageName;
	}

	public static void Set(string code)
	{
		string text = ((code == "" || Array.IndexOf(Codes, code) < 0) ? FromWindows() : code);
		table = ((text == "fr" || text == "en") ? null : Load(text));
		Code = text;
	}

	public static string T(string fr, string en)
	{
		string code = Code;
		if (code == "fr")
		{
			return fr;
		}
		Dictionary<string, string> dictionary = table;
		if (dictionary == null || !dictionary.TryGetValue(en, out var value) || !(value != ""))
		{
			return en;
		}
		return value;
	}

	public static string F(string fr, string en, params object[] args)
	{
		try
		{
			return string.Format(CultureInfo.CurrentCulture, T(fr, en), args);
		}
		catch (FormatException)
		{
			return string.Format(CultureInfo.CurrentCulture, (Code == "fr") ? fr : en, args);
		}
	}

	public static string Upper(string s)
	{
		try
		{
			string name;
			if (Code == "pt")
			{
				name = "pt-BR";
			}
			else
			{
				name = ((Code == "zh") ? "zh-CN" : Code);
			}
			return s.ToUpper(CultureInfo.GetCultureInfo(name));
		}
		catch (CultureNotFoundException)
		{
			return s.ToUpperInvariant();
		}
	}

	private static Dictionary<string, string> Load(string code)
	{
		string text = null;
		try
		{
			string path = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "lang", code + ".po");
			if (File.Exists(path))
			{
				text = File.ReadAllText(path, Encoding.UTF8);
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
		if (text == null)
		{
			using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("lang." + code + ".po");
			if (stream != null)
			{
				using StreamReader streamReader = new StreamReader(stream, Encoding.UTF8);
				text = streamReader.ReadToEnd();
			}
		}
		if (text != null)
		{
			return ParsePo(text);
		}
		return null;
	}

	public static Dictionary<string, string> ParsePo(string text)
	{
		Dictionary<string, string> d = new Dictionary<string, string>();
		string id = null;
		StringBuilder cur = new StringBuilder();
		int mode = 0;
		bool fuzzy = false;
		bool flag = false;
		Action action = () =>
		{
			if (mode == 2 && !string.IsNullOrEmpty(id) && cur.Length > 0 && !fuzzy)
			{
				d[id] = cur.ToString();
			}
		};
		string[] array = text.Replace("\r", "").Split('\n');
		foreach (string text2 in array)
		{
			string text3 = text2.Trim();
			if (text3.StartsWith("#,"))
			{
				if (text3.Contains("fuzzy"))
				{
					flag = true;
				}
			}
			else
			{
				if (text3 == "" || text3.StartsWith("#"))
				{
					continue;
				}
				if (text3.StartsWith("msgctxt "))
				{
					action();
					mode = 3;
					cur = new StringBuilder();
				}
				else if (text3.StartsWith("msgid "))
				{
					if (mode != 3)
					{
						action();
					}
					mode = 1;
					cur = new StringBuilder(Unquote(text3.Substring(6)));
					fuzzy = flag;
					flag = false;
				}
				else if (text3.StartsWith("msgstr "))
				{
					if (mode == 1)
					{
						id = cur.ToString();
					}
					mode = 2;
					cur = new StringBuilder(Unquote(text3.Substring(7)));
				}
				else if (text3.StartsWith("\"") && mode != 0)
				{
					cur.Append(Unquote(text3));
				}
			}
		}
		action();
		return d;
	}

	private static string Unquote(string s)
	{
		s = s.Trim();
		if (s.Length < 2 || s[0] != '"' || s[s.Length - 1] != '"')
		{
			return "";
		}
		StringBuilder stringBuilder = new StringBuilder();
		for (int i = 1; i < s.Length - 1; i++)
		{
			char c = s[i];
			if (c == '\\' && i + 1 < s.Length - 1)
			{
				char c2 = s[++i];
				stringBuilder.Append(c2 switch
				{
					't' => '\t', 
					'n' => '\n', 
					_ => c2, 
				});
			}
			else
			{
				stringBuilder.Append(c);
			}
		}
		return stringBuilder.ToString();
	}
}
