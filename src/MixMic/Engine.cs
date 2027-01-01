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

	public volatile bool VoiceChange;
	public volatile int VoicePitch = -15;
	public volatile int VoiceTone = -3;
	public bool CanChangeVoice => MicId != "" || UseCable;
	public bool VoiceEffectRequested => VoiceChange && (VoicePitch != 0 || VoiceTone != 0);
	public volatile bool VoiceEffectActive;
	public int VoiceDelayExtra => VoiceEffectActive && VoicePitch != 0 ? VoiceChanger.DelayMs : 0;
	private bool lastPitched;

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

	public readonly SpotifyVolume Spotify = new();

	public volatile float VoiceVolume = 1f;

	public volatile float DuckAmount = 0.6f;
	public volatile float DuckSensitivity = .5f, DuckRecovery = .5f, GainStrength = .75f;
	public volatile bool SmartGain;
	internal volatile bool VoiceLevel, VoiceClean, SmartGate, RememberMics;
	internal readonly MicProfiles Profiles=new MicProfiles();
	internal readonly VoiceDynamics VoiceDsp=new VoiceDynamics();
	private readonly SmartMix dynamics = new SmartMix();
	private Ring activeMusic, activeVoice;
	private volatile float directPeak;
	public float SmartGainDb => dynamics.GainDb;
	public float DuckReduction => dynamics.Reduction;

	public volatile string MicId = "";

	public volatile MicInfo[] Mics = new MicInfo[0];

	public volatile SourceInfo[] Sources = new SourceInfo[0];

	public volatile float Peak;
	internal readonly WatchAudio WatchAudio = new WatchAudio();
	internal float BeatPulse => SourceFound && !SourceConflict ? WatchAudio.ReadBeat() : 0;

	public volatile float VoicePeak;

	public volatile bool SourceFound;

	public volatile bool MicFound;

	public volatile bool Ducking;

	public volatile bool Dirty;

	public readonly Equalizer Eq = new Equalizer();

	private readonly Limiter mixLimiter = new Limiter();

	private readonly SessionGuard sourceRecovery = new SessionGuard("restore-source.txt", temporary: true);

	public volatile string Error = "";

	public Func<IAudioClient> VoiceOverride;

	private readonly Thread supervisor;

	private readonly ManualResetEvent stop = new ManualResetEvent(initialState: false);

	private Capture capture;

	private Capture voice;

	private Render render;

	private volatile Ring ring = Ring.Music();

	private volatile Ring voiceRing = Ring.Voice();

	private string capturedSource = "";

	private string voiceOpen;

	private DateTime voiceRetry;

	private readonly ManualResetEvent released = new ManualResetEvent(initialState: false);

	private volatile bool release;

	private readonly SessionGuard headset = new SessionGuard("restore.txt");

	private float[] voiceBuf = new float[0];

	private volatile float voiceBoost = 1f;

	private volatile float micLinear = 1f;

	private float gain;

	private float voiceGain;

	private volatile float rawVoice;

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

	private readonly VoiceChanger changer = new VoiceChanger();
	private float previousLeft, previousRight, fromLeft, fromRight;
	private int switchFade;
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
				return 20.0 + (DenoiseActive ? Denoiser.DelayMs : 0.0) +
					VoiceDelayExtra + voiceRing.DelayMs + OutputLatencyMs;
			}
			return 0.0;
		}
	}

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
		try
		{
			IList<IMMDevice> devices = Wasapi.All(0);
			sourceRecovery.RecoverPending(devices);
			headset.RecoverPending(devices);
		}
		catch (Exception ex)
		{
			Error = ex.Message;
		}
		int num = 0;
		do
		{
			try
			{
				bool dirty = Dirty;
				Spotify.Sync(num % 10 == 0);
				if (num % 10 == 0 || dirty)
				{
					Dirty = false;
					Step(dirty || num % 70 == 0);
				}
				Levels();
			}
			catch (Exception ex)
			{
				Error = ex.Message;
			}
			// An unavailable endpoint must not spin the full discovery pass at 25 Hz.
			num = (num + 1) % 70;
		}
		while (!stop.WaitOne(40));
		StopMic();
		StopCapture();
		headset.Restore();
		released.Set();
		if (denoiser != null)
		{
			denoiser.Dispose();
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
		directPeak = voiceKey == "" ? val : 0;
	}

	private void Step(bool full)
	{
		string sourceApp = SourceApp;
		bool flag = sourceApp == "@cable";
		if (sourceApp != sourceKey)
		{
			full = true;
			sourceKey = sourceApp;
		}
		if (full)
		{
			sourcePid = ((!flag) ? AppProcess.RootPid(sourceApp) : 0);
			CablePresent = Wasapi.Find(0, CableInName) != null && Wasapi.Find(1, CableOutName) != null;
			SourceFound = (flag ? CablePresent : (sourcePid != 0));
			Mics = ListMics();
			Sources = ListSources(sourceApp);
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
		if (release && released.WaitOne(0) && ServerPid() != releasedPid)
		{
			release = false;
		}
		if (release)
		{
			headset.Restore();
			released.Set();
		}
		else
		{
			if (full && MicFound)
			{
				headset.Update(new IMMDevice[1] { Wasapi.Find(0, Device) }, (int p) => true, useCable ? 1f : VoiceVolume, !useCable && (VoiceMuted || mic != ""));
			}
		}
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
				// Do not replay buffered speech/music on a newly connected endpoint.
				StopCapture();
				StopMic();
				Error = text3 ?? "";
				return;
			}
			else if (render == null)
			{
				render = new Render(target, Fill, useCable && LowLatency && fastBroken != target);
			}
		}
		// The watch can meter an application without routing it to the microphone.
		// Do not open a cable input just for metering.
		bool meterOnly = !flag && PerAppCapture && WatchAudio.Requested;
		bool flag3 = ((Enabled && flag2) || meterOnly) && SourceFound && !SourceConflict;
		string text4 = (flag ? "@cable" : (sourceApp + "#" + pid));
		if (capture != null && (!flag3 || capture.Failed || text4 != capturedSource))
		{
			if (capture.Failed)
			{
				text3 = capture.Error;
			}
			StopCapture();
			ring = Ring.Music();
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
		if (voice != null && (mic != voiceOpen || voice.Failed || !flag2))
		{
			if (voice.Failed)
			{
				text3 = L.F("Micro indisponible : {0}", "Mic unavailable: {0}", voice.Error);
				voiceRetry = DateTime.UtcNow.AddSeconds(2.0);
			}
			voice.Dispose();
			voice = null;
			voiceRing = Ring.Voice();
			VoiceEffectActive = false;
			rawVoice = 0f;
			DenoiseActive = false;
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
			denoiseReset = true;
			ResetVoiceEffect();
			voiceWrite = WriteVoice;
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

	private SourceInfo[] ListSources(string current)
	{
		Dictionary<string, SourceInfo> dictionary = new Dictionary<string, SourceInfo>(StringComparer.OrdinalIgnoreCase);
		int id = Process.GetCurrentProcess().Id;
		var outputs = Wasapi.All(0);
		Spotify.BeginScan();
		foreach (IMMDevice item in outputs)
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
					int result = audioSessionControl.GetProcessId(out var pid);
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
					catch (System.ComponentModel.Win32Exception)
					{
						continue;
					}
					// Shared sessions may also carry sound from other processes.
					if (result == 0) Spotify.Consider(processName, s2, s);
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
			catch (Exception ex) when (ex is COMException || ex is UnauthorizedAccessException)
			{
			}
		}
		Spotify.Sync(true);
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

	private void StopCapture()
	{
		if (capture != null)
		{
			capture.Dispose();
			capture = null;
		}
		Peak = 0f;
		WatchAudio.ResetBeat();
		capturedSource = "";
	}

	private void OnMusic(float[] b, int n)
	{
		WatchAudio.Push(b, n);
		if (!Enabled || !MicFound) return;
		Eq.Process(b, n);
		ring.Write(b, n);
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

	private void ResetVoiceEffect()
	{
		changer.Reset();
		VoiceEffectActive = false;
		previousLeft = previousRight = fromLeft = fromRight = 0;
		switchFade = 0;
	}

	internal void OnVoice(float[] b, int n)
	{
		if (VoiceMuted)
		{
			// Do not queue microphone samples captured while muted for later replay.
			Array.Clear(b, 0, n);
			denoiseReset = true;
			DenoiseActive = false;
			ResetVoiceEffect();
			voiceRing.Write(b, n);
			return;
		}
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
		WriteVoice(b, n);
	}

	// Both raw and FastEnhancer output pass here. Music is mixed downstream.
	private void WriteVoice(float[] b, int n)
	{
		if (n < 2) return;
		int pitch = VoicePitch, tone = VoiceTone;
		bool enabled = VoiceChange && (pitch != 0 || tone != 0);
		if (VoiceMuted)
		{
			// A mute can also arrive during a denoiser callback.
			Array.Clear(b, 0, n);
			denoiseReset = true;
			ResetVoiceEffect();
		}
		else
		{
			const int fadeFrames = 96;
			if (enabled != VoiceEffectActive || (enabled && lastPitched != (pitch != 0)))
			{
				lastPitched = pitch != 0;
				fromLeft = previousLeft;
				fromRight = previousRight;
				switchFade = fadeFrames;
				VoiceEffectActive = enabled;
				if (!enabled) changer.Reset();
			}
			if (enabled) changer.Process(b, n, pitch, tone);
			// Bridge the discontinuity when switching between direct and delayed
			// samples. This ramp is skipped on mute and never extends a packet.
			for (int i = 0; switchFade > 0 && i < n; i += 2)
			{
				float u = switchFade-- / (float)fadeFrames;
				u *= u * (3 - 2 * u);
				b[i] += (fromLeft - b[i]) * u;
				b[i+1] += (fromRight - b[i+1]) * u;
			}
			previousLeft = b[n-2];
			previousRight = b[n-1];
		}
		voiceRing.Write(b, n);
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
		var music = ring;
		var speech = voiceRing;
		if (activeMusic != music || activeVoice != speech)
		{
			if(activeVoice!=speech)VoiceDsp.Reset();
			dynamics.Reset();
			activeMusic = music;
			activeVoice = speech;
		}
		music.Read(b, n);
		speech.Read(voiceBuf, n);
		bool enabled = Enabled, direct = voiceKey == "", mute = VoiceMuted || VoiceVolume<=0;
		dynamics.Process(b,voiceBuf,n,enabled && Duck && !mute,direct,directPeak,DuckAmount,
			DuckSensitivity,DuckRecovery,enabled && SmartGain,GainStrength);
		Ducking = dynamics.Speaking;
		if(mute || direct)VoiceDsp.Reset();
		else VoiceDsp.Process(voiceBuf,n,VoiceLevel,VoiceClean,SmartGate);
		float num = enabled ? Volume * micLinear : 0f;
		float num2 = mute || direct ? 0f : VoiceVolume * micLinear;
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
			VoiceEffectActive = false;
			DenoiseActive = false;
		}
		if (render != null)
		{
			render.Dispose();
			render = null;
			ring = Ring.Music();
			voiceRing = Ring.Voice();
			activeMusic = activeVoice = null;
			VoiceDsp.Reset();
			dynamics.Reset();
			Ducking = false;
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
		if (supervisor.IsAlive)
		{
			supervisor.Join(4000);
		}
	}
}
