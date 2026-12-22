using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;

namespace MixMic;

internal class Updater
{
	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct FileInfoW
	{
		public int Size;

		public string Path;

		public IntPtr Handle;

		public IntPtr Subject;
	}

	private struct TrustData
	{
		public int Size;

		public IntPtr Policy;

		public IntPtr SipData;

		public int UiChoice;

		public int Revocation;

		public int Choice;

		public IntPtr File;

		public int Action;

		public IntPtr State;

		public IntPtr Url;

		public int Flags;

		public int Context;
	}

	public const int Idle = 0;

	public const int Checking = 1;

	public const int UpToDate = 2;

	public const int Available = 3;

	public const int Downloading = 4;

	public const int Ready = 5;

	public const int Failed = 6;

	public static string Api = "https://api.github.com/repos/meozlepetitdev/MixMic/releases/latest";

	public static string Allowed = "https://github.com/meozlepetitdev/MixMic/releases/download/";

	public static string ExeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);

	public volatile int State;

	public volatile string Latest = "";

	public volatile string Error = "";

	public volatile string Page = "https://github.com/meozlepetitdev/MixMic/releases";

	public volatile float Progress;

	public long Size;

	private string zipUrl;

	private string hashUrl;

	private string assetDigest;

	private string staged;

	private DateTime nextAutomaticCheck;

	private readonly object busy = new object();

	private bool working;

	public static Version Current => Parse(Net.Version);

	public static Version Parse(string tag)
	{
		string text = (tag ?? "").Trim().TrimStart('v', 'V');
		int num = text.IndexOfAny(new char[2] { '-', '+' });
		if (num > 0)
		{
			text = text.Substring(0, num);
		}
		if (!Version.TryParse(text, out var result))
		{
			return null;
		}
		return new Version(result.Major, result.Minor, Math.Max(0, result.Build));
	}

	private bool Begin()
	{
		lock (busy)
		{
			if (working)
			{
				return false;
			}
			working = true;
			return true;
		}
	}

	private void End()
	{
		lock (busy)
		{
			working = false;
		}
	}

	private void Run(ThreadStart job)
	{
		Thread thread = new Thread(() =>
		{
			try
			{
				job();
			}
			finally
			{
				End();
			}
		});
		thread.IsBackground = true;
		thread.Name = "Mise à jour";
		thread.Start();
	}

	public void CheckDaily()
	{
		DateTime now = DateTime.UtcNow;
		bool pending = State == Available && Latest != Settings.DismissedVersion;
		if (Settings.Updates && now >= nextAutomaticCheck && !pending && State != Downloading && State != Ready && CheckDue(Settings.LastUpdateCheck,now))
		{
			Check();
		}
	}

	internal static bool CheckDue(string last,DateTime utcNow)
	{
		if (!DateTime.TryParse(last, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind,out var stamp)) return true;
		double hours=(utcNow-stamp.ToUniversalTime()).TotalHours;
		return hours < 0 || hours >= 20;
	}

	public void Check()
	{
		if (!Begin())
		{
			return;
		}
		State = 1;
		nextAutomaticCheck = DateTime.UtcNow.AddMinutes(30);
		Error = "";
		Run(() =>
		{
			try
			{
				State = (Look() ? 3 : 2);
				Settings.LastUpdateCheck = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
			}
			catch (Exception ex)
			{
				Error = ex.Message;
				State = 6;
			}
		});
	}

	private bool Look()
	{
		string text = Net.Get(Api, "application/vnd.github+json", out var status, out var _);
		return ReadRelease(text,status);
	}

	internal bool ReadRelease(string text,int status)
	{
		switch (status)
		{
		case 404:
			throw new Exception(L.T("Version GitHub introuvable (404). Réessayez plus tard.","GitHub release unavailable (404). Try again later."));
		case 200:
			if (text != null)
			{
				object obj;
				try
				{
					obj = Net.Json(text);
				}
				catch (ArgumentException)
				{
					throw new Exception(L.T("Réponse de GitHub illisible", "Unreadable answer from GitHub"));
				}
				catch (InvalidOperationException)
				{
					throw new Exception(L.T("Réponse de GitHub illisible", "Unreadable answer from GitHub"));
				}
				Version version = Parse(Net.Str(obj, "tag_name"));
				// The original release used the non-version tag "Release".
				// Its ZIP name still contains the version.
				if (version == null && (obj as IDictionary<string, object>)?.TryGetValue("assets", out var legacyAssets) == true && legacyAssets is object[] legacyList)
				{
					foreach (object asset in legacyList)
					{
						string name = Net.Str(asset, "name") ?? "";
						if (name.StartsWith("MixMic-", StringComparison.Ordinal) && name.EndsWith(".zip", StringComparison.Ordinal))
							version = Parse(name.Substring(7, name.Length - 11));
					}
				}
				Version current = Current;
				string text2 = Net.Str(obj, "html_url");
				if (text2 != null && text2.StartsWith("https://github.com/meozlepetitdev/MixMic/"))
				{
					Page = text2;
				}
				if (version == null || current == null)
					throw new Exception(L.T("Version GitHub illisible", "Unreadable GitHub release version"));
				if (version <= current)
				{
					return false;
				}
				string text3 = version.ToString(3);
				string text4 = "MixMic-" + text3 + ".zip";
				IDictionary<string, object> dictionary = obj as IDictionary<string, object>;
				zipUrl = (hashUrl = assetDigest = null);
				if (dictionary != null && dictionary.TryGetValue("assets", out var value) && value is object[])
				{
					object[] array = (object[])value;
					foreach (object o in array)
					{
						string text5 = Net.Str(o, "name");
						string text6 = Net.Str(o, "browser_download_url");
						if (text6 != null && text6.StartsWith(Allowed, StringComparison.Ordinal))
						{
							if (text5 == text4)
							{
								zipUrl = text6;
								double size = Net.Num(o, "size");
								Size = double.IsNaN(size) || size < 0 || size > 67108864 ? 0 : (long)size;
								string digest = Net.Str(o, "digest");
								if (digest != null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) assetDigest = digest.Substring(7);
							}
							else if (text5 == text4 + ".sha256")
							{
								hashUrl = text6;
							}
						}
					}
				}
				if (zipUrl == null || (hashUrl == null && assetDigest == null))
				{
					throw new Exception(L.T("Cette version ne contient pas une archive et une empreinte vérifiables. Utilisez la page GitHub pour l’installation manuelle.", "This release has no verifiable archive and checksum. Install it manually from GitHub."));
				}
				Latest = text3;
				return true;
			}
			goto default;
		default:
			throw new Exception((status == 0) ? L.T("Pas de connexion à GitHub", "Can't reach GitHub") : L.F("GitHub ne répond pas ({0})", "GitHub isn't responding ({0})", status));
		}
	}

	public void Download()
	{
		if (State != 3 || !Begin())
		{
			return;
		}
		State = 4;
		Progress = 0f;
		Error = "";
		Run(() =>
		{
			try
			{
				staged = Fetch();
				State = 5;
			}
			catch (Exception ex)
			{
				Error = ex.Message;
				State = 6;
			}
		});
	}

	private string Fetch()
	{
		string text = Path.Combine(Path.GetTempPath(), "MixMic-update-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		string text2 = Path.Combine(text, "MixMic-" + Latest + ".zip");
		string text3 = assetDigest;
		if (hashUrl != null)
		{
			text3 = Net.Get(hashUrl, null, out var status, out var _);
			if (status != 200) text3 = assetDigest;
		}
		if (string.IsNullOrWhiteSpace(text3))
			throw new Exception(L.T("Empreinte SHA-256 introuvable", "SHA-256 checksum not found"));
		string text4 = text3.Trim().Split(' ', '\t', '\r', '\n')[0].ToLowerInvariant();
		if (text4.Length != 64 || !System.Text.RegularExpressions.Regex.IsMatch(text4, "\\A[0-9a-f]{64}\\z"))
		{
			throw new Exception(L.T("Empreinte SHA-256 illisible", "Unreadable SHA-256 checksum"));
		}
		HttpWebRequest httpWebRequest = Net.Open(zipUrl, 30000);
		using (HttpWebResponse httpWebResponse = (HttpWebResponse)httpWebRequest.GetResponse())
		{
			using Stream stream = httpWebResponse.GetResponseStream();
			using FileStream fileStream = File.Create(text2);
			long num = ((httpWebResponse.ContentLength > 0) ? httpWebResponse.ContentLength : Size);
			long num2 = 0L;
			byte[] array = new byte[65536];
			int num3;
			while ((num3 = stream.Read(array, 0, array.Length)) > 0)
			{
				num2 += num3;
				if (num2 > 67108864)
				{
					throw new Exception(L.T("Archive trop grande", "Archive too large"));
				}
				fileStream.Write(array, 0, num3);
				if (num > 0)
				{
					Progress = (float)Math.Min(1.0, (double)num2 / (double)num);
				}
			}
		}
		string text5;
		using (FileStream inputStream = File.OpenRead(text2))
		{
			using SHA256 sHA = SHA256.Create();
			text5 = BitConverter.ToString(sHA.ComputeHash(inputStream)).Replace("-", "").ToLowerInvariant();
		}
		if (text5 != text4)
		{
			throw new Exception(L.T("Archive abîmée : l'empreinte SHA-256 ne correspond pas", "Damaged archive: the SHA-256 checksum doesn't match"));
		}
		string text6 = Path.Combine(text, "files");
		Directory.CreateDirectory(text6);
		string value = Path.GetFullPath(text6) + Path.DirectorySeparatorChar;
		using (ZipArchive zipArchive = ZipFile.OpenRead(text2))
		{
			long expanded = 0;
			foreach (ZipArchiveEntry entry in zipArchive.Entries)
			{
				if (entry.Length > 67108864 || (expanded += entry.Length) > 134217728)
					throw new Exception(L.T("Archive décompressée trop grande", "Expanded archive too large"));
				string name = entry.FullName.Replace('\\', '/');
				if (name.StartsWith("MixMic/", StringComparison.Ordinal) && !name.EndsWith("/"))
				{
					string fullPath = Path.GetFullPath(Path.Combine(text6, name.Substring(7).Replace('/', Path.DirectorySeparatorChar)));
					if (!fullPath.StartsWith(value, StringComparison.OrdinalIgnoreCase))
					{
						throw new Exception(L.T("Archive refusée : chemin invalide", "Archive rejected: invalid path"));
					}
					Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
					entry.ExtractToFile(fullPath, overwrite: true);
				}
			}
		}
		string text7 = Path.Combine(text6, "MixMic.exe");
		if (!File.Exists(text7))
		{
			throw new Exception(L.T("Archive refusée : MixMic.exe absent", "Archive rejected: MixMic.exe missing"));
		}
		if (!File.Exists(Path.Combine(text6, "MixMic.exe.config")) || !File.Exists(Path.Combine(text6, "model", "fastenhancer_b_spec.onnx")))
			throw new Exception(L.T("Archive incomplète : configuration ou modèle absent", "Incomplete archive: configuration or model missing"));
		FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(text7);
		if (versionInfo.FileDescription != "MixMic" || Parse(versionInfo.ProductVersion) == null || Parse(versionInfo.ProductVersion).ToString(3) != Latest)
		{
			throw new Exception(L.T("Archive refusée : version inattendue", "Archive rejected: unexpected version"));
		}
		string text8 = Signer(Path.Combine(ExeDir, "MixMic.exe"));
		if (text8 != null && Signer(text7) != text8)
		{
			throw new Exception(L.T("Archive refusée : signature différente", "Archive rejected: different signature"));
		}
		return text6;
	}

	public void StartInstall(bool tray, bool vr)
	{
		if (State != Ready || staged == null) throw new InvalidOperationException();
		try
		{
			UpdateInstaller.Start(staged, ExeDir, tray, vr);
		}
		catch (Exception ex)
		{
			State = Failed;
			Error = ex is UnauthorizedAccessException ? L.T("Dossier protégé : installez la nouvelle version à la main", "Protected folder: install the new version manually") : ex.Message;
			throw;
		}
	}

	// Legacy versions created .old files. Leave unrelated files untouched.
	public static void Clean() { }

	[DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
	private static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref TrustData data);

	public static string Signer(string path)
	{
		FileInfoW structure = new FileInfoW
		{
			Size = Marshal.SizeOf(typeof(FileInfoW)),
			Path = path
		};
		IntPtr intPtr = Marshal.AllocHGlobal(structure.Size);
		try
		{
			Marshal.StructureToPtr(structure, intPtr, fDeleteOld: false);
			TrustData data = new TrustData
			{
				Size = Marshal.SizeOf(typeof(TrustData)),
				UiChoice = 2,
				Revocation = 0,
				Choice = 1,
				File = intPtr,
				Action = 1
			};
			Guid action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
			int num = WinVerifyTrust(new IntPtr(-1), ref action, ref data);
			data.Action = 2;
			WinVerifyTrust(new IntPtr(-1), ref action, ref data);
			if (num != 0)
			{
				return null;
			}
			return new X509Certificate2(X509Certificate.CreateFromSignedFile(path)).Subject;
		}
		catch (CryptographicException)
		{
			return null;
		}
		finally
		{
			Marshal.DestroyStructure(intPtr, typeof(FileInfoW));
			Marshal.FreeHGlobal(intPtr);
		}
	}
}
