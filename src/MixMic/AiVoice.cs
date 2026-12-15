using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace MixMic;

internal class AiVoice : IDisposable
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

	public const int Ahead = 16;

	public const int Chunk = 208;

	public const int Input = 240;

	public const int Taps = 63;

	public const double DelayMs = 15.291666666666666;

	private const int Count = 5;

	private IntPtr api;

	private IntPtr env;

	private IntPtr session;

	private IntPtr meminfo;

	private DMsg message;

	private DRelease relStatus;

	private DRun run;

	private readonly IntPtr[] inNames = new IntPtr[5];

	private readonly IntPtr[] outNames = new IntPtr[5];

	private readonly IntPtr[] valsA = new IntPtr[5];

	private readonly IntPtr[] valsB = new IntPtr[5];

	private readonly IntPtr[,] data = new IntPtr[2, 5];

	private readonly int[] sizes = new int[5];

	private IntPtr[] inA;

	private IntPtr[] inB;

	private IntPtr[] outA;

	private IntPtr[] outB;

	private IntPtr xData;

	private IntPtr yData;

	private IntPtr xVal;

	private IntPtr yVal;

	private bool flip;

	public double AverageMs;

	private int slow;

	private static readonly float[] Fir = MakeFir();

	private readonly float[] down = new float[64];

	private readonly float[] up = new float[32];

	private readonly float[] chunkIn = new float[240];

	private readonly float[] chunkOut = new float[208];

	private readonly float[] fifo = new float[4096];

	private int downPos;

	private int phase;

	private int fill;

	private int upPos;

	private long fifoWrite;

	private long fifoRead;

	public static string ModelPath => Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "model\\voice-ai.onnx");

	public static bool Available => File.Exists(ModelPath);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern IntPtr LoadLibraryEx(string p, IntPtr f, int flags);

	[DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
	private static extern IntPtr GetProcAddress(IntPtr m, string n);

	private static float[] MakeFir()
	{
		float[] array = new float[63];
		double num = 7.0 / 48.0;
		double num2 = 0.0;
		int num3 = 31;
		for (int i = 0; i < 63; i++)
		{
			double num4 = i - num3;
			double num5 = ((num4 == 0.0) ? (2.0 * num) : (Math.Sin(Math.PI * 2.0 * num * num4) / (Math.PI * num4)));
			double num6 = 0.42 - 0.5 * Math.Cos(Math.PI * 2.0 * (double)i / 62.0) + 0.08 * Math.Cos(Math.PI * 4.0 * (double)i / 62.0);
			array[i] = (float)(num5 * num6);
			num2 += (double)array[i];
		}
		for (int j = 0; j < 63; j++)
		{
			array[j] = (float)((double)array[j] / num2);
		}
		return array;
	}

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

	public AiVoice(string model, int threads)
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
		try
		{
			Check(Fn<DEnv>(3)(3, "MixMicAi", out env));
			Check(Fn<DOut>(10)(out var p));
			try
			{
				Check(Fn<DSetInt>(24)(p, Math.Max(1, threads)));
				Check(Fn<DSetInt>(25)(p, 1));
				Check(Fn<DSetInt>(23)(p, 99));
				Check(Fn<DSession>(7)(env, model, p, out session));
			}
			finally
			{
				Fn<DRelease>(100)(p);
			}
			Check(Fn<DOut>(78)(out var p2));
			Check(Fn<DMem>(69)(1, 0, out meminfo));
			Check(Fn<DCount>(30)(session, out var n));
			if ((uint)n != 5)
			{
				throw new Exception(L.T("Modèle inattendu", "Unexpected model"));
			}
			for (int i = 0; i < 5; i++)
			{
				Check(Fn<DName>(36)(session, (UIntPtr)(ulong)i, p2, out inNames[i]));
				Check(Fn<DName>(37)(session, (UIntPtr)(ulong)i, p2, out outNames[i]));
				Check(Fn<DType>(33)(session, (UIntPtr)(ulong)i, out var t));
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
				sizes[i] = (int)num;
				if (i == 0)
				{
					if (num != 240)
					{
						throw new Exception(L.T("Modèle inattendu", "Unexpected model"));
					}
					xData = Marshal.AllocHGlobal(960);
					yData = Marshal.AllocHGlobal(832);
					Check(Fn<DTensor>(49)(meminfo, xData, (UIntPtr)960u, new long[3] { 1L, 1L, 240L }, (UIntPtr)3u, 1, out xVal));
					Check(Fn<DTensor>(49)(meminfo, yData, (UIntPtr)832u, new long[3] { 1L, 1L, 208L }, (UIntPtr)3u, 1, out yVal));
				}
				else
				{
					for (int k = 0; k < 2; k++)
					{
						ref IntPtr reference = ref data[k, i];
						reference = Marshal.AllocHGlobal((int)num * 4);
					}
					Check(Fn<DTensor>(49)(meminfo, data[0, i], (UIntPtr)(ulong)(num * 4), array, n2, 1, out valsA[i]));
					Check(Fn<DTensor>(49)(meminfo, data[1, i], (UIntPtr)(ulong)(num * 4), array, n2, 1, out valsB[i]));
				}
			}
			inA = (IntPtr[])valsA.Clone();
			outA = (IntPtr[])valsB.Clone();
			inB = (IntPtr[])valsB.Clone();
			outB = (IntPtr[])valsA.Clone();
			ref IntPtr reference2 = ref inA[0];
			ref IntPtr reference3 = ref inB[0];
			reference2 = (reference3 = xVal);
			ref IntPtr reference4 = ref outA[0];
			ref IntPtr reference5 = ref outB[0];
			reference4 = (reference5 = yVal);
		}
		catch
		{
			Dispose();
			throw;
		}
		Reset();
		for (int l = 0; l < 20; l++)
		{
			Step(chunkIn, chunkOut);
		}
		AverageMs = 0.0;
		Reset();
	}

	public void Reset()
	{
		for (int i = 1; i < 5; i++)
		{
			for (int j = 0; j < 2; j++)
			{
				Marshal.Copy(new float[sizes[i]], 0, data[j, i], sizes[i]);
			}
		}
		flip = false;
		slow = 0;
		fill = 0;
		phase = 0;
		downPos = (upPos = 0);
		Array.Clear(down, 0, down.Length);
		Array.Clear(up, 0, up.Length);
		Array.Clear(chunkIn, 0, 240);
		Array.Clear(fifo, 0, fifo.Length);
		fifoRead = 0L;
		fifoWrite = 208L;
	}

	public void Step(float[] input, float[] output)
	{
		long timestamp = Stopwatch.GetTimestamp();
		Marshal.Copy(input, 0, xData, 240);
		Check(run(session, IntPtr.Zero, inNames, flip ? inB : inA, (UIntPtr)5u, outNames, (UIntPtr)5u, flip ? outB : outA));
		flip = !flip;
		Marshal.Copy(yData, output, 0, 208);
		float num = 0f;
		for (int i = 0; i < 208; i++)
		{
			num += output[i];
		}
		if (float.IsNaN(num) || float.IsInfinity(num))
		{
			Reset();
			Array.Clear(output, 0, 208);
		}
		double num2 = (double)(Stopwatch.GetTimestamp() - timestamp) * 1000.0 / (double)Stopwatch.Frequency;
		AverageMs += (num2 - AverageMs) * 0.05;
		slow = ((num2 > 12.0) ? (slow + 1) : 0);
		if (slow > 30)
		{
			throw new Exception(L.T("Processeur saturé : filtre suspendu", "CPU overloaded: filter paused"));
		}
	}

	public void Process(float[] b, int n)
	{
		int num = n / 2;
		for (int i = 0; i < num; i++)
		{
			float num2 = Math.Max(-1f, Math.Min(1f, 0.5f * (b[2 * i] + b[2 * i + 1])));
			down[downPos] = num2;
			downPos = (downPos + 1) & 0x3F;
			if (++phase == 3)
			{
				phase = 0;
				float num3 = 0f;
				for (int j = 0; j < 63; j++)
				{
					num3 += Fir[j] * down[(downPos - 1 - j) & 0x3F];
				}
				chunkIn[32 + fill++] = num3;
				if (fill == 208)
				{
					fill = 0;
					Step(chunkIn, chunkOut);
					for (int k = 0; k < 208; k++)
					{
						fifo[(fifoWrite + k) & 0xFFF] = chunkOut[k];
					}
					fifoWrite += 208L;
					Array.Copy(chunkIn, 208, chunkIn, 0, 32);
				}
			}
			if (phase == 0)
			{
				float num4 = ((fifoRead < fifoWrite) ? fifo[fifoRead & 0xFFF] : 0f);
				fifoRead++;
				up[upPos] = num4;
				upPos = (upPos + 1) & 0x1F;
			}
			float num5 = 0f;
			int num6 = phase;
			int num7 = num6;
			int num8 = 0;
			while (num7 < 63)
			{
				num5 += Fir[num7] * up[(upPos - 1 - num8) & 0x1F];
				num7 += 3;
				num8++;
			}
			num5 *= 3f;
			b[2 * i] = (b[2 * i + 1] = num5);
		}
	}

	public void Dispose()
	{
		IntPtr[] array = valsA;
		foreach (IntPtr intPtr in array)
		{
			if (intPtr != IntPtr.Zero)
			{
				Fn<DRelease>(96)(intPtr);
			}
		}
		IntPtr[] array2 = valsB;
		foreach (IntPtr intPtr2 in array2)
		{
			if (intPtr2 != IntPtr.Zero)
			{
				Fn<DRelease>(96)(intPtr2);
			}
		}
		if (xVal != IntPtr.Zero)
		{
			Fn<DRelease>(96)(xVal);
		}
		if (yVal != IntPtr.Zero)
		{
			Fn<DRelease>(96)(yVal);
		}
		Array.Clear(valsA, 0, 5);
		Array.Clear(valsB, 0, 5);
		xVal = (yVal = IntPtr.Zero);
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
		IntPtr[,] array3 = data;
		foreach (IntPtr intPtr3 in array3)
		{
			if (intPtr3 != IntPtr.Zero)
			{
				Marshal.FreeHGlobal(intPtr3);
			}
		}
		if (xData != IntPtr.Zero)
		{
			Marshal.FreeHGlobal(xData);
		}
		if (yData != IntPtr.Zero)
		{
			Marshal.FreeHGlobal(yData);
		}
		Array.Clear(data, 0, data.Length);
		xData = (yData = (meminfo = (session = (env = IntPtr.Zero))));
	}
}
