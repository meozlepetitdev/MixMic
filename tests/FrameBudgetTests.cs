using System;
using System.Diagnostics;
using System.Threading;

namespace MixMic;

internal static class FrameBudgetTests
{
	static void Check(bool ok,string label)
	{
		if(!ok)throw new InvalidOperationException(label);
	}

	static void Main()
	{
		var budget=new FrameBudget();
		long now=Stopwatch.Frequency;
		void Tick(int work,bool visible=true)
		{
			long end=now+work*Stopwatch.Frequency/1000;
			budget.Observe(now,now,end,end,visible);
			now=end+Stopwatch.Frequency/50;
		}
		Tick(70);
		Tick(4);
		Check(budget.Interval(16,false)==16,"isolated spike");
		var stats=budget.Read(now);
		Check(stats.Slow==1 && Math.Abs(stats.Peak-70)<.1 &&
			stats.Bottleneck==FrameBudget.Stage.Wrist,"watch bottleneck");
		for(int i=0;i<6;i++)Tick(17);
		Check(budget.Interval(16,false)==22,"moderate load");
		for(int i=0;i<6;i++)Tick(28);
		Check(budget.Interval(15,false)==32,"sustained load");
		Check(budget.Interval(15,true)==15 && budget.Interval(50,false)==50,"interaction and idle");
		for(int i=0;i<200;i++)Tick(4);
		Check(budget.Level==0,"recovery");
		for(int i=0;i<6;i++)Tick(20);
		Tick(100,false);
		Check(budget.Level==0 && budget.Read(now).Slow==1,"idle and hidden");
		Check(budget.Read(now+31*Stopwatch.Frequency).Peak==0,"expiration");
		Console.WriteLine("8 frame pacing checks passed.");
		uint shown=100,missed=5,reprojected=10;
		void Sample(uint loss=0,uint repeat=0)
		{
			shown+=90;missed+=loss;reprojected+=repeat;
			budget.ObserveScene(7,shown,missed,reprojected);
		}
		Sample();
		Check(!budget.VrSample,"first sample baseline");
		Sample(10,45);
		Check(budget.Level==0,"single VR spike");
		Sample(10,45);
		Check(budget.VrSample && budget.Level==1,"sustained VR load");
		Sample(10,45);Sample(10,45);
		Check(budget.Level==2 && budget.Interval(10,true)==10,"VR stress and interactive input");
		for(int i=0;i<4;i++)Sample();
		Check(budget.Level==2,"no oscillation");
		Sample();
		Check(budget.Level==1,"gradual recovery");
		for(int i=0;i<5;i++)Sample();
		Check(budget.Level==0,"return to normal");
		Sample(0,39);Sample(0,39);
		Check(budget.Level==1,"reprojection alone");
		budget.ObserveScene(17,2,0,0);
		Check(!budget.VrSample && budget.Level==0,"new scene");
		budget.ObserveScene(17,1,0,0);
		Check(!budget.VrSample,"counter reset");
		budget.ObserveScene(0,0,0,0);
		Check(!budget.VrSample && budget.Level==0,"disconnected");
		Console.WriteLine("11 VR Guardian checks passed.");
		using var monitor=new Perf();
		monitor.Start();
		monitor.Detailed=true;
		Check(SpinWait.SpinUntil(()=>monitor.Version>0,5000),"monitor wake");
		monitor.Detailed=false;
		Thread.Sleep(200);
		int version=monitor.Version;
		Thread.Sleep(1200);
		Check(version==monitor.Version,"monitor idle");
		monitor.Detailed=true;
		Check(SpinWait.SpinUntil(()=>monitor.Version>version,3000),"monitor resume");
		Console.WriteLine("3 monitor lifecycle checks passed.");
	}
}
