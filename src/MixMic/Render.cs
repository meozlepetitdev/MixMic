using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace MixMic;

internal class Render : IDisposable
{
	private readonly Thread thread;

	private volatile bool stop;

	public volatile bool Failed;

	public volatile bool Starved;

	public string Error;

	public volatile int Period = 480;

	public volatile int Queue = 960;

	public double LatencyMs => (double)(Queue + Period) / 48.0 + 10.0;

	public Render(string device, Action<float[], int> fill)
		: this(device, fill, lowLatency: false)
	{
	}

	public Render(string device, Action<float[], int> fill, bool lowLatency)
	{
		Render render = this;
		ThreadStart start = () =>
		{
			render.Run(device, fill, lowLatency);
		};
		thread = new Thread(start);
		thread.IsBackground = true;
		thread.Priority = ThreadPriority.Highest;
		thread.SetApartmentState(ApartmentState.MTA);
		thread.Start();
	}

	private static IAudioClient Fast(IMMDevice d, ref WaveFormat f, out int period)
	{
		period = 0;
		Guid iid = typeof(IAudioClient3).GUID;
		d.Activate(ref iid, 23, IntPtr.Zero, out var obj);
		IAudioClient3 audioClient = (IAudioClient3)obj;
		IntPtr intPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WaveFormat)));
		try
		{
			Marshal.StructureToPtr(f, intPtr, fDeleteOld: false);
			audioClient.GetSharedModeEnginePeriod(intPtr, out var def, out var _, out var min, out var _);
			if (min >= def)
			{
				Marshal.ReleaseComObject(obj);
				return null;
			}
			audioClient.InitializeSharedAudioStream(262144, min, intPtr, IntPtr.Zero);
			period = min;
			return (IAudioClient)obj;
		}
		catch (Exception)
		{
			Marshal.ReleaseComObject(obj);
			period = 0;
			return null;
		}
		finally
		{
			Marshal.FreeHGlobal(intPtr);
		}
	}

	private void Run(string device, Action<float[], int> fill, bool lowLatency)
	{
		IAudioClient audioClient = null;
		IntPtr h = ProAudio.Enter();
		try
		{
			IMMDevice iMMDevice = Wasapi.Find(0, device);
			if (iMMDevice == null)
			{
				throw new Exception(L.F("Périphérique introuvable : {0}", "Device not found: {0}", device));
			}
			WaveFormat f = WaveFormat.Float48kStereo();
			int period = 0;
			if (lowLatency)
			{
				audioClient = Fast(iMMDevice, ref f, out period);
			}
			if (audioClient == null)
			{
				audioClient = Wasapi.Client(iMMDevice);
				audioClient.Initialize(0, -2013003776, 400000L, 0L, ref f, IntPtr.Zero);
				period = 480;
			}
			Period = period;
			Queue = ((period < 480) ? Math.Max(3 * period, 288) : 960);
			using AutoResetEvent autoResetEvent = new AutoResetEvent(initialState: false);
			audioClient.SetEventHandle(autoResetEvent.SafeWaitHandle.DangerousGetHandle());
			IAudioRenderClient audioRenderClient = Wasapi.Service<IAudioRenderClient>(audioClient);
			audioClient.GetBufferSize(out var frames);
			float[] array = new float[frames * 2];
			audioClient.Start();
			int num = 0;
			DateTime dateTime = DateTime.UtcNow.AddSeconds(5.0);
			bool flag = false;
			while (!stop)
			{
				autoResetEvent.WaitOne(100);
				audioClient.GetCurrentPadding(out var frames2);
				if (flag && frames2 == 0 && period < 480 && ++num > 15)
				{
					Starved = true;
					throw new Exception(L.T("Sortie faible latence instable", "Low-latency output unstable"));
				}
				if (DateTime.UtcNow > dateTime)
				{
					num = 0;
					dateTime = DateTime.UtcNow.AddSeconds(5.0);
				}
				int num2 = Math.Min(frames, Queue) - frames2;
				if (num2 > 0)
				{
					fill(array, num2 * 2);
					audioRenderClient.GetBuffer(num2, out var data);
					Marshal.Copy(array, 0, data, num2 * 2);
					audioRenderClient.ReleaseBuffer(num2, 0);
					flag = true;
				}
			}
			audioClient.Stop();
		}
		catch (Exception ex)
		{
			Error = ex.Message;
			Failed = true;
		}
		finally
		{
			if (audioClient != null)
			{
				Marshal.ReleaseComObject(audioClient);
			}
			ProAudio.Leave(h);
		}
	}

	public void Dispose()
	{
		stop = true;
		thread.Join(1000);
	}
}
