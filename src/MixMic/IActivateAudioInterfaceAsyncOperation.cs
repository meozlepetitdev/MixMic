using System.Runtime.InteropServices;

namespace MixMic;

[ComImport]
[Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IActivateAudioInterfaceAsyncOperation
{
	void GetActivateResult(out int hr, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
}
