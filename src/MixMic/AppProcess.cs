using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace MixMic;

internal static class AppProcess
{
	private delegate bool EnumProc(IntPtr h, IntPtr l);

	[DllImport("user32.dll")]
	private static extern bool EnumWindows(EnumProc cb, IntPtr l);

	[DllImport("user32.dll")]
	private static extern int GetWindowThreadProcessId(IntPtr h, out int pid);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetWindowText(IntPtr h, StringBuilder s, int n);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetClassName(IntPtr h, StringBuilder s, int n);

	[DllImport("user32.dll")]
	private static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

	[DllImport("ntdll.dll")]
	private static extern int NtQueryInformationProcess(IntPtr h, int cls, [Out] IntPtr[] info, int size, out int len);

	public static HashSet<int> Pids(string name)
	{
		HashSet<int> hashSet = new HashSet<int>();
		Process[] processesByName = Process.GetProcessesByName(name);
		foreach (Process process in processesByName)
		{
			hashSet.Add(process.Id);
			process.Dispose();
		}
		return hashSet;
	}

	public static int RootPid(string name)
	{
		HashSet<int> hashSet = Pids(name);
		foreach (int item in hashSet)
		{
			try
			{
				using Process process = Process.GetProcessById(item);
				IntPtr[] array = new IntPtr[6];
				if (NtQueryInformationProcess(process.Handle, 0, array, IntPtr.Size * 6, out var _) == 0 && !hashSet.Contains((int)array[5]))
				{
					return item;
				}
			}
			catch (Exception)
			{
			}
		}
		return 0;
	}

	private static IntPtr Window(string name, out string title)
	{
		HashSet<int> pids = Pids(name);
		IntPtr found = IntPtr.Zero;
		string t = "";
		if (pids.Count > 0)
		{
			EnumWindows((IntPtr h, IntPtr l) =>
			{
				GetWindowThreadProcessId(h, out var pid);
				if (!pids.Contains(pid))
				{
					return true;
				}
				StringBuilder stringBuilder = new StringBuilder(300);
				GetClassName(h, stringBuilder, 300);
				if (!stringBuilder.ToString().StartsWith("Chrome_WidgetWin"))
				{
					return true;
				}
				stringBuilder.Clear();
				GetWindowText(h, stringBuilder, 300);
				if (stringBuilder.Length == 0)
				{
					return true;
				}
				found = h;
				t = stringBuilder.ToString();
				return false;
			}, IntPtr.Zero);
		}
		title = t;
		return found;
	}

	public static void Command(string name, int cmd)
	{
		IntPtr intPtr = Window(name, out var _);
		if (intPtr != IntPtr.Zero)
		{
			PostMessage(intPtr, 793, intPtr, (IntPtr)(cmd << 16));
		}
	}
}
