using System;
using System.Runtime.InteropServices;

namespace MixMic;

[ComImport]
[Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ISimpleAudioVolume
{
	void SetMasterVolume(float v, ref Guid ctx);

	void GetMasterVolume(out float v);

	void SetMute(int m, ref Guid ctx);

	void GetMute(out int m);
}
