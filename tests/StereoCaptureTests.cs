using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace MixMic;

// Stub the two Valve tables only. The D3D11 textures, resource views, copies,
// row pitch, mapping and all device/resource ownership are real. No VR_Init.
internal partial class Vr
{
    private delegate IntPtr DGeneric(string name, ref int err);
    private static T Export<T>(string name) where T : class =>
        (T)(object)(DGeneric)((string key, ref int err) => StereoCapture.Table(key));
}

internal sealed partial class StereoCapture
{
    private static int releases;
    private static bool failSecond;
    private static readonly List<Delegate> roots = new();
    private static readonly List<IntPtr> tables = new();

    private static void Slot(IntPtr table, int offset, Delegate fn)
    {
        roots.Add(fn);
        Marshal.WriteIntPtr(table, offset * IntPtr.Size, Marshal.GetFunctionPointerForDelegate(fn));
    }

    internal static IntPtr Table(string key)
    {
        var p = Marshal.AllocHGlobal(40 * IntPtr.Size);
        tables.Add(p);
        for (int i = 0; i < 40; ++i) Marshal.WriteIntPtr(p, i * IntPtr.Size, IntPtr.Zero);
        if (key == "FnTable:IVRSystem_019")
        {
            Slot(p, 2, (GetProjection)((int eye, out float l, out float r, out float t, out float b) =>
                { l = -1.1f; r = .9f; t = -.9f; b = 1.1f; }));
            Slot(p, 4, (GetEyePose)(eye => new Matrix34 { A=1, F=1, K=1, D=eye==0 ? -.032f : .032f }));
        }
        else if (key == "FnTable:IVRCompositor_022")
        {
            Slot(p, 33, (GetMirror)Mirror);
            Slot(p, 34, (ReleaseMirror)(view => { releases++; Marshal.Release(view); }));
        }
        else throw new Exception(key);
        return p;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Initial { public IntPtr Data; public int Row, Slice; }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int MakeView(IntPtr self, IntPtr texture, IntPtr desc, out IntPtr view);

    private static unsafe int Mirror(int i, IntPtr dev, out IntPtr view)
    {
        view = IntPtr.Zero;
        if (failSecond && i == 1) return 101;
        var desc = new TextureDesc { Width=2000, Height=1800, Format=i==0 ? 87 : 28,
            Mips=1, Array=1, Samples=1, Bind=8 };
        var pixels = new byte[desc.Width * desc.Height * 4];
        for (int y = 0; y < desc.Height; y++)
        for (int x = 0; x < desc.Width; x++)
        {
            int k = (y * desc.Width + x) * 4;
            pixels[k] = (byte)x;
            pixels[k+1] = (byte)y;
            pixels[k+2] = 240;
            pixels[k+3] = 255;
        }
        fixed (byte* data = pixels)
        {
            var initial = new Initial { Data=(IntPtr)data, Row=desc.Width*4 };
            Marshal.ThrowExceptionForHR(Method<CreateTexture>(dev, 5)(dev, ref desc, (IntPtr)(&initial), out IntPtr texture));
            try { Marshal.ThrowExceptionForHR(Method<MakeView>(dev, 7)(dev, texture, IntPtr.Zero, out view)); }
            finally { Marshal.Release(texture); }
        }
        return 0;
    }

    private static void Check(StereoEye a, StereoEye b)
    {
        // The asymmetric frustum's principal point is (1100,990). The area starts
        // at (500,390). Also sample the last row to catch padding or inversion.
        if (a.Width != 1200 || a.Height != 1200 || Math.Abs(a.Left + .6) > .0001 ||
            Math.Abs(a.Top + .6666667) > .0001 || a.SampleTicks != b.SampleTicks ||
            Math.Abs(b.EyeToHead[3] - a.EyeToHead[3] - .064) > .0001)
            throw new Exception("Crop or projection mismatch");
        foreach (int i in new[] { 0, (a.Height * a.Width - 1) * 4 })
        {
            byte x = (byte)(500 + (i == 0 ? 0 : 1199)), y = (byte)(390 + (i == 0 ? 0 : 1199));
            if (a.Rgba[i] != 240 || a.Rgba[i+1] != y || a.Rgba[i+2] != x ||
                b.Rgba[i] != x || b.Rgba[i+1] != y || b.Rgba[i+2] != 240)
                throw new Exception("Pixel format or pitch mismatch");
        }
    }

    private static void Run()
    {
        using var s = new StereoCapture(-1);
        var samples = new List<double>();
        StereoEye a = null, b = null;
        for (int j = 0; j < 101; j++)
        {
            var clock = Stopwatch.StartNew();
            if (s.TryRead(out a, out b, out var error) || error != null || a != null || b != null)
                throw new Exception(error ?? "Expected asynchronous submission");
            // Tight polling for the isolated benchmark. MixMic polls on subsequent VR ticks.
            while (!s.TryRead(out a, out b, out error))
            {
                if (error != null) throw new Exception(error);
                Thread.SpinWait(250);
            }
            samples.Add(clock.Elapsed.TotalMilliseconds);
            Check(a, b);
        }
        samples.Sort();
        Console.WriteLine("D3D11 readback only, synthetic BGRA/RGBA 2000x1800 -> 1200x1200 per eye");
        Console.WriteLine("101 pairs, tight polling, median {0:F2} ms, p95 {1:F2} ms", samples[50], samples[95]);
        s.Dispose();
        s.Dispose();
        Check(a, b); // A cancelled worker can finish reading the final pair.
        if (releases != 2) throw new Exception("Expected two releases");
        using(var gpu=new GpuTexture(8,8,-1,null))
        using(var small=new StereoCapture(-1,gpu))
        {
            small.CenterOn(Pose.RotX(0,.04f,0,-.4f));
            if(small.TryRead(out _,out _,out var fault) || fault!=null)throw new Exception(fault??"Pending");
            while(!small.TryRead(out a,out b,out fault))
                if(fault!=null)throw new Exception(fault);
            if(a.Width!=448 || b.Height!=448)throw new Exception("Hybrid crop");
        }
        failSecond = true;
        using var other = new StereoCapture(-1);
        if (other.TryRead(out _, out _, out var err) || err == null || releases != 5)
            throw new Exception("Expected cleanup on failure");
        Console.WriteLine("Projection, crop, channels, cancellation and ownership OK");
    }

    private static int Main()
    {
        try { Run(); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { foreach (var p in tables) Marshal.FreeHGlobal(p); }
    }
}
