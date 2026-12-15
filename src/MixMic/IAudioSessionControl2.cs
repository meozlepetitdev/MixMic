using System;
using System.Runtime.InteropServices;

namespace MixMic;

[ComImport]
[Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionControl2
{
	void GetState(out int s);

	void GetDisplayName(out IntPtr s);

	void SetDisplayName(IntPtr s, IntPtr g);

	void GetIconPath(out IntPtr s);

	void SetIconPath(IntPtr s, IntPtr g);

	void GetGroupingParam(out Guid g);

	void SetGroupingParam(ref Guid g, IntPtr c);

	void RegisterNotification(IntPtr p);

	void UnregisterNotification(IntPtr p);

	void GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string s);

	void GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string s);

	[PreserveSig]
	int GetProcessId(out int pid);
}
