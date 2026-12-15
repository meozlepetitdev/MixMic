using System.Runtime.InteropServices;

namespace MixMic;

[ComImport]
[Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioMeterInformation
{
	void GetPeakValue(out float p);
}
