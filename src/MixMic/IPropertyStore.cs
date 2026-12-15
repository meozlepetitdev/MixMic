using System.Runtime.InteropServices;

namespace MixMic;

[ComImport]
[Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPropertyStore
{
	void GetCount(out int n);

	void GetAt(int i, out PropKey key);

	void GetValue(ref PropKey key, out PropVariant v);
}
