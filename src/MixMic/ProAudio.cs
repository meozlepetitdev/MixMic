using System;
using System.Runtime.InteropServices;

namespace MixMic;

internal static class ProAudio
{
	[DllImport("avrt.dll", CharSet = CharSet.Unicode)]
	private static extern IntPtr AvSetMmThreadCharacteristics(string task, ref int index);

	[DllImport("avrt.dll")]
	private static extern bool AvRevertMmThreadCharacteristics(IntPtr h);

	public static IntPtr Enter()
	{
		int index = 0;
		return AvSetMmThreadCharacteristics("Pro Audio", ref index);
	}

	public static void Leave(IntPtr h)
	{
		if (h != IntPtr.Zero)
		{
			AvRevertMmThreadCharacteristics(h);
		}
	}
}
