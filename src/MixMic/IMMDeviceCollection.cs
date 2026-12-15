using System.Runtime.InteropServices;

namespace MixMic;

[ComImport]
[Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceCollection
{
	void GetCount(out int count);

	void Item(int index, out IMMDevice device);
}
