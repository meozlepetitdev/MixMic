using System;
using System.Collections.Generic;
using System.Text;

namespace MixMic;

internal enum BodySlot
{
	None, Head, LeftHand, RightHand, Chest, Waist, LeftShoulder, RightShoulder,
	LeftElbow, RightElbow, LeftKnee, RightKnee, LeftFoot, RightFoot
}

internal static class TrackerMap
{
	private static readonly Dictionary<string, BodySlot> overrides = new Dictionary<string, BodySlot>(StringComparer.Ordinal);

	public static BodySlot Parse(string role)
	{
		const string prefix = "TrackerRole_";
		if (role == null || !role.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return BodySlot.None;
		string name = role.Substring(prefix.Length);
		if (name.Equals("Hip", StringComparison.OrdinalIgnoreCase)) return BodySlot.Waist;
		return Enum.TryParse(name, true, out BodySlot slot) && slot >= BodySlot.Chest && slot <= BodySlot.RightFoot &&
			string.Equals(slot.ToString(), name, StringComparison.OrdinalIgnoreCase) ? slot : BodySlot.None;
	}

	public static BodySlot Resolve(VrDeviceStatus d) =>
		d.Tracker && !string.IsNullOrEmpty(d.Serial) && overrides.TryGetValue(d.Serial, out BodySlot role) ? role : d.Slot;

	public static void Set(string serial, BodySlot role)
	{
		if (string.IsNullOrEmpty(serial)) return;
		if (role == BodySlot.None) overrides.Remove(serial);
		else overrides[serial] = role;
	}

	public static string Serialize()
	{
		var entries = new List<string>();
		foreach (var pair in overrides)
			entries.Add(Convert.ToBase64String(Encoding.UTF8.GetBytes(pair.Key)) + ":" + pair.Value);
		return string.Join(",", entries);
	}

	public static void Load(string data)
	{
		overrides.Clear();
		foreach (string entry in data.Split(','))
		{
			int split = entry.IndexOf(':');
			if (split <= 0) continue;
			BodySlot slot = Parse("TrackerRole_" + entry.Substring(split + 1));
			if (slot == BodySlot.None) continue;
			try { Set(Encoding.UTF8.GetString(Convert.FromBase64String(entry.Substring(0, split))), slot); }
			catch (FormatException) { }
		}
	}
}
