using System;
using System.Runtime.InteropServices;

namespace MixMic;

[ComImport]
[Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioEndpointVolume
{
	void RegisterControlChangeNotify(IntPtr p);

	void UnregisterControlChangeNotify(IntPtr p);

	void GetChannelCount(out int n);

	void SetMasterVolumeLevel(float db, ref Guid ctx);

	void SetMasterVolumeLevelScalar(float v, ref Guid ctx);

	void GetMasterVolumeLevel(out float db);
}
