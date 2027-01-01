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
	internal int Level { get; private set; }
	internal int Interval(int requested,bool interactive) =>
		interactive || Level==0 ? requested : Math.Max(requested,Level==1 ? 22 : 32);

	internal void Observe(long start,long services,long wrist,long end,bool active)
	{
		if(!active)
		{
			Level=pressure=0;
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
		double limit=Level==0 ? 13 : 20;
		pressure=cost>=limit ? Math.Min(6,pressure+1) : Math.Max(0,pressure-1);
		if(pressure>=6 && Level<2)
		{
			Level++;
			pressure=0;
			coolSince=0;
		}
		else if(Level==0 || cost>=(Level==1 ? 10 : 16))coolSince=0;
		else if(coolSince==0)coolSince=end;
		else if(end-coolSince>=2*Stopwatch.Frequency)
		{
			Level--;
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
