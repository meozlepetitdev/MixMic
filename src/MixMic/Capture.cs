using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace MixMic;

internal class Capture : IDisposable
{
	private readonly Thread thread;

	private volatile bool stop;

	public volatile bool Failed;

	public string Error;

	public Capture(Func<IAudioClient> open, bool loopback, Action<float[], int> onData)
	{
		Capture capture = this;
		ThreadStart start = () =>
		{
			capture.Run(open, loopback, onData);
		};
		thread = new Thread(start);
		thread.IsBackground = true;
		thread.Priority = ThreadPriority.Highest;
		thread.SetApartmentState(ApartmentState.MTA);
		thread.Start();
	}

	private void Run(Func<IAudioClient> open, bool loopback, Action<float[], int> onData)
	{
		IAudioClient audioClient = null;
		IntPtr h = ProAudio.Enter();
		try
		{
			audioClient = open();
			WaveFormat fmt = WaveFormat.Float48kStereo();
			int flags = -2013003776 | (loopback ? 131072 : 0);
			audioClient.Initialize(0, flags, 400000L, 0L, ref fmt, IntPtr.Zero);
			using AutoResetEvent autoResetEvent = new AutoResetEvent(initialState: false);
			audioClient.SetEventHandle(autoResetEvent.SafeWaitHandle.DangerousGetHandle());
			IAudioCaptureClient audioCaptureClient = Wasapi.Service<IAudioCaptureClient>(audioClient);
			float[] array = new float[9600];
			audioClient.Start();
			while (!stop)
			{
				autoResetEvent.WaitOne(100);
				audioCaptureClient.GetNextPacketSize(out var frames);
				while (frames > 0)
				{
					int buffer = audioCaptureClient.GetBuffer(out var data, out var frames2, out var flags2, out var _, out var _);
					Marshal.ThrowExceptionForHR(buffer);
					if (array.Length < frames2 * 2)
					{
						array = new float[frames2 * 2];
					}
					if ((flags2 & 2) != 0)
					{
						Array.Clear(array, 0, frames2 * 2);
					}
					else
					{
						Marshal.Copy(data, array, 0, frames2 * 2);
					}
					audioCaptureClient.ReleaseBuffer(frames2);
					onData(array, frames2 * 2);
					audioCaptureClient.GetNextPacketSize(out frames);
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
