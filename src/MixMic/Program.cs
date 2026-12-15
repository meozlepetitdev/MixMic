using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace MixMic;

internal static class Program
{
	[STAThread]
	private static int Main(string[] args)
	{
		List<string> list = new List<string>(args);
		int num = list.IndexOf("--lang");
		L.Set((num >= 0 && num + 1 < list.Count) ? list[num + 1] : (Settings.Peek("lang") ?? ""));
		int num2 = list.IndexOf("--wait");
		if (num2 >= 0 && num2 + 1 < list.Count && int.TryParse(list[num2 + 1], out var result))
		{
			try
			{
				using Process process = Process.GetProcessById(result);
				process.WaitForExit(15000);
			}
			catch (ArgumentException)
			{
			}
		}
		MainForm.JustUpdated = list.Contains("--updated");
		if (list.Contains("--selftest"))
		{
			return Test(list);
		}
		if (list.Contains("--shots"))
		{
			return Shots(list[list.IndexOf("--shots") + 1]);
		}
		bool flag = list.Contains("--tray") || list.Contains("--vr");
		bool createdNew;
		using (new Mutex(initiallyOwned: true, "Local\\MixMic", out createdNew))
		{
			if (!createdNew)
			{
				if (!flag)
				{
					try
					{
						using EventWaitHandle eventWaitHandle = EventWaitHandle.OpenExisting("Local\\MixMic.Show");
						eventWaitHandle.Set();
					}
					catch (WaitHandleCannotBeOpenedException)
					{
					}
				}
				return 0;
			}
			Settings.Migrate();
			Updater.Clean();
			Application.EnableVisualStyles();
			if (!flag && FromArchive() && MessageBox.Show(L.T("MixMic est lancé depuis l'archive zip, dans un dossier temporaire qui sera effacé.\n\nDécompressez d'abord le dossier MixMic dans un dossier que vous garderez (par exemple Documents), puis lancez MixMic.exe depuis ce dossier. Sinon, le démarrage avec Windows et les mises à jour ne fonctionneront pas.\n\nContinuer quand même ?", "MixMic is running from inside the zip file, in a temporary folder that will be deleted.\n\nFirst extract the MixMic folder to a folder you will keep (for example Documents), then run MixMic.exe from there. Otherwise, starting with Windows and updates won't work.\n\nContinue anyway?"), "MixMic", MessageBoxButtons.OKCancel, MessageBoxIcon.Exclamation) != DialogResult.OK)
			{
				return 0;
			}
			Application.Run(new MainForm(flag, list.Contains("--vr")));
		}
		return 0;
	}

	private static bool FromArchive()
	{
		string text = Path.GetDirectoryName(Application.ExecutablePath) + "\\";
		string[] array = new string[2]
		{
			Path.GetTempPath(),
			Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp") + "\\"
		};
		foreach (string value in array)
		{
			if (text.StartsWith(value, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	private static SourceInfo Src(string n, string t, bool p)
	{
		SourceInfo sourceInfo = new SourceInfo();
		sourceInfo.Name = n;
		sourceInfo.Title = t;
		sourceInfo.Playing = p;
		return sourceInfo;
	}

	private static LyricsSet ShotLyrics()
	{
		string[] array = new string[8] { "Lights are fading on the avenue", "We keep on running through the night", "", "Every echo calls your name", "Hold on, the city's waking up", "Neon skyline, take me home", "Neon skyline, don't let go", "We were young and we were gold" };
		LyricsSet lyricsSet = new LyricsSet();
		lyricsSet.State = 1;
		lyricsSet.Key = "shot";
		lyricsSet.Lines = new LyricLine[array.Length];
		for (int i = 0; i < array.Length; i++)
		{
			lyricsSet.Lines[i] = new LyricLine();
			lyricsSet.Lines[i].Time = 68 + i * 5;
			lyricsSet.Lines[i].Text = array[i];
		}
		return lyricsSet;
	}

	private static int Shots(string dir)
	{
		Engine engine = new Engine("Spotify", "Steam Streaming Microphone");
		MicInfo micInfo = new MicInfo();
		micInfo.Id = "shot";
		micInfo.Title = "Microphone";
		micInfo.Detail = L.T("Micro USB", "USB Microphone");
		engine.Mics = new MicInfo[1] { micInfo };
		string text = L.T("Haut-parleurs", "Speakers");
		engine.MicFound = (engine.SourceFound = (engine.Enabled = true));
		engine.Peak = 0.5f;
		engine.VoicePeak = 0.2f;
		if (engine.Mics.Length > 0)
		{
			engine.MicId = engine.Mics[0].Id;
			engine.Denoise = (engine.DenoiseActive = true);
			typeof(Engine).GetField("voiceKey", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(engine, engine.MicId);
		}
		Media media = new Media();
		NowPlaying nowPlaying = new NowPlaying();
		nowPlaying.Title = L.T("Titre du morceau", "Song title");
		nowPlaying.Artist = L.T("Artiste", "Artist");
		nowPlaying.CanSeek = (nowPlaying.Playing = true);
		nowPlaying.Duration = 214.0;
		nowPlaying.Position = 83.0;
		nowPlaying.At = DateTime.UtcNow;
		media.Now = nowPlaying;
		using (Bitmap bitmap = new Bitmap(300, 300))
		{
			using (Graphics graphics = Graphics.FromImage(bitmap))
			{
				using LinearGradientBrush brush = new LinearGradientBrush(new Rectangle(0, 0, 300, 300), Color.MediumVioletRed, Color.DarkSlateBlue, 45f);
				graphics.FillRectangle(brush, 0, 0, 300, 300);
			}
			media.Cover = Media.Rounded(bitmap);
		}
		Perf perf = new Perf();
		perf.Detailed = true;
		perf.Start();
		Thread.Sleep(3500);
		perf.GpuName = L.T("Carte graphique", "Graphics card");
		for (int i = 0; i < 60; i++)
		{
			perf.Cpu[i] = 30f + 14f * (float)Math.Sin((double)i * 0.4) + (float)(i % 7);
			perf.Gpu[i] = 55f + 22f * (float)Math.Sin((double)i * 0.23) + (float)(i % 5);
		}
		Panel panel = new Panel(engine, new Vr(), media, perf);
		panel.NoiseSuppression = true;
		panel.OutputName = text + " (Realtek(R) Audio)";
		panel.OutputBluetooth = false;
		panel.CableBuffer = 2048;
		engine.Cable = (engine.CablePresent = true);
		panel.RoundCorners = true;
		panel.SetScale(1.25f);
		engine.Eq.SetGains(Equalizer.Presets[1].Gains);
		engine.Eq.Enabled = true;
		engine.ListenEq.SetGains(Equalizer.Presets[2].Gains);
		engine.ListenEq.Enabled = true;
		engine.Listen = (engine.ListenActive = true);
		engine.ListenOpen = (engine.ListenDevice = "");
		engine.Outputs = new string[4]
		{
			text + " (Realtek(R) Audio)",
			L.T("Casque", "Headphones") + " (USB Headset)",
			text + " (Steam Streaming Speakers)",
			"Realtek Digital Output (Realtek(R) Audio)"
		};
		engine.Sources = new SourceInfo[3]
		{
			Src("Spotify", "Spotify", p: true),
			Src("chrome", "Google Chrome", p: true),
			Src("Discord", "Discord", p: false)
		};
		Settings.Lyrics = true;
		Settings.Wrist = 1;
		Lyrics lyrics = new Lyrics(media);
		lyrics.Current = ShotLyrics();
		panel.Lyrics = lyrics;
		Updater updater = new Updater();
		updater.State = 2;
		panel.Updater = updater;
		for (int j = 0; j <= 10; j++)
		{
			panel.Tab = j;
			do
			{
				panel.Update();
			}
			while (panel.Busy);
			panel.Image.Save(Path.Combine(dir, "ecran" + j + ".png"));
		}
		panel.Tab = 0;
		panel.AskStartup = true;
		do
		{
			panel.Update();
		}
		while (panel.Busy);
		panel.Image.Save(Path.Combine(dir, "demarrage.png"));
		panel.AskStartup = false;
		WristView wristView = new WristView(engine, media);
		wristView.Lyrics = lyrics;
		wristView.Render();
		wristView.Image.Save(Path.Combine(dir, "poignet.png"));
		Console.WriteLine("mesure de charge : {0:F2} ms, carte '{1}'", perf.SampleMs, perf.GpuName);
		perf.Dispose();
		panel.Tab = 4;
		panel.Update();
		Stopwatch stopwatch = Stopwatch.StartNew();
		for (int k = 0; k < 50; k++)
		{
			panel.Redraw();
			panel.Update();
		}
		Console.WriteLine("rendu complet={0:F1} ms", (double)stopwatch.ElapsedMilliseconds / 50.0);
		stopwatch = Stopwatch.StartNew();
		for (int l = 0; l < 100; l++)
		{
			engine.VoicePeak = ((l % 2 == 0) ? 0.5f : 0.05f);
			panel.Update();
		}
		Console.WriteLine("rendu d'un niveau={0:F2} ms", (double)stopwatch.ElapsedMilliseconds / 100.0);
		return 0;
	}

	private static int Test(List<string> a)
	{
		bool ok = false;
		Thread thread = new Thread(() =>
		{
			try
			{
				ok = SelfTest.Mix("Steam Streaming Microphone");
				Console.WriteLine("Mixage dans le micro : " + (ok ? "OK" : "ECHEC"));
				Console.WriteLine("OpenVR : " + Vr.CheckInterfaces());
				int num = a.IndexOf("--selftest") + 1;
				if (num < a.Count)
				{
					ok &= Chain(a[num], (num + 1 < a.Count) ? a[num + 1] : null);
				}
			}
			catch (Exception value)
			{
				ok = false;
				Console.WriteLine(value);
			}
		});
		thread.SetApartmentState(ApartmentState.MTA);
		thread.Start();
		thread.Join();
		if (!ok)
		{
			return 1;
		}
		return 0;
	}

	private static float[] Measure(string label)
	{
		List<float> list = SelfTest.RecordMic("Steam Streaming Microphone", 3000, out var _);
		list.RemoveRange(0, Math.Min(list.Count, 48000));
		list = list.GetRange(0, Math.Min(4800, list.Count));
		float[] array = new float[3]
		{
			(float)SelfTest.Level(list, 440.0),
			(float)SelfTest.Level(list, 1000.0),
			(float)SelfTest.Level(list, 2500.0)
		};
		Console.WriteLine("{0,-34} musique={1:F4} voix={2:F4} casque={3:F4}", label, array[0], array[1], array[2]);
		return array;
	}

	private static bool Chain(string music, string voice)
	{
		bool flag = true;
		MicInfo[] array = Engine.ListMics();
		foreach (MicInfo micInfo in array)
		{
			Console.WriteLine("micro : {0} / {1}", micInfo.Title, micInfo.Detail);
		}
		using (Engine engine = new Engine(music, "Steam Streaming Microphone"))
		{
			engine.Volume = 0.5f;
			engine.Enabled = true;
			engine.Duck = false;
			engine.Start();
			Thread.Sleep(2500);
			float[] array2 = Measure("musique 50 %, micro du casque");
			flag &= (double)array2[0] > 0.08 && (voice == null || (double)array2[2] > 0.01);
			if (voice != null)
			{
				int pid = AppProcess.RootPid(voice);
				engine.VoiceOverride = () => Wasapi.ProcessClient(pid);
				engine.MicId = "test";
				engine.Dirty = true;
				Thread.Sleep(2000);
				array2 = Measure("autre micro choisi");
				flag &= (double)array2[0] > 0.08 && (double)array2[1] > 0.15 && (double)array2[2] < 0.002;
				engine.Duck = true;
				engine.DuckAmount = 0.6f;
				Thread.Sleep(1500);
				array2 = Measure("baisse auto 60 %");
				flag &= (double)array2[0] > 0.03 && (double)array2[0] < 0.05;
				engine.VoiceMuted = true;
				engine.Dirty = true;
				Thread.Sleep(2500);
				array2 = Measure("voix coupee");
				flag &= (double)array2[1] < 0.002 && (double)array2[0] > 0.08;
				engine.VoiceMuted = false;
				engine.MicId = "";
				engine.Dirty = true;
				Thread.Sleep(2500);
				array2 = Measure("retour micro du casque");
				flag &= (double)array2[1] < 0.002 && (double)array2[2] > 0.01;
				engine.MicId = "test";
				engine.Dirty = true;
				Thread.Sleep(1500);
			}
			Console.WriteLine("erreur='{0}' underruns={1}", engine.Error, engine.Underruns);
		}
		Thread.Sleep(500);
		if (voice != null)
		{
			float[] array3 = Measure("apres fermeture (restauration)");
			flag &= (double)array3[0] < 0.002 && (double)array3[1] < 0.002 && (double)array3[2] > 0.01;
		}
		Console.WriteLine(flag ? "CHAINE OK" : "CHAINE ECHEC");
		return flag;
	}
}
