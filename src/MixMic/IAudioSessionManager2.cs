using System;
using System.Runtime.InteropServices;

namespace MixMic;

[ComImport]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
internal interface IAudioSessionManager2
{
	void GetAudioSessionControl(IntPtr g, int f, out IntPtr c);

	void GetSimpleAudioVolume(IntPtr g, int f, out IntPtr v);

	void GetSessionEnumerator(out IAudioSessionEnumerator e);
}
