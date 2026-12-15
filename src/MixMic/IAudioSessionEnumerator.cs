using System.Runtime.InteropServices;

namespace MixMic;

[ComImport]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
internal interface IAudioSessionEnumerator
{
	void GetCount(out int n);

	void GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s);
}
