using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MixMic;

internal partial class Vr
{
	// Valve OpenVR 1.2.10, IVRCompositor_022, GetCumulativeStats, slot 11.
	// The entire versioned struct is 15 uint32s. Only its prefix is consumed.
	[StructLayout(LayoutKind.Sequential,Size=60)]
	private struct SceneCounters
	{
		internal uint Pid,Presented,Dropped,Reprojected;
	}
	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void ReadSceneStats(ref SceneCounters stats,uint size);
	private ReadSceneStats sceneStats;
	private long nextSceneSample;

	internal void SampleScene(FrameBudget frames,long now)
	{
		if(!Connected || sceneStats==null)
		{
			frames.ObserveScene(0,0,0,0);
			return;
		}
		if(now<nextSceneSample)return;
		nextSceneSample=now+Stopwatch.Frequency;
		SceneCounters sample=default;
		sceneStats(ref sample,60);
		frames.ObserveScene(sample.Pid,sample.Presented,sample.Dropped,sample.Reprojected);
	}
}
