using System;
using System.Runtime.InteropServices;

namespace MixMic;

[ComImport]
[Guid("7ED4EE07-8E67-4CD4-8C1A-2B7A5987AD42")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioClient3
{
	void Initialize(int mode, int flags, long duration, long period, IntPtr fmt, IntPtr session);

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

	void IsOffloadCapable(int category, out int capable);

	void SetClientProperties(IntPtr props);

	void GetBufferSizeLimits(IntPtr fmt, int eventDriven, out long min, out long max);

	void GetSharedModeEnginePeriod(IntPtr fmt, out int def, out int fundamental, out int min, out int max);

	void GetCurrentSharedModeEnginePeriod(out IntPtr fmt, out int period);

	void InitializeSharedAudioStream(int flags, int period, IntPtr fmt, IntPtr session);
}
