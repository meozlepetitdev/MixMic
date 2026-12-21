using System.Diagnostics;

namespace MixMic;

internal sealed class BatteryAlerts
{
	private readonly bool[] warned = new bool[64];
	private int threshold;
	private int pending;
	private long due;

	public void Reset()
	{
		System.Array.Clear(warned, 0, warned.Length);
		pending = 0;
		threshold = 0;
	}

	public void Observe(VrDeviceStatus[] devices, int limit, long now)
	{
		if (limit != threshold)
		{
			Reset();
			threshold = limit;
		}
		if (limit == 0) return;
		bool[] present = new bool[64];
		bool notify = false;
		foreach (var device in devices)
		{
			uint id = device.Index;
			if (id >= 64) continue;
			present[id] = true;
			if (device.Charging || device.Battery > limit + 2) warned[id] = false;
			if (device.Charging || device.Battery < 0 || device.Battery > limit || warned[id]) continue;
			notify = warned[id] = true;
		}
		for (int i = 0; i < warned.Length; i++)
			if (!present[i]) warned[i] = false;
		if (notify) Queue(now);
	}

	public void Queue(long now)
	{
		pending = 2;
		due = now;
	}

	public bool Pulse(long now, long lastFeedback)
	{
		if (pending == 0 || now < due || now - lastFeedback < Stopwatch.Frequency * .13) return false;
		if (now - due > Stopwatch.Frequency * 3) { pending = 0; return false; }
		pending--;
		due = now + Stopwatch.Frequency / 5;
		return true;
	}
}
