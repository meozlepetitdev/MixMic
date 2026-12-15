using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace MixMic;

internal class Engine : IDisposable
{
	public const string DefaultDevice = "Steam Streaming Microphone";

	public const string CableSource = "@cable";

	public const string CableIn = "CABLE Input";

	public const string CableOut = "CABLE Output";

	private const float LowerLevel = 0.01f;

	public const double CaptureMs = 20.0;

	public const double OutputMs = 40.0;

	public readonly string Device;

	public volatile string SourceApp;

	public string CableInName = "CABLE Input";

	public string CableOutName = "CABLE Output";

	public volatile bool Enabled;

	public volatile bool VoiceMuted;

	public volatile bool Duck = true;

	public volatile bool Denoise;

	public volatile bool Cable;

	public volatile bool CablePresent;

	public volatile bool DenoiseActive;

	public volatile string DenoiseError = "";

	private volatile Denoiser denoiser;

	private volatile bool denoiseLoading;

	private volatile bool denoiseReset;

	private string target = "";

	private volatile string voiceKey = "";

	public volatile float Volume = 0.35f;

	public volatile float VoiceVolume = 1f;

	public volatile float DuckAmount = 0.6f;

	public volatile string MicId = "";

	public volatile MicInfo[] Mics = new MicInfo[0];

	public volatile SourceInfo[] Sources = new SourceInfo[0];

	public volatile string[] Outputs = new string[0];

	public volatile float Peak;

	public volatile float VoicePeak;

	public volatile float ListenPeak;

	public volatile bool SourceFound;

	public volatile bool MicFound;

	public volatile bool Ducking;

	public volatile bool Dirty;

	public readonly Equalizer Eq = new Equalizer();

	public readonly Equalizer ListenEq = new Equalizer();

	public volatile bool Listen;

	public volatile bool Preview;

	public volatile bool ListenActive;

	public volatile string ListenDevice = "";

	public volatile string ListenOpen = "";

	public volatile float ListenVolume = 1f;

	private readonly Limiter mixLimiter = new Limiter();

	private readonly Limiter listenLimiter = new Limiter();

	private readonly SessionGuard source = new SessionGuard("restore-source.txt", temporary: true);

	private HashSet<int> sourcePids = new HashSet<int>();

	private Render listen;

	private Ring listenRing = Ring.Music();

	private volatile float musicBoost = 1f;

	private float listenGain;

	private float[] eqTmp = new float[0];

	private string defaultOut = "";

	public volatile string Error = "";

	public Func<IAudioClient> VoiceOverride;

	private readonly Thread supervisor;

	private readonly ManualResetEvent stop = new ManualResetEvent(initialState: false);

	private Capture capture;

	private Capture voice;

	private Render render;

	private Ring ring = Ring.Music();

	private Ring voiceRing = Ring.Voice();

	private string capturedSource = "";

	private string voiceOpen;

	private DateTime voiceRetry;

	private readonly ManualResetEvent released = new ManualResetEvent(initialState: false);

	private volatile bool release;

	private readonly SessionGuard headset = new SessionGuard("restore.txt");

	private float[] voiceBuf = new float[0];

	private volatile float voiceBoost = 1f;

	private volatile float micLinear = 1f;

	private volatile float duckGain = 1f;

	private float gain;

	private float voiceGain;

	private volatile float rawVoice;

	private DateTime lastVoice;

	public readonly VoiceChanger Changer = new VoiceChanger();

	private volatile bool changerReset = true;

	public volatile bool AiVoiceOn;

	public volatile bool AiActive;

	public volatile string AiError = "";

	private volatile AiVoice ai;

	private volatile bool aiLoading;

	private volatile bool aiReset = true;

	private readonly object aiLock = new object();

	private DateTime aiRetry;

	public volatile bool MonitorVoice;

	public volatile bool MonitorActive;

	private Render monitor;

	private Ring monitorRing = Ring.Voice();

	private string monitorOpen = "";

	public volatile bool LowLatency = true;

	private volatile string fastBroken = "";

	private volatile bool reopen;

	private int sourcePid;

	private string measured = "";

	private float headsetGain = 1f;

	private string sourceKey = "";

	private static readonly HashSet<string> Hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"VRChat", "vrserver", "vrcompositor", "vrmonitor", "vrdashboard", "vrwebhelper", "vrstartup", "audiodg", "MixMic", "Idle",
		"System"
	};

	private static readonly Dictionary<string, string> titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public static readonly bool PerAppCapture = WindowsBuild() >= 20348;

	private readonly object denoiseLock = new object();

	private DateTime denoiseRetry;

	private Action<float[], int> voiceWrite;

	public string ServerProcess = "vrserver";

	private volatile int releasedPid;

	private volatile bool headsetPresent;

	public string ProcessName => SourceApp;

	public bool SourceIsCable => SourceApp == "@cable";

	public bool UseCable
	{
		get
		{
			if (Cable)
			{
				return CablePresent;
			}
			return false;
		}
	}

	public double DenoiseMs => denoiser?.AverageMs ?? 0.0;

	public bool ListenWanted
	{
		get
		{
			if (!Listen)
			{
				return Preview;
			}
			return true;
		}
	}

	public bool SourceConflict
	{
		get
		{
			if (SourceIsCable)
			{
				return UseCable;
			}
			return false;
		}
	}

	public float LimiterDb => mixLimiter.ReductionDb;

	public double VoiceDelayMs
	{
		get
		{
			if (!(voiceKey == ""))
			{
				return 20.0 + (DenoiseActive ? 21.333333333333332 : 0.0) + (AiActive ? 15.291666666666666 : 0.0) + ((Changer.Preset > 0) ? 23.0 : 0.0) + voiceRing.DelayMs + OutputLatencyMs;
			}
			return 0.0;
		}
	}

	public double AiMs => ai?.AverageMs ?? 0.0;

	public bool FastBroken
	{
		get
		{
			if (fastBroken != "")
			{
				return fastBroken == target;
			}
			return false;
		}
	}

	public double OutputPeriodMs
	{
		get
		{
			Render render = this.render;
			if (render != null)
			{
				return (double)render.Period / 48.0;
			}
			return 10.0;
		}
	}

	public double OutputLatencyMs => render?.LatencyMs ?? 40.0;

	public bool VoiceThroughApp => voiceKey != "";

	public int Underruns => ring.Underruns + voiceRing.Underruns;

	public bool HeadsetPresent => headsetPresent;

	public void ResetFast()
	{
		fastBroken = "";
		reopen = true;
		Dirty = true;
	}

	public Engine(string sourceApp, string device)
	{
		SourceApp = sourceApp;
		Device = device;
		supervisor = new Thread(Supervise);
		supervisor.IsBackground = true;
		supervisor.SetApartmentState(ApartmentState.MTA);
	}

	public void Start()
	{
		supervisor.Start();
	}

	private void Supervise()
	{
		int num = 0;
		do
		{
			try
			{
				bool dirty = Dirty;
				if (num % 10 == 0 || dirty)
				{
					Dirty = false;
					Step(dirty || num % 70 == 0);
				}
				num++;
				Levels();
			}
			catch (Exception ex)
			{
				Error = ex.Message;
			}
		}
		while (!stop.WaitOne(40));
		StopMic();
		StopListen();
		StopCapture();
		StopMonitor();
		headset.Restore();
		source.Restore();
		released.Set();
		if (denoiser != null)
		{
			denoiser.Dispose();
		}
		if (ai != null)
		{
			ai.Dispose();
		}
	}

	private void Levels()
	{
		float val;
		if (voiceKey == "")
		{
			val = (VoiceMuted ? 0f : (headset.Peak() * VoiceVolume / micLinear));
		}
		else
		{
			val = (VoiceMuted ? 0f : (rawVoice * VoiceVolume));
			rawVoice = 0f;
		}
		val = Math.Min(1f, val);
		VoicePeak = Math.Max(val, VoicePeak * 0.8f);
		if (val > 0.03f)
		{
			lastVoice = DateTime.UtcNow;
		}
		Ducking = Duck && (DateTime.UtcNow - lastVoice).TotalMilliseconds < 700.0;
		duckGain = (Ducking ? (1f - DuckAmount) : 1f);
	}

	private void Step(bool full)
	{
		string sourceApp = SourceApp;
		bool flag = sourceApp == "@cable";
		if (sourceApp != sourceKey)
		{
			source.Restore();
			full = true;
			sourceKey = sourceApp;
		}
		if (full)
		{
			sourcePids = (flag ? new HashSet<int>() : AppProcess.Pids(sourceApp));
			sourcePid = ((!flag) ? AppProcess.RootPid(sourceApp) : 0);
			CablePresent = Wasapi.Find(0, CableInName) != null && Wasapi.Find(1, CableOutName) != null;
			SourceFound = (flag ? CablePresent : (sourcePid != 0));
			Mics = ListMics();
			Sources = ListSources(sourceApp);
			Outputs = ListOutputs();
			defaultOut = Wasapi.DefaultOutput(out var _);
		}
		int pid = sourcePid;
		bool useCable = UseCable;
		string text = (useCable ? CableInName : Device);
		if (text != target)
		{
			StopMic();
			target = text;
		}
		if (full || !MicFound || text != measured)
		{
			measured = text;
			MicFound = (useCable ? ReadMicGain(CableInName, CableOutName, out var linear) : ReadMicGain(Device, Device, out linear));
			if (MicFound)
			{
				micLinear = linear;
			}
			headsetGain = (ReadMicGain(Device, Device, out var linear2) ? linear2 : 1f);
		}
		string mic = default;
		ref string reference = ref mic;
		string text2;
		if (MicId != "")
		{
			text2 = MicId;
		}
		else
		{
			text2 = (useCable ? "quest" : "");
		}
		reference = text2;
		voiceBoost = ((mic == "quest") ? (1f / headsetGain) : 1f);
		voiceKey = mic;
		LoadDenoiser(mic != "");
		LoadAi(mic != "");
		if (release && released.WaitOne(0) && ServerPid() != releasedPid)
		{
			release = false;
		}
		if (release)
		{
			headset.Restore();
			source.Restore();
			released.Set();
		}
		else
		{
			if (full && MicFound)
			{
				headset.Update(new IMMDevice[1] { Wasapi.Find(0, Device) }, (int p) => true, useCable ? 1f : VoiceVolume, !useCable && (VoiceMuted || mic != ""));
			}
			if (full || ListenWanted || source.Ratio < 0.999f)
			{
				HashSet<int> pids = sourcePids;
				source.Update(Wasapi.All(0), (int p) => pids.Contains(p), (ListenWanted && !flag && pid != 0) ? 0.01f : 1f, mute: false);
			}
		}
		UpdateListen(flag);
		headsetPresent = MicFound && headset.Present;
		string text3 = (SourceConflict ? L.T("L'entrée VB-Cable est déjà la sortie du micro : choisissez une autre source", "The VB-Cable input is already the mic output: choose another source") : null);
		bool flag2 = MicFound && (Enabled || mic != "");
		if (!flag2)
		{
			StopMic();
		}
		else
		{
			if (render != null && reopen)
			{
				reopen = false;
				render.Dispose();
				render = null;
			}
			if (render != null && render.Failed)
			{
				if (render.Starved)
				{
					fastBroken = target;
				}
				else
				{
					text3 = render.Error;
				}
				render.Dispose();
				render = null;
			}
			else if (render == null)
			{
				render = new Render(target, Fill, useCable && LowLatency && fastBroken != target);
			}
		}
		bool flag3 = ((Enabled && flag2) || ListenActive) && SourceFound && !SourceConflict;
		string text4 = (flag ? "@cable" : (sourceApp + "#" + pid));
		if (capture != null && (!flag3 || capture.Failed || text4 != capturedSource))
		{
			if (capture.Failed)
			{
				text3 = capture.Error;
			}
			StopCapture();
		}
		else if (capture == null && flag3 && !flag && !PerAppCapture)
		{
			text3 = L.T("Capter une appli demande Windows 11 : utilisez l'entrée VB-Cable", "Capturing an app needs Windows 11: use the VB-Cable input");
		}
		else if (capture == null && flag3)
		{
			capturedSource = text4;
			string cableOut = CableOutName;
			capture = (flag ? new Capture(() => Wasapi.Client(Wasapi.Find(1, cableOut)), loopback: false, OnMusic) : new Capture(() => Wasapi.ProcessClient(pid), loopback: true, OnMusic));
		}
		UpdateMonitor(flag2 && mic != "");
		if (voice != null && (mic != voiceOpen || voice.Failed || !flag2))
		{
			if (voice.Failed)
			{
				text3 = L.F("Micro indisponible : {0}", "Mic unavailable: {0}", voice.Error);
				voiceRetry = DateTime.UtcNow.AddSeconds(2.0);
			}
			voice.Dispose();
			voice = null;
			rawVoice = 0f;
			DenoiseActive = (AiActive = false);
		}
		if (voice == null && flag2 && mic != "" && DateTime.UtcNow >= voiceRetry)
		{
			voiceOpen = mic;
			Func<IAudioClient> func = VoiceOverride;
			bool loopback = func != null || mic == "quest";
			if (func == null)
			{
				func = () => (!(mic == "quest")) ? OpenMic(mic) : Wasapi.Client(Wasapi.Find(0, Device));
			}
			denoiseReset = (changerReset = (aiReset = true));
			voiceWrite = VoiceOut;
			voice = new Capture(func, loopback, OnVoice);
		}
		Error = text3 ?? "";
	}

	private static int WindowsBuild()
	{
		using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion");
		int result;
		return (registryKey != null && int.TryParse(registryKey.GetValue("CurrentBuildNumber") as string, out result)) ? result : 0;
	}

	private static SourceInfo[] ListSources(string current)
	{
		Dictionary<string, SourceInfo> dictionary = new Dictionary<string, SourceInfo>(StringComparer.OrdinalIgnoreCase);
		int id = Process.GetCurrentProcess().Id;
		foreach (IMMDevice item in Wasapi.All(0))
		{
			try
			{
				Guid iid = typeof(IAudioSessionManager2).GUID;
				item.Activate(ref iid, 23, IntPtr.Zero, out var obj);
				((IAudioSessionManager2)obj).GetSessionEnumerator(out var e);
				e.GetCount(out var n);
				for (int i = 0; i < n; i++)
				{
					e.GetSession(i, out var s);
					IAudioSessionControl2 audioSessionControl = (IAudioSessionControl2)s;
					audioSessionControl.GetProcessId(out var pid);
					audioSessionControl.GetState(out var s2);
					if (pid == 0 || pid == id || s2 == 2)
					{
						continue;
					}
					string processName;
					try
					{
						using Process process = Process.GetProcessById(pid);
						processName = process.ProcessName;
					}
					catch (ArgumentException)
					{
						continue;
					}
					if (!Hidden.Contains(processName))
					{
						if (!dictionary.TryGetValue(processName, out var value))
						{
							value = new SourceInfo();
							value.Name = processName;
							value.Title = Title(processName, pid);
							dictionary[processName] = value;
						}
						if (s2 == 1)
						{
							value.Playing = true;
						}
					}
				}
			}
			catch (COMException)
			{
			}
		}
		if (current != "@cable" && current != "" && !dictionary.ContainsKey(current))
		{
			SourceInfo sourceInfo = new SourceInfo();
			sourceInfo.Name = current;
			sourceInfo.Title = Title(current, 0);
			dictionary[current] = sourceInfo;
		}
		List<SourceInfo> list = new List<SourceInfo>(dictionary.Values);
		list.Sort((SourceInfo a, SourceInfo b) =>
		{
			if (a.Playing == b.Playing)
			{
				return string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase);
			}
			return (!a.Playing) ? 1 : (-1);
		});
		return list.ToArray();
	}

	public static string[] ListOutputsPublic()
	{
		return ListOutputs();
	}

	private static string[] ListOutputs()
	{
		List<string> list = new List<string>();
		foreach (IMMDevice item in Wasapi.All(0))
		{
			string text = Wasapi.Name(item);
			if (!text.Contains("Steam Streaming Microphone") && !text.Contains("CABLE In"))
			{
				list.Add(text);
			}
		}
		return list.ToArray();
	}

	private static string Title(string name, int pid)
	{
		if (titles.TryGetValue(name, out var value))
		{
			return value;
		}
		value = name;
		if (pid != 0)
		{
			try
			{
				using Process process = Process.GetProcessById(pid);
				string text = (process.MainModule.FileVersionInfo.FileDescription ?? "").Trim();
				if (text != "" && text.Length < 40)
				{
					value = text;
				}
			}
			catch (Exception)
			{
			}
		}
		if (pid != 0)
		{
			titles[name] = value;
		}
		return value;
	}

	private void UpdateListen(bool cableSrc)
	{
		string text;
		if (ListenDevice != "")
		{
			text = ListenDevice;
		}
		else
		{
			text = (cableSrc ? defaultOut : source.Device);
		}
		bool flag = !cableSrc && source.Ratio < 0.999f;
		bool flag2 = ListenWanted && SourceFound && !SourceConflict && text != "" && (cableSrc || flag);
		musicBoost = ((flag2 && flag) ? (1f / source.Ratio) : 1f);
		if (listen != null && (!flag2 || listen.Failed || text != ListenOpen))
		{
			StopListen();
		}
		if (flag2 && listen == null)
		{
			ListenOpen = text;
			listenRing = Ring.Music();
			listenGain = 0f;
			listen = new Render(text, FillListen);
		}
		ListenActive = flag2;
	}

	private void UpdateMonitor(bool voiceOn)
	{
		string text = defaultOut;
		bool flag = MonitorVoice && voiceOn && text != "";
		if (monitor != null && (!flag || monitor.Failed || text != monitorOpen))
		{
			StopMonitor();
		}
		if (flag && monitor == null)
		{
			monitorOpen = text;
			monitorRing = Ring.Voice();
			monitor = new Render(text, (float[] b, int n) =>
			{
				monitorRing.Read(b, n);
			});
		}
		MonitorActive = monitor != null;
	}

	private void StopMonitor()
	{
		if (monitor != null)
		{
			monitor.Dispose();
			monitor = null;
		}
		MonitorActive = false;
		monitorOpen = "";
	}

	private void StopListen()
	{
		if (listen != null)
		{
			listen.Dispose();
			listen = null;
		}
		ListenActive = false;
		ListenOpen = "";
		ListenPeak = 0f;
	}

	private void StopCapture()
	{
		if (capture != null)
		{
			capture.Dispose();
			capture = null;
		}
		Peak = 0f;
		capturedSource = "";
	}

	private void OnMusic(float[] b, int n)
	{
		float num = musicBoost;
		if (num != 1f)
		{
			for (int i = 0; i < n; i++)
			{
				b[i] *= num;
			}
		}
		bool listenActive = ListenActive;
		bool preview = Preview;
		if (listenActive && !preview)
		{
			if (eqTmp.Length < n)
			{
				eqTmp = new float[n];
			}
			Array.Copy(b, eqTmp, n);
			ListenEq.Process(eqTmp, n);
			listenRing.Write(eqTmp, n);
		}
		Eq.Process(b, n);
		ring.Write(b, n);
		if (listenActive && preview)
		{
			listenRing.Write(b, n);
		}
	}

	private void FillListen(float[] b, int n)
	{
		listenRing.Read(b, n);
		float listenVolume = ListenVolume;
		float num = 0f;
		for (int i = 0; i < n; i++)
		{
			if ((i & 1) == 0)
			{
				listenGain += (listenVolume - listenGain) * 0.002f;
			}
			b[i] *= listenGain;
			float num2 = Math.Abs(b[i]);
			if (num2 > num)
			{
				num = num2;
			}
		}
		listenLimiter.Process(b, n);
		ListenPeak = Math.Max(num, ListenPeak * 0.9f);
	}

	private void Suspend(Exception e)
	{
		denoiseRetry = DateTime.UtcNow.AddSeconds(10.0);
		DenoiseError = e.Message;
	}

	private void LoadDenoiser(bool needed)
	{
		if (!Denoise)
		{
			DenoiseError = "";
			DenoiseActive = false;
		}
		if (DenoiseError != "" && DateTime.UtcNow > denoiseRetry)
		{
			DenoiseError = "";
			denoiseReset = true;
		}
		if ((!Denoise || !needed) && this.denoiser != null && !denoiseLoading)
		{
			Denoiser denoiser = this.denoiser;
			this.denoiser = null;
			lock (denoiseLock)
			{
				denoiser.Dispose();
			}
		}
		if (!Denoise || !needed || this.denoiser != null || denoiseLoading || DenoiseError != "")
		{
			return;
		}
		denoiseLoading = true;
		ThreadPool.QueueUserWorkItem((object param0) =>
		{
			try
			{
				this.denoiser = new Denoiser(Denoiser.ModelPath);
			}
			catch (Exception e)
			{
				Suspend(e);
			}
			denoiseLoading = false;
		});
	}

	private void OnVoice(float[] b, int n)
	{
		float num = voiceBoost;
		if (num != 1f)
		{
			for (int i = 0; i < n; i++)
			{
				b[i] *= num;
			}
		}
		if (Denoise && DenoiseError == "" && this.denoiser != null)
		{
			lock (denoiseLock)
			{
				Denoiser denoiser = this.denoiser;
				if (denoiser != null)
				{
					try
					{
						if (denoiseReset || !DenoiseActive)
						{
							denoiser.Reset();
							denoiseReset = false;
						}
						DenoiseActive = true;
						denoiser.Process(b, n, voiceWrite);
						return;
					}
					catch (Exception e)
					{
						Suspend(e);
					}
				}
			}
		}
		DenoiseActive = false;
		VoiceOut(b, n);
	}

	private void LoadAi(bool needed)
	{
		if (!AiVoiceOn)
		{
			AiError = "";
			AiActive = false;
		}
		if (AiError != "" && DateTime.UtcNow > aiRetry)
		{
			AiError = "";
			aiReset = true;
		}
		if ((!AiVoiceOn || !needed) && ai != null && !aiLoading)
		{
			AiVoice aiVoice = ai;
			ai = null;
			lock (aiLock)
			{
				aiVoice.Dispose();
			}
		}
		if (!AiVoiceOn || !needed || ai != null || aiLoading || AiError != "" || !AiVoice.Available)
		{
			return;
		}
		aiLoading = true;
		ThreadPool.QueueUserWorkItem((object param0) =>
		{
			try
			{
				ai = new AiVoice(AiVoice.ModelPath, 1);
				aiReset = true;
			}
			catch (Exception ex)
			{
				aiRetry = DateTime.UtcNow.AddSeconds(10.0);
				AiError = ex.Message;
			}
			aiLoading = false;
		});
	}

	private void VoiceOut(float[] b, int n)
	{
		bool aiActive = false;
		if (AiVoiceOn && AiError == "" && ai != null)
		{
			lock (aiLock)
			{
				AiVoice aiVoice = ai;
				if (aiVoice != null)
				{
					try
					{
						if (aiReset)
						{
							aiVoice.Reset();
							aiReset = false;
						}
						aiVoice.Process(b, n);
						aiActive = true;
					}
					catch (Exception ex)
					{
						aiRetry = DateTime.UtcNow.AddSeconds(10.0);
						AiError = ex.Message;
						aiReset = true;
					}
				}
			}
		}
		else
		{
			aiReset = true;
		}
		AiActive = aiActive;
		if (Changer.Preset > 0)
		{
			if (changerReset)
			{
				Changer.Reset();
				changerReset = false;
			}
			Changer.Process(b, n);
		}
		else
		{
			changerReset = true;
		}
		voiceRing.Write(b, n);
		if (MonitorActive)
		{
			monitorRing.Write(b, n);
		}
	}

	public static IAudioClient OpenMic(string id)
	{
		IMMDeviceEnumerator2 iMMDeviceEnumerator = (IMMDeviceEnumerator2)new MMDeviceEnumeratorCom();
		iMMDeviceEnumerator.GetDevice(id, out var device);
		return Wasapi.Client(device);
	}

	public static MicInfo[] ListMics()
	{
		List<MicInfo> list = new List<MicInfo>();
		IMMDeviceEnumerator iMMDeviceEnumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
		iMMDeviceEnumerator.EnumAudioEndpoints(1, 1, out var devices);
		devices.GetCount(out var count);
		for (int i = 0; i < count; i++)
		{
			devices.Item(i, out var device);
			string text = Wasapi.Name(device);
			if (!text.Contains("Steam Streaming") && !text.StartsWith("CABLE Output") && !text.StartsWith("Mixage stéréo") && !text.StartsWith("Stereo Mix"))
			{
				MicInfo micInfo = new MicInfo();
				device.GetId(out micInfo.Id);
				int num = text.IndexOf(" (");
				micInfo.Title = ((num > 0) ? text.Substring(0, num) : text);
				micInfo.Detail = ((num > 0) ? text.Substring(num + 2).TrimEnd(')') : "");
				list.Add(micInfo);
			}
		}
		return list.ToArray();
	}

	private static bool ReadMicGain(string output, string input, out float linear)
	{
		linear = 1f;
		IMMDevice iMMDevice = Wasapi.Find(1, input);
		if (iMMDevice == null || Wasapi.Find(0, output) == null)
		{
			return false;
		}
		Guid iid = typeof(IAudioEndpointVolume).GUID;
		iMMDevice.Activate(ref iid, 23, IntPtr.Zero, out var obj);
		((IAudioEndpointVolume)obj).GetMasterVolumeLevel(out var db);
		linear = (float)Math.Pow(10.0, (double)(0f - Math.Max(0f, db)) / 20.0);
		return true;
	}

	private void Fill(float[] b, int n)
	{
		if (voiceBuf.Length < n)
		{
			voiceBuf = new float[n];
		}
		ring.Read(b, n);
		voiceRing.Read(voiceBuf, n);
		float num = (Enabled ? (Volume * duckGain * micLinear) : 0f);
		float num2 = ((VoiceMuted || voiceKey == "") ? 0f : (VoiceVolume * micLinear));
		float num3 = 0f;
		float num4 = 0f;
		for (int i = 0; i < n; i++)
		{
			float num5 = Math.Abs(b[i]);
			float num6 = Math.Abs(voiceBuf[i]);
			if (num5 > num3)
			{
				num3 = num5;
			}
			if (num6 > num4)
			{
				num4 = num6;
			}
			if ((i & 1) == 0)
			{
				gain += (num - gain) * 0.0005f;
				voiceGain += (num2 - voiceGain) * 0.002f;
			}
			b[i] = b[i] * gain + voiceBuf[i] * voiceGain;
		}
		mixLimiter.Process(b, n);
		Peak = Math.Max(num3, Peak * 0.9f);
		rawVoice = Math.Max(num4, rawVoice);
	}

	private void StopMic()
	{
		if (voice != null)
		{
			voice.Dispose();
			voice = null;
			DenoiseActive = (AiActive = false);
		}
		if (render != null)
		{
			render.Dispose();
			render = null;
			ring = Ring.Music();
			voiceRing = Ring.Voice();
			gain = (voiceGain = 0f);
			rawVoice = 0f;
		}
	}

	public void ReleaseHeadset()
	{
		releasedPid = ServerPid();
		released.Reset();
		release = true;
		Dirty = true;
		released.WaitOne(1500);
	}

	private int ServerPid()
	{
		int result = 0;
		Process[] processesByName = Process.GetProcessesByName(ServerProcess);
		foreach (Process process in processesByName)
		{
			result = process.Id;
			process.Dispose();
		}
		return result;
	}

	public void Dispose()
	{
		stop.Set();
		supervisor.Join(4000);
	}
}
