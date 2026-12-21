using System.Runtime.InteropServices;

namespace MixMic;

internal static class MotionPreferences
{
	private const uint GetClientAreaAnimation = 0x1042;
	public const int SettingsChangedMessage = 0x001A;

	public static bool SystemReduced { get; private set; }
	public static bool Reduced => SystemReduced || Settings.ReduceMotion;

	[DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", ExactSpelling = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SystemParametersInfo(uint action, uint count,
		[MarshalAs(UnmanagedType.Bool)] out bool enabled, uint flags);

	public static void Refresh()
	{
		SystemReduced = SystemParametersInfo(GetClientAreaAnimation, 0, out bool enabled, 0) && !enabled;
	}
}
