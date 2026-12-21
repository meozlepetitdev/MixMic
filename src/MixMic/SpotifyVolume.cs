using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace MixMic;

// Only the engine supervisor touches Windows audio sessions. Desktop and wrist
// share an optimistic slider value and coalesce drag events between ticks.
internal sealed class SpotifyVolume
{
	private readonly List<ISimpleAudioVolume> sessions = new();
	private Guid context = Guid.NewGuid();
	private bool active;
	private float pending = -1;
	private volatile float measured = -1;
	public volatile bool Muted;

	public float Gain
	{
		get
		{
			float requested = Volatile.Read(ref pending);
			return requested >= 0 ? requested : measured;
		}
	}

	public int Percent
	{
		get
		{
			float gain = Gain;
			return gain < 0 ? -1 : MusicLevel.Percent(gain);
		}
	}

	public void Request(float position)
	{
		if (float.IsNaN(position)) return;
		RequestGain(MusicLevel.Gain(MusicLevel.Snap(position)));
	}

	// Cancellation restores the exact session gain, even between slider steps.
	public void RequestGain(float level)
	{
		if (measured < 0 || float.IsNaN(level)) return;
		Interlocked.Exchange(ref pending, Math.Min(1f, Math.Max(0f, level)));
	}

	public void BeginScan()
	{
		sessions.Clear();
		active = false;
	}

	// Prefer playing streams over stale sessions on a previous audio output.
	public void Consider(string processName, int state, object session)
	{
		if (!string.Equals(processName, "Spotify", StringComparison.OrdinalIgnoreCase) ||
			(state != 1 && (active || state != 0)) || session is not ISimpleAudioVolume volume) return;
		if (state == 1 && !active)
		{
			sessions.Clear();
			active = true;
		}
		sessions.Add(volume);
	}

	public void Sync(bool poll)
	{
		float requested = Volatile.Read(ref pending);
		if (requested < 0 && !poll) return;
		float current = -1;
		bool muted = false;
		for (int i = sessions.Count - 1; i >= 0; i--)
		{
			var session = sessions[i];
			try
			{
				if (session is IAudioSessionControl2 control)
				{
					control.GetState(out int state);
					if (state == 2) { sessions.RemoveAt(i); continue; }
				}
				if (requested >= 0) session.SetMasterVolume(requested, ref context);
				session.GetMasterVolume(out float level);
				session.GetMute(out int mute);
				current = level;
				muted = mute != 0;
			}
			catch (Exception ex) when (ex is COMException || ex is UnauthorizedAccessException)
			{
				// Spotify closed or the output was unplugged. Rediscover next scan.
				sessions.RemoveAt(i);
			}
		}
		Muted = muted;
		measured = current;
		// Keep the preview visible until readback, without dropping a newer drag.
		if (requested >= 0) Interlocked.CompareExchange(ref pending, -1, requested);
	}
}
