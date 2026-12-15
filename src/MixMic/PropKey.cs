using System;
using System.Runtime.InteropServices;

namespace MixMic;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal struct PropKey
{
	public Guid fmtid;

	public int pid;
}
