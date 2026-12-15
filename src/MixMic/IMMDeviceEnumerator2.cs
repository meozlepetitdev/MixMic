using System.Runtime.InteropServices;

namespace MixMic;

[ComImport]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
internal interface IMMDeviceEnumerator2
{
	void EnumAudioEndpoints(int flow, int stateMask, out IMMDeviceCollection devices);

	void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);

	void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
}
