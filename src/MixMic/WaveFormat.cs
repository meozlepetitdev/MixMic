using System.Runtime.InteropServices;

namespace MixMic;

[StructLayout(LayoutKind.Sequential, Pack = 2)]
internal struct WaveFormat
{
	public short tag;

	public short channels;

	public int rate;

	public int bytesPerSec;

	public short blockAlign;

	public short bits;

	public short extra;

	public static WaveFormat Float48kStereo()
	{
		return new WaveFormat
		{
			tag = 3,
			channels = 2,
			rate = 48000,
			bits = 32,
			blockAlign = 8,
			bytesPerSec = 384000
		};
	}
}
