using System;
using System.Runtime.InteropServices;

namespace MixMic;

[ComImport]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2")]
internal interface IAudioRenderClient
{
	void GetBuffer(int frames, out IntPtr data);

	void ReleaseBuffer(int frames, int flags);
}
