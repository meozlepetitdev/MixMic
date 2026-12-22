using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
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
		if (list.Contains("--apply-update"))
		{
			return UpdateInstaller.Run(args);
		}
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

	private static LyricsSet ShotLyrics(NowPlaying track)
	{
		string sample = L.T(
			"[01:11.00]Les fenêtres éteintes\n[01:17.00]On quitte le dernier train\n[01:23.00]<01:23.00>La ville <01:24.00>respire <01:25.00>sous nos pas\n[01:30.00]Et le vent ramène l’écho\n[01:35.00]Les lumières du quai",
			"[01:11.00]The windows go dark\n[01:17.00]We leave the last train\n[01:23.00]<01:23.00>The city <01:24.00>breathes <01:25.00>under our feet\n[01:30.00]And the wind brings back the echo\n[01:35.00]The lights on the platform");
		return new LyricsSet
		{
			Key = Lyrics.TrackKey(track),
			State = LyricsSet.Synced,
			Lines = LyricsSet.ParseLrc(sample)
		};
	}

	internal static int Shots(string dir)
	{
		Directory.CreateDirectory(dir);
		using (Bitmap mark = Panel.Icon(256, bar: false))
			mark.Save(Path.Combine(dir, "icone.png"));
		using var engine = new Engine("Spotify", "Steam Streaming Microphone");
		engine.Mics = new[] { new MicInfo { Id = "demo", Title = "Microphone", Detail = "USB" } };
		engine.MicFound = engine.SourceFound = engine.Enabled = true;
		engine.MicId = "demo";
		engine.Denoise = engine.DenoiseActive = true;
		engine.Peak = 0.5f;
		engine.VoicePeak = 0.2f;
		engine.Volume = 0.64f;
		engine.Duck = true;
		engine.DuckAmount = 0.35f;
		engine.Sources = new[] { Src("Spotify", "Spotify", true), Src("chrome", "Google Chrome", false) };
		engine.Eq.SetGains(Equalizer.Presets[1].Gains);
		engine.Eq.Enabled = true;

		using var media = new Media();
		media.Now = new NowPlaying
		{
			Title = L.T("Les lumières du quai", "The Lights on the Platform"),
			Artist = "Ciel Morse",
			AppId = "Spotify",
			CanSeek = true, CanPrevious = true, CanToggle = true, CanNext = true,
			Playing = true, Duration = 208, Position = 84.1, At = DateTime.UtcNow
		};
		Settings.Lyrics = true;
		Settings.Wrist = 1;
		using var lyrics = new Lyrics(media);
		lyrics.Current = ShotLyrics(media.Now);

		using var perf = new Perf();
		perf.GpuName = L.T("Carte graphique", "Graphics card");
		for (int i = 0; i < 60; i++)
		{
			perf.Cpu[i] = 30 + 14 * (float)Math.Sin(i * 0.4) + i % 7;
			perf.Gpu[i] = 55 + 22 * (float)Math.Sin(i * 0.23) + i % 5;
		}
		using var panel = new Panel(engine, new Vr(), media, perf)
		{
			Lyrics = lyrics,
			OutputName = L.T("Haut-parleurs", "Speakers") + " (Realtek Audio)"
		};
		using var wrist = new WristView(engine, media)
		{
			Lyrics = lyrics,
			Devices = new[]
			{
				new VrDeviceStatus(L.T("Casque", "Headset"), 84, isHeadset: true),
				new VrDeviceStatus(L.T("Manette gauche", "Left controller"), 68) { Slot = BodySlot.LeftHand },
				new VrDeviceStatus(L.T("Manette droite", "Right controller"), 72, charging: true) { Slot = BodySlot.RightHand },
				new VrDeviceStatus("Tracker 1", 39) { Tracker = true, Serial = "demo01", Slot = BodySlot.Waist },
				new VrDeviceStatus("Tracker 2", 81) { Tracker = true, Serial = "demo02", Slot = BodySlot.Chest },
				new VrDeviceStatus("Tracker 3", 14) { Tracker = true, Serial = "demo03", Slot = BodySlot.LeftFoot },
				new VrDeviceStatus("Tracker 4", 62) { Tracker = true, Serial = "demo04", Slot = BodySlot.RightFoot },
				new VrDeviceStatus("Tracker 5", 54) { Tracker = true, Serial = "demo05", Slot = BodySlot.LeftKnee },
				new VrDeviceStatus("Tracker 6", 47) { Tracker = true, Serial = "demo06", Slot = BodySlot.RightKnee },
				new VrDeviceStatus("Tracker 7", 76) { Tracker = true, Serial = "demo07", Slot = BodySlot.LeftElbow },
				new VrDeviceStatus("Tracker 8", 58) { Tracker = true, Serial = "demo08", Slot = BodySlot.RightElbow }
			}
		};
		var sampleTime = new DateTime(2026, 12, 15, 21, 38, 0);
		wrist.Render(sampleTime);
		wrist.Image.Save(Path.Combine(dir, "poignet.png"));
		wrist.PreviewScreen("words");
		wrist.Render(sampleTime);
		wrist.Image.Save(Path.Combine(dir, "poignet-paroles.png"));
		wrist.PreviewScreen("body");
		wrist.Render(sampleTime);
		wrist.Image.Save(Path.Combine(dir, "poignet-corps.png"));
		wrist.PreviewScreen("batteries");
		wrist.Render(sampleTime);
		wrist.Image.Save(Path.Combine(dir, "poignet-batteries.png"));
		wrist.Click("assign3");
		wrist.Render(sampleTime);
		wrist.Image.Save(Path.Combine(dir, "poignet-role.png"));
		foreach (string tab in new[] { "volume", "alerts", "chrono" })
		{
			wrist.PreviewScreen(tab);
			wrist.Render(sampleTime);
			wrist.Image.Save(Path.Combine(dir, "poignet-" + tab + ".png"));
		}
		wrist.PreviewScreen("adjust");
		wrist.Render(sampleTime);
		wrist.Image.Save(Path.Combine(dir, "poignet-recalage.png"));

		foreach (int tab in new[] { 0, 1, 2, 4, 5, 6, 7, 8, 9, 10 })
		{
			media.Now.At = DateTime.UtcNow;
			panel.Tab = tab;
			do
			{
				panel.Update();
			}
			while (panel.Busy);
			panel.Image.Save(Path.Combine(dir, "ecran" + tab + ".png"));
		}
		panel.PreviewAppearance(false);
		do { panel.Update(); } while (panel.Busy);
		panel.Image.Save(Path.Combine(dir, "apparence.png"));
		panel.PreviewWallpaper();
		do { panel.Update(); } while (panel.Busy);
		panel.Image.Save(Path.Combine(dir, "fond.png"));
		panel.PreviewAppearance(true);
		do { panel.Update(); } while (panel.Busy);
		panel.Image.Save(Path.Combine(dir, "montre-reglages.png"));
		panel.Pointer(new Point(1050,148),true);
		panel.Up();
		do { panel.Update(); } while (panel.Busy);
		panel.Image.Save(Path.Combine(dir, "calibrage.png"));
		panel.PreviewEffects();
		do { panel.Update(); } while (panel.Busy);
		panel.Pointer(new Point(540,148),true);
		panel.Up();
		do { panel.Update(); } while (panel.Busy);
		panel.Image.Save(Path.Combine(dir, "smart-island.png"));
		panel.Pointer(new Point(755,148),true);
		panel.Up();
		do { panel.Update(); } while (panel.Busy);
		panel.Image.Save(Path.Combine(dir, "sons.png"));
		panel.Pointer(new Point(58,148),true);
		panel.Up();
		do { panel.Update(); } while (panel.Busy);
		panel.Pointer(new Point(505,148),true);
		panel.Up();
		do { panel.Update(); } while (panel.Busy);
		panel.Image.Save(Path.Combine(dir, "preferences.png"));
		panel.Tab = 0;
		panel.AskStartup = true;
		do { panel.Update(); } while (panel.Busy);
		panel.Image.Save(Path.Combine(dir, "demarrage.png"));
		media.Now = null;
		engine.Enabled = false;
		wrist.PreviewScreen("player");
		wrist.Render(sampleTime);
		wrist.Image.Save(Path.Combine(dir, "poignet-repos.png"));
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
