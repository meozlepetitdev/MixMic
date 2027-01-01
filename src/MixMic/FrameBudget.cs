using System;
using System.Diagnostics;

namespace MixMic;

// UI-thread only. Times MixMic's own work, not the headset's presentation rate.
internal sealed class FrameBudget
{
	internal enum Stage { Services, Wrist, Panel }
	private struct Sample
	{
		internal long Second;
		internal int Slow;
		internal double Peak;
		internal Stage Bottleneck;
	}
	private readonly Sample[] history=new Sample[30];
	private int pressure;
	private long coolSince;
	private int localLevel, bad, healthy;
	private uint scene, presents, drops, reprojections;
	internal int VrLevel {get;private set;}
	internal bool VrSample {get;private set;}
	internal int Level => Math.Max(localLevel,VrLevel);
	internal void ObserveScene(uint pid,uint shown,uint missed,uint repeated)
	{
		// The compositor's cumulative counters reset on scene transitions.
		// A paused scene or unavailable runtime must not pin the fallback.
		VrSample=pid!=0 && pid==scene && shown>presents && missed>=drops && repeated>=reprojections;
		if(!VrSample)
		{
			bad=healthy=VrLevel=0;
		}
		else
		{
			double total=shown-presents;
			double loss=(missed-drops)/total,synthetic=(repeated-reprojections)/total;
			bool loaded=loss>=.025 || synthetic>=.15;
			bool severe=loss>=.08 || synthetic>=.4;
			bad=loaded?Math.Min(5,bad+1):0;
			healthy=loss<.01 && synthetic<.08?healthy+1:0;
			if(bad>=2)VrLevel=Math.Max(VrLevel,severe && bad>=4 ? 2 : 1);
			if(healthy>=5){VrLevel=Math.Max(0,VrLevel-1);healthy=0;}
		}
		scene=pid;presents=shown;drops=missed;reprojections=repeated;
	}
	internal int Interval(int requested,bool interactive) =>
		interactive || Level==0 ? requested : Math.Max(requested,Level==1 ? 22 : 32);

	internal void Observe(long start,long services,long wrist,long end,bool active)
	{
		if(!active)
		{
			localLevel=pressure=0;
			coolSince=0;
			return;
		}
		long second=end/Stopwatch.Frequency;
		ref Sample bucket=ref history[second%history.Length];
		if(bucket.Second!=second)bucket=new Sample{Second=second};
		double cost=(end-start)*1000.0/Stopwatch.Frequency;
		if(cost>=33)bucket.Slow++;
		if(cost>bucket.Peak)
		{
			bucket.Peak=cost;
			long setup=services-start,watch=wrist-services,ui=end-wrist;
			bucket.Bottleneck=watch>setup && watch>=ui ? Stage.Wrist :
				ui>setup ? Stage.Panel : Stage.Services;
		}

		// Isolated work (e.g. loading a cover) must not lower animation cadence.
		double limit=localLevel==0 ? 13 : 20;
		pressure=cost>=limit ? Math.Min(6,pressure+1) : Math.Max(0,pressure-1);
		if(pressure>=6 && localLevel<2)
		{
			localLevel++;
			pressure=0;
			coolSince=0;
		}
		else if(localLevel==0 || cost>=(localLevel==1 ? 10 : 16))coolSince=0;
		else if(coolSince==0)coolSince=end;
		else if(end-coolSince>=2*Stopwatch.Frequency)
		{
			localLevel--;
			coolSince=0;
		}
	}

	internal (int Slow,double Peak,Stage Bottleneck) Read(long now)
	{
		long second=now/Stopwatch.Frequency;
		int slow=0;
		Sample highest=default;
		foreach(var item in history)
		{
			if(second-item.Second>=history.Length)continue;
			slow+=item.Slow;
			if(item.Peak>highest.Peak)highest=item;
		}
		return (slow,highest.Peak,highest.Bottleneck);
	}
}
