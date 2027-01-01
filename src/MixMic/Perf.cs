using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace MixMic;

internal class Perf : IDisposable
{
	private struct MemStatus
	{
		public int Len;

		public int Load;

		public ulong Total;

		public ulong Avail;

		public ulong PageTotal;

		public ulong PageAvail;

		public ulong VirtTotal;

		public ulong VirtAvail;

		public ulong Ext;
	}

	public const int History = 60;

	public readonly float[] Cpu = new float[60];

	public readonly float[] Gpu = new float[60];

	public readonly float[] Cores = new float[Environment.ProcessorCount];

	public float Gpu3D;

	public float Encode;

	public float Decode;

	public float Copy;

	public float RamPct;

	public float Temperature;

	public float Power;

	public double VramUsedGo;

	public double VramTotalGo;

	public double RamUsedGo;

	public double RamTotalGo;

	public double SelfMo;

	public string GpuName = "";

	public ProcRow[] Rows = new ProcRow[0];

	public volatile int Version;

	internal readonly FrameBudget Frames = new FrameBudget();
	private volatile bool detailed, watchVrChat, stopping;
	public bool Detailed
	{
		get => detailed;
		set { if(detailed!=value){ detailed=value; wake.Set(); } }
	}

	public double SampleMs;

	private readonly Thread thread;

	private readonly AutoResetEvent wake = new AutoResetEvent(false);
	private readonly int selfId;

	private readonly long[] idle = new long[Environment.ProcessorCount];

	private readonly long[] total = new long[Environment.ProcessorCount];

	private IntPtr stat;

	private IntPtr cpuBuf;

	private long luid;

	private int adapter;

	private long[] nodeTime;

	private int[] nodeType;

	private long lastTick;

	private readonly List<int> vram = new List<int>();

	private IntPtr procBuf;

	private int procSize;

	private readonly Dictionary<long, long> procTime = new Dictionary<long, long>();

	private long procTick;

	public volatile string SourceExe = "Spotify.exe";

	public volatile string SourceTitle = "Spotify";

	public float CpuNow => Cpu[59];

	public float GpuNow => Gpu[59];

	private string[] GroupNames => new string[4] { "VRChat", "SteamVR", SourceTitle, "MixMic" };

	[DllImport("ntdll.dll")]
	private static extern int NtQuerySystemInformation(int cls, IntPtr buf, int size, out int len);

	[DllImport("gdi32.dll")]
	private static extern int D3DKMTEnumAdapters2(IntPtr p);

	[DllImport("gdi32.dll")]
	private static extern int D3DKMTCloseAdapter(ref int h);

	[DllImport("gdi32.dll")]
	private static extern int D3DKMTQueryStatistics(IntPtr p);

	[DllImport("gdi32.dll")]
	private static extern int D3DKMTQueryAdapterInfo(IntPtr p);

	[DllImport("kernel32.dll")]
	private static extern bool GlobalMemoryStatusEx(ref MemStatus m);

	private int Group(string exe)
	{
		if (string.Equals(exe, SourceExe, StringComparison.OrdinalIgnoreCase))
		{
			return 2;
		}
		switch (exe)
		{
		case "VRChat.exe":
			return 0;
		case "vrserver.exe":
		case "vrcompositor.exe":
		case "vrmonitor.exe":
		case "vrdashboard.exe":
		case "vrwebhelper.exe":
		case "vrstartup.exe":
			return 1;
		default:
			return -1;
		}
	}

	public Perf()
	{
		using(var process=Process.GetCurrentProcess())selfId=process.Id;
		thread = new Thread(Run);
		thread.IsBackground = true;
		thread.Priority = ThreadPriority.BelowNormal;
	}

	public void Start()
	{
		thread.Start();
	}

	public void Dispose()
	{
		if(stopping)return;
		stopping=true;
		wake.Set();
		if(!thread.IsAlive || thread.Join(2000))wake.Dispose();
	}

	public bool WatchVrChat
	{
		get => watchVrChat;
		set { if(watchVrChat!=value){ watchVrChat=value; wake.Set(); } }
	}
	public volatile int VrChatPid = -1;

	private void Run()
	{
		while(!stopping)
		{
			// Wake on a consumer transition. No periodic polling while both are off.
			if(!WatchVrChat && !Detailed)
			{
				VrChatPid=-1;
				ReleaseProcesses();
				wake.WaitOne();
				continue;
			}
			long timestamp = Stopwatch.GetTimestamp();
			if (!WatchVrChat) VrChatPid = -1;
			else
			{
				try
				{
					var games = Process.GetProcessesByName("VRChat");
					try { VrChatPid = games.Length == 0 ? 0 : games[0].Id; }
					finally { foreach (var game in games) game.Dispose(); }
				}
				catch (InvalidOperationException) { }
				catch (System.ComponentModel.Win32Exception) { }
			}
			if(Detailed)
			{
				if(stat==IntPtr.Zero)
				{
					stat = Marshal.AllocHGlobal(1024);
					cpuBuf = Marshal.AllocHGlobal(48 * Cores.Length);
					try { FindGpu(); }
					catch (Exception) { nodeTime=null; }
				}
				try { Sample(); }
				catch (Exception) { }
				SampleMs = (double)(Stopwatch.GetTimestamp() - timestamp) * 1000.0 / Stopwatch.Frequency;
				Version++;
			}
			else ReleaseProcesses();
			wake.WaitOne(1000);
		}
		if (adapter != 0)
		{
			D3DKMTCloseAdapter(ref adapter);
		}
		Marshal.FreeHGlobal(stat);
		Marshal.FreeHGlobal(cpuBuf);
		ReleaseProcesses();
	}

	private void ReleaseProcesses()
	{
		if (procBuf != IntPtr.Zero)
		{
			Marshal.FreeHGlobal(procBuf);
			procBuf = IntPtr.Zero;
			procTime.Clear();
			procTick = 0L;
		}
	}

	private static void Push(float[] a, float v)
	{
		Array.Copy(a, 1, a, 0, a.Length - 1);
		a[a.Length - 1] = (float.IsNaN(v) ? 0f : Math.Max(0f, Math.Min(100f, v)));
	}

	private int Stat(int type, int id)
	{
		for (int i = 0; i < 808; i += 8)
		{
			Marshal.WriteInt64(stat, i, 0L);
		}
		Marshal.WriteInt32(stat, 0, type);
		Marshal.WriteInt64(stat, 4, luid);
		Marshal.WriteInt32(stat, 800, id);
		return D3DKMTQueryStatistics(stat);
	}

	private static byte[] Info(int handle, int type, byte[] buf)
	{
		IntPtr intPtr = Marshal.AllocHGlobal(buf.Length);
		IntPtr intPtr2 = Marshal.AllocHGlobal(24);
		try
		{
			Marshal.Copy(buf, 0, intPtr, buf.Length);
			Marshal.WriteInt32(intPtr2, 0, handle);
			Marshal.WriteInt32(intPtr2, 4, type);
			Marshal.WriteIntPtr(intPtr2, 8, intPtr);
			Marshal.WriteInt32(intPtr2, 16, buf.Length);
			if (D3DKMTQueryAdapterInfo(intPtr2) != 0)
			{
				return null;
			}
			Marshal.Copy(intPtr, buf, 0, buf.Length);
			return buf;
		}
		finally
		{
			Marshal.FreeHGlobal(intPtr);
			Marshal.FreeHGlobal(intPtr2);
		}
	}

	private void FindGpu()
	{
		IntPtr intPtr = Marshal.AllocHGlobal(320);
		IntPtr intPtr2 = Marshal.AllocHGlobal(16);
		Marshal.WriteInt32(intPtr2, 0, 16);
		Marshal.WriteIntPtr(intPtr2, 8, intPtr);
		int num = ((D3DKMTEnumAdapters2(intPtr2) == 0) ? Marshal.ReadInt32(intPtr2) : 0);
		long num2 = 0L;
		long num3 = 0L;
		int h = 0;
		int num4 = 0;
		for (int i = 0; i < num; i++)
		{
			int h2 = Marshal.ReadInt32(intPtr, i * 20);
			luid = Marshal.ReadInt64(intPtr, i * 20 + 4);
			long num5 = 0L;
			int val = 0;
			if (Stat(0, 0) == 0)
			{
				int val2 = Marshal.ReadInt32(stat, 24);
				val = Marshal.ReadInt32(stat, 28);
				for (int j = 0; j < Math.Min(val2, 32); j++)
				{
					if (Stat(3, j) == 0 && Marshal.ReadInt32(stat, 64) == 0)
					{
						num5 += Marshal.ReadInt64(stat, 24);
					}
				}
			}
			if (num5 > num2)
			{
				if (h != 0)
				{
					D3DKMTCloseAdapter(ref h);
				}
				num2 = num5;
				num3 = luid;
				h = h2;
				num4 = Math.Min(val, 64);
			}
			else
			{
				D3DKMTCloseAdapter(ref h2);
			}
		}
		Marshal.FreeHGlobal(intPtr);
		Marshal.FreeHGlobal(intPtr2);
		if (num2 == 0)
		{
			return;
		}
		luid = num3;
		adapter = h;
		VramTotalGo = (double)num2 / 1073741824.0;
		byte[] array = Info(adapter, 8, new byte[2080]);
		if (array != null)
		{
			string text = Encoding.Unicode.GetString(array, 0, 520);
			char[] separator = new char[1];
			GpuName = text.Split(separator)[0].Replace("NVIDIA ", "");
		}
		Stat(0, 0);
		int val3 = Marshal.ReadInt32(stat, 24);
		for (int k = 0; k < Math.Min(val3, 32); k++)
		{
			if (Stat(3, k) == 0 && Marshal.ReadInt32(stat, 64) == 0)
			{
				vram.Add(k);
			}
		}
		nodeTime = new long[num4];
		nodeType = new int[num4];
		for (int l = 0; l < num4; l++)
		{
			byte[] array2 = new byte[80];
			BitConverter.GetBytes(l).CopyTo(array2, 0);
			array2 = Info(adapter, 25, array2);
			nodeType[l] = ((array2 != null) ? BitConverter.ToInt32(array2, 4) : ((l == 0) ? 1 : 0));
		}
	}

	private void SampleGpu(double elapsedMs)
	{
		if (nodeTime == null)
		{
			return;
		}
		float num = 0f;
		float num2 = 0f;
		float num3 = 0f;
		float num4 = 0f;
		float num5 = 0f;
		for (int i = 0; i < nodeTime.Length; i++)
		{
			if (Stat(5, i) == 0)
			{
				long num6 = Marshal.ReadInt64(stat, 24);
				float num7 = ((nodeTime[i] == 0 || elapsedMs <= 0.0) ? 0f : ((float)Math.Min(100.0, (double)(num6 - nodeTime[i]) / 100.0 / elapsedMs)));
				nodeTime[i] = num6;
				if (num7 > num5)
				{
					num5 = num7;
				}
				switch (nodeType[i])
				{
				case 1:
					num = Math.Max(num, num7);
					break;
				case 2:
					num3 = Math.Max(num3, num7);
					break;
				case 3:
					num2 = Math.Max(num2, num7);
					break;
				case 6:
					num4 = Math.Max(num4, num7);
					break;
				}
			}
		}
		Gpu3D = num;
		Encode = num2;
		Decode = num3;
		Copy = num4;
		Push(Gpu, num5);
		long num8 = 0L;
		foreach (int item in vram)
		{
			if (Stat(3, item) == 0)
			{
				num8 += Marshal.ReadInt64(stat, 40);
			}
		}
		VramUsedGo = (double)num8 / 1073741824.0;
		if (Version % 4 == 0)
		{
			byte[] array = Info(adapter, 62, new byte[64]);
			if (array == null)
			{
				array = Info(adapter, 62, new byte[72]);
			}
			if (array != null)
			{
				Power = (float)BitConverter.ToInt32(array, 52) / 10f;
				Temperature = (float)BitConverter.ToInt32(array, 56) / 10f;
			}
		}
	}

	private void Sample()
	{
		long timestamp = Stopwatch.GetTimestamp();
		double elapsedMs = ((lastTick == 0) ? 0.0 : ((double)(timestamp - lastTick) * 1000.0 / (double)Stopwatch.Frequency));
		lastTick = timestamp;
		if (NtQuerySystemInformation(8, cpuBuf, 48 * Cores.Length, out var _) == 0)
		{
			double num = 0.0;
			for (int i = 0; i < Cores.Length; i++)
			{
				long num2 = Marshal.ReadInt64(cpuBuf, i * 48);
				long num3 = Marshal.ReadInt64(cpuBuf, i * 48 + 8) + Marshal.ReadInt64(cpuBuf, i * 48 + 16);
				long num4 = num3 - total[i];
				Cores[i] = ((total[i] == 0 || num4 <= 0) ? 0f : ((float)Math.Max(0.0, 100.0 * (1.0 - (double)(num2 - idle[i]) / (double)num4))));
				idle[i] = num2;
				total[i] = num3;
				num += (double)Cores[i];
			}
			Push(Cpu, (float)(num / (double)Cores.Length));
		}
		SampleGpu(elapsedMs);
		MemStatus m = new MemStatus
		{
			Len = 64
		};
		if (GlobalMemoryStatusEx(ref m))
		{
			RamTotalGo = (double)m.Total / 1073741824.0;
			RamUsedGo = (double)(m.Total - m.Avail) / 1073741824.0;
			RamPct = m.Load;
		}
		if (Detailed)
		{
			SampleProcesses(timestamp);
		}
		else ReleaseProcesses();
	}

	private void SampleProcesses(long now)
	{
		if (procBuf == IntPtr.Zero)
		{
			procSize = 1048576;
			procBuf = Marshal.AllocHGlobal(procSize);
		}
		if (NtQuerySystemInformation(5, procBuf, procSize, out var len) != 0)
		{
			Marshal.FreeHGlobal(procBuf);
			procSize = len + 262144;
			procBuf = Marshal.AllocHGlobal(procSize);
			if (NtQuerySystemInformation(5, procBuf, procSize, out len) != 0)
			{
				return;
			}
		}
		double num = ((procTick == 0) ? 0.0 : ((double)(now - procTick) * 1000.0 / (double)Stopwatch.Frequency));
		procTick = now;
		int id = selfId;
		string[] groupNames = GroupNames;
		ProcRow[] array = new ProcRow[groupNames.Length];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = new ProcRow();
			array[i].Name = groupNames[i];
		}
		long num2 = procBuf.ToInt64();
		while (true)
		{
			IntPtr ptr = new IntPtr(num2);
			long num3 = Marshal.ReadInt64(ptr, 80);
			int num4 = Marshal.ReadInt16(ptr, 56) / 2;
			int num5 = -1;
			if (num3 == id)
			{
				num5 = 3;
			}
			else if (num4 >= 5 && num4 <= 64)
			{
				num5 = Group(Marshal.PtrToStringUni(Marshal.ReadIntPtr(ptr, 64), num4));
			}
			if (num5 >= 0)
			{
				long num6 = Marshal.ReadInt64(ptr, 40) + Marshal.ReadInt64(ptr, 48);
				if (num > 0.0 && procTime.TryGetValue(num3, out var value) && num6 >= value)
				{
					array[num5].Cpu += (float)((double)(num6 - value) / 100.0 / num / (double)Cores.Length);
				}
				procTime[num3] = num6;
				array[num5].RamMo += (double)Marshal.ReadInt64(ptr, 8) / 1048576.0;
				array[num5].Running = true;
			}
			int num7 = Marshal.ReadInt32(ptr, 0);
			if (num7 == 0)
			{
				break;
			}
			num2 += num7;
		}
		SelfMo = array[3].RamMo;
		Rows = array;
	}
}
