using System.Runtime.InteropServices;

namespace MixMic;

[ComImport]
[Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceEnumerator
{
	void EnumAudioEndpoints(int flow, int stateMask, out IMMDeviceCollection devices);

	void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
}
