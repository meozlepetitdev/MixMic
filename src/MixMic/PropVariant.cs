using System;
using System.Runtime.InteropServices;

namespace MixMic;

[StructLayout(LayoutKind.Explicit, Size = 24)]
internal struct PropVariant
{
	[FieldOffset(0)]
	public short vt;

	[FieldOffset(8)]
	public IntPtr ptr;

	[FieldOffset(8)]
	public int blobSize;

	[FieldOffset(16)]
	public IntPtr blobData;
}
