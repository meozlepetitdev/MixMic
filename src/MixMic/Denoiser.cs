using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace MixMic;

internal class Denoiser : IDisposable
{
	private delegate IntPtr DBase();

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr DGetApi(uint version);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr DMsg(IntPtr st);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void DRelease(IntPtr p);

	[UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
	private delegate IntPtr DEnv(int level, string id, out IntPtr env);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr DSession(IntPtr env, [MarshalAs(UnmanagedType.LPWStr)] string path, IntPtr opt, out IntPtr session);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr DRun(IntPtr s, IntPtr opt, IntPtr[] inNames, IntPtr[] inputs, UIntPtr nIn, IntPtr[] outNames, UIntPtr nOut, [In][Out] IntPtr[] outputs);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr DOut(out IntPtr p);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr DSetInt(IntPtr o, int v);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr DOne(IntPtr o);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr DCount(IntPtr s, out UIntPtr n);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr DName(IntPtr s, UIntPtr i, IntPtr alloc, out IntPtr name);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr DType(IntPtr s, UIntPtr i, out IntPtr t);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr DCast(IntPtr t, out IntPtr o);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr DDims(IntPtr t, [Out] long[] d, UIntPtr n);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr DTensor(IntPtr info, IntPtr data, UIntPtr bytes, long[] shape, UIntPtr rank, int type, out IntPtr value);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr DMem(int alloc, int type, out IntPtr info);

	[UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
	private delegate IntPtr DEntry(IntPtr opt, string key, string value);

	private const int Win = 1024;

	private const int Hop = 512;

	private const int Bins = 513;

	public const double DelayMs = 21.333333333333332;

	private IntPtr api;

	private IntPtr env;

	private IntPtr session;

	private IntPtr meminfo;

	private DMsg message;

	private DRelease relStatus;

	private DRun run;

	private int count;

	private IntPtr[] names;

	private IntPtr[] outNames;

	private IntPtr[] valuesA;

	private IntPtr[] valuesB;

	private IntPtr[,] data;

	private int[] sizes;

	private bool flip;

	private IntPtr[] inA;

	private IntPtr[] inB;

	private IntPtr[] outA;

	private IntPtr[] outB;

	private readonly float[] window = new float[1024];

	private readonly float[] norm = new float[512];

	private readonly float[] hist = new float[1024];

	private readonly float[] ola = new float[1024];

	private readonly float[] block = new float[512];

	private readonly float[] re = new float[1024];

	private readonly float[] im = new float[1024];

	private readonly float[] spec = new float[1026];

	private readonly float[] stereo = new float[1024];

	private readonly Fft fft = new Fft(1024);

	private int fill;

	private int slow;

	public double AverageMs;

	public static string ModelPath => Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "model\\fastenhancer_b_spec.onnx");

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern IntPtr LoadLibraryEx(string p, IntPtr f, int flags);

	[DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
	private static extern IntPtr GetProcAddress(IntPtr m, string n);

	private T Fn<T>(int i) where T : class
	{
		return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(api, i * IntPtr.Size), typeof(T));
	}

	private void Check(IntPtr st)
	{
		if (st == IntPtr.Zero)
		{
			return;
		}
		string text = Marshal.PtrToStringAnsi(message(st));
		relStatus(st);
		throw new Exception("ONNX : " + text);
	}

	public Denoiser(string model)
	{
		if (!File.Exists(model))
		{
			throw new FileNotFoundException(L.F("Modèle absent : {0}", "Model missing: {0}", Path.GetFileName(model)));
		}
		IntPtr intPtr = LoadLibraryEx("onnxruntime.dll", IntPtr.Zero, 2048);
		if (intPtr == IntPtr.Zero)
		{
			throw new Exception(L.T("ONNX Runtime absent : Windows 11 24H2 requis", "ONNX Runtime missing: Windows 11 24H2 required"));
		}
		IntPtr ptr = ((DBase)Marshal.GetDelegateForFunctionPointer(GetProcAddress(intPtr, "OrtGetApiBase"), typeof(DBase)))();
		api = ((DGetApi)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(ptr), typeof(DGetApi)))(17u);
		if (api == IntPtr.Zero)
		{
			throw new Exception(L.T("ONNX Runtime trop ancien", "ONNX Runtime too old"));
		}
		message = Fn<DMsg>(2);
		relStatus = Fn<DRelease>(93);
		run = Fn<DRun>(9);
		for (int i = 0; i < 1024; i++)
		{
			window[i] = (float)(0.5 - 0.5 * Math.Cos(Math.PI * 2.0 * (double)i / 1024.0));
		}
		for (int j = 0; j < 512; j++)
		{
			norm[j] = 1f / (window[j] * window[j] + window[j + 512] * window[j + 512]) / 1024f;
		}
		try
		{
			Check(Fn<DEnv>(3)(3, "MixMic", out env));
			Check(Fn<DOut>(10)(out var p));
			try
			{
				Check(Fn<DSetInt>(24)(p, 1));
				Check(Fn<DSetInt>(25)(p, 1));
				Check(Fn<DSetInt>(23)(p, 99));
				Check(Fn<DOne>(19)(p));
				Check(Fn<DEntry>(130)(p, "session.set_denormal_as_zero", "1"));
				Check(Fn<DSession>(7)(env, model, p, out session));
			}
			finally
			{
				Fn<DRelease>(100)(p);
			}
			Check(Fn<DOut>(78)(out var p2));
			Check(Fn<DMem>(69)(1, 0, out meminfo));
			Check(Fn<DCount>(30)(session, out var n));
			count = (int)(uint)n;
			names = new IntPtr[count];
			outNames = new IntPtr[count];
			sizes = new int[count];
			data = new IntPtr[2, count];
			valuesA = new IntPtr[count];
			valuesB = new IntPtr[count];
			for (int k = 0; k < count; k++)
			{
				Check(Fn<DName>(36)(session, (UIntPtr)(ulong)k, p2, out names[k]));
				Check(Fn<DName>(37)(session, (UIntPtr)(ulong)k, p2, out outNames[k]));
				Check(Fn<DType>(33)(session, (UIntPtr)(ulong)k, out var t));
				Check(Fn<DCast>(55)(t, out var o));
				Check(Fn<DCount>(61)(o, out var n2));
				long[] array = new long[(uint)n2];
				Check(Fn<DDims>(62)(o, array, n2));
				Fn<DRelease>(98)(t);
				long num = 1L;
				long[] array2 = array;
				foreach (long num2 in array2)
				{
					num *= num2;
				}
				if (num <= 0 || num > 1000000)
				{
					throw new Exception(L.T("Modèle inattendu", "Unexpected model"));
				}
				sizes[k] = (int)num;
				for (int m = 0; m < 2; m++)
				{
					ref IntPtr reference = ref data[m, k];
					reference = Marshal.AllocHGlobal((int)num * 4);
				}
				Check(Fn<DTensor>(49)(meminfo, data[0, k], (UIntPtr)(ulong)(num * 4), array, n2, 1, out valuesA[k]));
				Check(Fn<DTensor>(49)(meminfo, data[1, k], (UIntPtr)(ulong)(num * 4), array, n2, 1, out valuesB[k]));
			}
			if (sizes[0] != 1026)
			{
				throw new Exception(L.T("Modèle inattendu", "Unexpected model"));
			}
			inA = (IntPtr[])valuesA.Clone();
			outA = (IntPtr[])valuesB.Clone();
			inB = (IntPtr[])valuesB.Clone();
			outB = (IntPtr[])valuesA.Clone();
			ref IntPtr reference2 = ref inB[0];
			reference2 = valuesA[0];
			ref IntPtr reference3 = ref outB[0];
			reference3 = valuesB[0];
		}
		catch
		{
			Dispose();
			throw;
		}
		Reset();
		for (int num3 = 0; num3 < 20; num3++)
		{
			Frame();
		}
		AverageMs = 0.0;
		Reset();
	}

	public void Reset()
	{
		for (int i = 0; i < count; i++)
		{
			for (int j = 0; j < 2; j++)
			{
				Marshal.Copy(new float[sizes[i]], 0, data[j, i], sizes[i]);
			}
		}
		flip = false;
		fill = 0;
		slow = 0;
		Array.Clear(hist, 0, 1024);
		Array.Clear(ola, 0, 1024);
		Array.Clear(block, 0, 512);
	}

	public void Process(float[] input, int n, Action<float[], int> write)
	{
		for (int i = 0; i < n; i += 2)
		{
			block[fill++] = Math.Max(-1f, Math.Min(1f, 0.5f * (input[i] + input[i + 1])));
			if (fill >= 512)
			{
				fill = 0;
				Frame();
				write(stereo, 1024);
			}
		}
	}

	private void Frame()
	{
		long timestamp = Stopwatch.GetTimestamp();
		Array.Copy(hist, 512, hist, 0, 512);
		Array.Copy(block, 0, hist, 512, 512);
		for (int i = 0; i < 1024; i++)
		{
			re[i] = hist[i] * window[i];
			im[i] = 0f;
		}
		fft.Forward(re, im);
		for (int j = 0; j < 513; j++)
		{
			spec[2 * j] = re[j];
			spec[2 * j + 1] = im[j];
		}
		Marshal.Copy(spec, 0, data[0, 0], spec.Length);
		Check(run(session, IntPtr.Zero, names, flip ? inB : inA, (UIntPtr)(ulong)count, outNames, (UIntPtr)(ulong)count, flip ? outB : outA));
		flip = !flip;
		Marshal.Copy(data[1, 0], spec, 0, spec.Length);
		for (int k = 0; k < 513; k++)
		{
			re[k] = spec[2 * k];
			im[k] = 0f - spec[2 * k + 1];
		}
		for (int l = 513; l < 1024; l++)
		{
			re[l] = re[1024 - l];
			im[l] = 0f - im[1024 - l];
		}
		fft.Forward(re, im);
		for (int m = 0; m < 1024; m++)
		{
			ola[m] += re[m] * window[m];
		}
		float num = 0f;
		for (int n = 0; n < 512; n++)
		{
			float num2 = ola[n] * norm[n];
			stereo[2 * n] = (stereo[2 * n + 1] = num2);
			num += num2;
		}
		Array.Copy(ola, 512, ola, 0, 512);
		Array.Clear(ola, 512, 512);
		if (float.IsNaN(num) || float.IsInfinity(num))
		{
			Reset();
			Array.Clear(stereo, 0, stereo.Length);
		}
		double num3 = (double)(Stopwatch.GetTimestamp() - timestamp) * 1000.0 / (double)Stopwatch.Frequency;
		AverageMs += (num3 - AverageMs) * 0.02;
		slow = ((num3 > 9.0) ? (slow + 1) : 0);
		if (slow > 40)
		{
			throw new Exception(L.T("Processeur saturé : filtre suspendu", "CPU overloaded: filter paused"));
		}
	}

	public void Dispose()
	{
		if (valuesA != null)
		{
			IntPtr[] array = valuesA;
			foreach (IntPtr intPtr in array)
			{
				if (intPtr != IntPtr.Zero)
				{
					Fn<DRelease>(96)(intPtr);
				}
			}
		}
		if (valuesB != null)
		{
			IntPtr[] array2 = valuesB;
			foreach (IntPtr intPtr2 in array2)
			{
				if (intPtr2 != IntPtr.Zero)
				{
					Fn<DRelease>(96)(intPtr2);
				}
			}
		}
		valuesA = (valuesB = null);
		if (meminfo != IntPtr.Zero)
		{
			Fn<DRelease>(94)(meminfo);
		}
		if (session != IntPtr.Zero)
		{
			Fn<DRelease>(95)(session);
		}
		if (env != IntPtr.Zero)
		{
			Fn<DRelease>(92)(env);
		}
		if (data != null)
		{
			IntPtr[,] array3 = data;
			foreach (IntPtr intPtr3 in array3)
			{
				if (intPtr3 != IntPtr.Zero)
				{
					Marshal.FreeHGlobal(intPtr3);
				}
			}
		}
		data = null;
		meminfo = (session = (env = IntPtr.Zero));
		count = 0;
	}
}
