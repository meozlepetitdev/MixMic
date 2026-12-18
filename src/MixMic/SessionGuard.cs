using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace MixMic;

internal class SessionGuard
{
	private class Item
	{
		public string App;

		public string Device;

		public IAudioSessionControl2 Control;

		public ISimpleAudioVolume Vol;

		public IAudioMeterInformation Meter;
	}

	private class Saved
	{
		public float Volume;

		public int Mute;
	}

	private readonly List<Item> items = new List<Item>();

	private readonly Dictionary<string, Saved> originals = new Dictionary<string, Saved>();

	private readonly string file;

	private readonly bool temporary;

	private static Guid ctx = Guid.Empty;

	public float Ratio = 1f;

	public string Device = "";

	private string FilePath => Path.Combine(Settings.Dir, file);

	public bool Present
	{
		get
		{
			foreach (Item item in items)
			{
				try
				{
					item.Control.GetState(out var s);
					if (s == 1)
					{
						return true;
					}
				}
				catch (COMException)
				{
				}
			}
			return false;
		}
	}

	public SessionGuard(string fileName, bool temporary = false)
	{
		file = fileName;
		this.temporary = temporary;
		if (!File.Exists(FilePath))
		{
			return;
		}
		string[] array = File.ReadAllLines(FilePath);
		foreach (string text in array)
		{
			string[] array2 = text.Split('\t');
			if (array2.Length == 3 && float.TryParse(array2[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				Saved value = new Saved
				{
					Volume = result,
					Mute = ((array2[1] == "1") ? 1 : 0)
				};
				originals[array2[2]] = value;
			}
		}
	}

	// Restore saved sessions even when the previous source is no longer selected.
	public void RecoverPending(IList<IMMDevice> devices)
	{
		if (originals.Count == 0)
		{
			return;
		}
		foreach (IMMDevice device in devices)
		{
			if (device == null)
			{
				continue;
			}
			try
			{
				Guid iid = typeof(IAudioSessionManager2).GUID;
				device.Activate(ref iid, 23, IntPtr.Zero, out var obj);
				((IAudioSessionManager2)obj).GetSessionEnumerator(out var sessions);
				sessions.GetCount(out var count);
				for (int i = 0; i < count; i++)
				{
					sessions.GetSession(i, out var session);
					IAudioSessionControl2 control = (IAudioSessionControl2)session;
					control.GetSessionIdentifier(out var key);
					if (key != null && originals.TryGetValue(key, out var saved))
					{
						ISimpleAudioVolume volume = (ISimpleAudioVolume)session;
						volume.SetMasterVolume(saved.Volume, ref ctx);
						volume.SetMute(saved.Mute, ref ctx);
						originals.Remove(key);
					}
				}
			}
			catch (COMException)
			{
			}
		}
		Save();
	}

	private void Save()
	{
		if (originals.Count == 0)
		{
			File.Delete(FilePath);
			return;
		}
		Directory.CreateDirectory(Settings.Dir);
		List<string> list = new List<string>();
		foreach (KeyValuePair<string, Saved> original in originals)
		{
			list.Add(original.Value.Volume.ToString(CultureInfo.InvariantCulture) + "\t" + original.Value.Mute + "\t" + original.Key);
		}
		File.WriteAllLines(FilePath, list.ToArray());
	}

	public void Update(IList<IMMDevice> devices, Func<int, bool> match, float volume, bool mute)
	{
		int id = Process.GetCurrentProcess().Id;
		bool flag = !mute && volume > 0.995f;
		items.Clear();
		Ratio = 1f;
		Device = "";
		foreach (IMMDevice device2 in devices)
		{
			if (device2 == null)
			{
				continue;
			}
			Guid iid = typeof(IAudioSessionManager2).GUID;
			device2.Activate(ref iid, 23, IntPtr.Zero, out var obj);
			((IAudioSessionManager2)obj).GetSessionEnumerator(out var e);
			e.GetCount(out var n);
			string device = Wasapi.Name(device2);
			for (int i = 0; i < n; i++)
			{
				e.GetSession(i, out var s);
				Item item = new Item();
				item.Control = (IAudioSessionControl2)s;
				item.Device = device;
				item.Control.GetProcessId(out var pid);
				item.Control.GetState(out var s2);
				if (pid == 0 || pid == id || s2 == 2 || !match(pid))
				{
					continue;
				}
				item.Control.GetSessionIdentifier(out item.App);
				item.Vol = (ISimpleAudioVolume)s;
				item.Meter = (IAudioMeterInformation)s;
				items.Add(item);
				if (s2 == 1 && Device == "")
				{
					Device = device;
				}
				if (!flag)
				{
					item.Vol.GetMasterVolume(out var v);
					item.Vol.GetMute(out var m);
					bool flag2 = originals.TryGetValue(item.App, out var value);
					bool flag3 = temporary && v > volume + 0.005f;
					bool flag4 = temporary && flag2 && value.Volume <= volume + 0.005f;
					if (!flag2 || flag4 || (flag3 && Math.Abs(value.Volume - v) > 0.005f))
					{
						Saved saved = new Saved();
						saved.Volume = ((temporary && !flag3) ? Sibling(item.App, volume) : v);
						saved.Mute = m;
						originals[item.App] = saved;
						Save();
					}
					if (Math.Abs(v - volume) > 0.005f)
					{
						item.Vol.SetMasterVolume(volume, ref ctx);
					}
					if (m != 0 != mute)
					{
						item.Vol.SetMute(mute ? 1 : 0, ref ctx);
					}
					Saved saved2 = originals[item.App];
					if (s2 == 1 && Ratio == 1f && saved2.Volume > 0.001f)
					{
						Ratio = volume / saved2.Volume;
					}
				}
			}
		}
		if (flag)
		{
			Restore();
		}
	}

	private float Sibling(string app, float lowered)
	{
		int num = app.IndexOf('|');
		string value = ((num >= 0) ? app.Substring(num) : app);
		foreach (KeyValuePair<string, Saved> original in originals)
		{
			if (original.Key != app && original.Key.EndsWith(value, StringComparison.OrdinalIgnoreCase) && original.Value.Volume > lowered + 0.005f)
			{
				return original.Value.Volume;
			}
		}
		return 1f;
	}

	public float Peak()
	{
		float num = 0f;
		foreach (Item item in items)
		{
			try
			{
				item.Meter.GetPeakValue(out var p);
				if (p > num)
				{
					num = p;
				}
			}
			catch (COMException)
			{
			}
		}
		return num;
	}

	public void Restore()
	{
		if (originals.Count == 0)
		{
			return;
		}
		List<string> list = new List<string>();
		foreach (Item item in items)
		{
			try
			{
				item.Control.GetState(out var s);
				if (s != 2 && originals.TryGetValue(item.App, out var value))
				{
					item.Vol.SetMasterVolume(value.Volume, ref ctx);
					item.Vol.SetMute(value.Mute, ref ctx);
					list.Add(item.App);
				}
			}
			catch (COMException)
			{
			}
		}
		foreach (string item2 in list)
		{
			originals.Remove(item2);
		}
		if (list.Count > 0)
		{
			Save();
		}
		Ratio = 1f;
	}
}
