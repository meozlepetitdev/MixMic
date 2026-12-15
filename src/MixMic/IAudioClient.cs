using System;
using System.Runtime.InteropServices;

namespace MixMic;

[ComImport]
[Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioClient
{
	void Initialize(int mode, int flags, long duration, long period, ref WaveFormat fmt, IntPtr session);

	void GetBufferSize(out int frames);

	void GetStreamLatency(out long latency);

	void GetCurrentPadding(out int frames);

	[PreserveSig]
	int IsFormatSupported(int mode, IntPtr fmt, out IntPtr closest);

	void GetMixFormat(out IntPtr fmt);

	void GetDevicePeriod(out long def, out long min);

	void Start();

	void Stop();

	void Reset();

	void SetEventHandle(IntPtr h);

	void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object svc);
}
