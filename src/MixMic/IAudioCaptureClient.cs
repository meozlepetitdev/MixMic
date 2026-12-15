using System;
using System.Runtime.InteropServices;

namespace MixMic;

[ComImport]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317")]
internal interface IAudioCaptureClient
{
	[PreserveSig]
	int GetBuffer(out IntPtr data, out int frames, out int flags, out long pos, out long qpc);

	void ReleaseBuffer(int frames);

	void GetNextPacketSize(out int frames);
}
