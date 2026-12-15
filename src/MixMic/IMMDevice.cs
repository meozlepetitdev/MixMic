using System;
using System.Runtime.InteropServices;

namespace MixMic;

[ComImport]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("D666063F-1587-4E43-81F1-B948E807363F")]
internal interface IMMDevice
{
	void Activate(ref Guid iid, int clsCtx, IntPtr prms, [MarshalAs(UnmanagedType.IUnknown)] out object obj);

	void OpenPropertyStore(int access, out IPropertyStore store);

	void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
}
