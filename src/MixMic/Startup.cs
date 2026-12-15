using System.Reflection;
using Microsoft.Win32;

namespace MixMic;

internal static class Startup
{
	private const string Key = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

	private const string Name = "MixMic";

	private static string Command => "\"" + Assembly.GetExecutingAssembly().Location + "\" --tray";

	public static bool Enabled
	{
		get
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run");
			return registryKey != null && registryKey.GetValue("MixMic") != null;
		}
	}

	public static void Set(bool on)
	{
		using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run");
		if (on)
		{
			registryKey.SetValue("MixMic", Command);
		}
		else if (registryKey.GetValue("MixMic") != null)
		{
			registryKey.DeleteValue("MixMic");
		}
	}

	public static void Refresh()
	{
		if (!Enabled)
		{
			return;
		}
		using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run");
		if (registryKey.GetValue("MixMic") as string != Command)
		{
			Set(on: true);
		}
	}
}
