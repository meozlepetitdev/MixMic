using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MixMic;

internal sealed class StereoEye
{
    internal int Width, Height;
    internal byte[] Rgba;
    // Signed tangents in the cropped image, +X right, +Y down, looking along -Z.
    internal float Left, Right, Top, Bottom;
    internal float[] EyeToHead;
    internal long SampleTicks;
}

internal partial class Vr
{
    // Use the DLL and runtime already initialized by TryConnect. No second VR_Init.
    internal static IntPtr StereoInterface(string name)
    {
        int err = 0;
        var table = Export<DGeneric>("VR_GetGenericInterface")("FnTable:" + name, ref err);
        if (table == IntPtr.Zero || err != 0)
            throw new InvalidOperationException(name + " (OpenVR " + err + ")");
        return table;
    }
}

// Only owned by the VR thread, only during an explicit calibration. Dispose before VR_Shutdown.
internal sealed partial class StereoCapture : IDisposable
{
    // Valve openvr_capi.h v1.2.10. GetEyeToHeadTransform returns a blittable matrix by value.
    [StructLayout(LayoutKind.Sequential)]
    private struct Matrix34
    {
        public float A, B, C, D, E, F, G, H, I, J, K, L;
        public float[] Values() => new[] { A, B, C, D, E, F, G, H, I, J, K, L };
    }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate Matrix34 GetEyePose(int eye);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void GetProjection(int eye, out float l, out float r, out float t, out float b);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetMirror(int eye, IntPtr device, out IntPtr view);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void ReleaseMirror(IntPtr view);

    [StructLayout(LayoutKind.Sequential)]
    private struct TextureDesc
    {
        public int Width, Height, Mips, Array, Format, Samples, Quality, Usage, Bind, Cpu, Misc;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Box
    {
        public int Left, Top, Front, Right, Bottom, Back;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Mapped
    {
        public IntPtr Data;
        public int Pitch, DepthPitch;
    }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void GetObject(IntPtr self, out IntPtr value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void GetDesc(IntPtr self, out TextureDesc desc);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateTexture(IntPtr self, ref TextureDesc desc, IntPtr initial, out IntPtr texture);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void CopyRegion(IntPtr self, IntPtr dst, int sub, int x, int y, int z,
        IntPtr src, int sourceSub, ref Box box);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void Flush(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int Map(IntPtr self, IntPtr resource, int sub, int mode, int flags, out Mapped mapped);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void Unmap(IntPtr self, IntPtr resource, int sub);

    private static T Function<T>(IntPtr table, int index) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(table, index * IntPtr.Size));
    private static T Method<T>(IntPtr obj, int index) where T : Delegate =>
        Function<T>(Marshal.ReadIntPtr(obj), index);

    private sealed class Source
    {
        public StereoEye Eye = new();
        public IntPtr Mirror, Texture, Staging;
        public Box Crop;
        public int FullW,FullH;
        public float X0,Y0,StepX,StepY;
        public bool Swizzle, Ready;
    }

    private readonly Source a = new(), b = new();
    private IntPtr device, context;
    private readonly ReleaseMirror release;
    private readonly CopyRegion copy;
    private readonly Flush flush;
    private readonly Map map;
    private readonly Unmap unmap;
    private bool pending;
    private string failure;

    readonly int limit;
    internal StereoCapture(int outputAdapter,GpuTexture shared=null)
    {
        limit=shared==null?1200:448;
        try
        {
            var system = Vr.StereoInterface("IVRSystem_019");
            var compositor = Vr.StereoInterface("IVRCompositor_022");
            var project = Function<GetProjection>(system, 2);
            var pose = Function<GetEyePose>(system, 4);
            var acquire = Function<GetMirror>(compositor, 33);
            release = Function<ReleaseMirror>(compositor, 34);

            // Reuse MixMic's adapter selection on a dedicated device. GetDevice and
            // GetImmediateContext both AddRef, so the tiny bootstrap texture can go.
            using (var bootstrap = shared==null?new GpuTexture(8, 8, outputAdapter, null):null)
            {
                IntPtr texture = (shared??bootstrap).Handle;
                if (texture == IntPtr.Zero) throw new InvalidOperationException("D3D11");
                Method<GetObject>(texture, 3)(texture, out device);
            }
            Method<GetObject>(device, 40)(device, out context);
            copy = Method<CopyRegion>(context, 46);
            flush = Method<Flush>(context, 111);
            map = Method<Map>(context, 14);
            unmap = Method<Unmap>(context, 15);
            Open(a, 0, project, pose, acquire);
            Open(b, 1, project, pose, acquire);
            float ipd = b.Eye.EyeToHead[3] - a.Eye.EyeToHead[3];
            if (!(ipd > .03f && ipd < .1f))
                throw new InvalidOperationException(L.T("Écart des yeux invalide", "Invalid eye separation"));
        }
        catch (Exception ex)
        {
            failure = ex.Message;
            Dispose();
        }
    }

    private void Open(Source s, int index, GetProjection project, GetEyePose pose, GetMirror acquire)
    {
        var eye = s.Eye;
        eye.EyeToHead = pose(index).Values();
        // Valve's pfTop denotes the lower (-Y) plane, pfBottom the upper (+Y) plane.
        project(index, out float l, out float r, out float lower, out float upper);
        if (!Pose.IsRigid(eye.EyeToHead) || !(l < 0 && r > 0 && lower < 0 && upper > 0 &&
                                             r - l < 50 && upper - lower < 50))
            throw new InvalidOperationException(L.T("Projection VR invalide", "Invalid VR projection"));

        int result = acquire(index, device, out IntPtr view);
        if (result != 0 || view == IntPtr.Zero)
            throw new InvalidOperationException("GetMirrorTextureD3D11 (" + result + ")");
        s.Mirror = view;
        Method<GetObject>(view, 7)(view, out IntPtr resource); // ID3D11View::GetResource
        if (resource == IntPtr.Zero) throw new InvalidOperationException("ID3D11View");
        try
        {
            var iid = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); // ID3D11Texture2D
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(resource, ref iid, out s.Texture));
        }
        finally { Marshal.Release(resource); }
        Method<GetDesc>(s.Texture, 10)(s.Texture, out TextureDesc desc);
        // DXGI R8G8B8A8 or B8G8R8A8/B8G8R8X8 (including typeless and sRGB).
        s.Swizzle = desc.Format is 87 or 88 or 90 or 91 or 92 or 93;
        if ((!s.Swizzle && desc.Format is not (27 or 28 or 29)) || desc.Samples != 1 ||
            desc.Array != 1 || desc.Mips != 1 || desc.Width < 128 || desc.Height < 128)
            throw new InvalidOperationException(L.T("Format miroir incompatible", "Unsupported mirror format")
                + " (DXGI " + desc.Format + ", " + desc.Width + "×" + desc.Height + ")");

        // Copy only the central region at native resolution. Recompute the signed
        // edge tangents so neither asymmetric frusta nor integer rounding shifts rays.
        s.FullW=desc.Width;s.FullH=desc.Height;
        s.X0=l;s.Y0=-upper;s.StepX=(r-l)/desc.Width;s.StepY=(upper-lower)/desc.Height;
        eye.Width = Math.Min(limit, desc.Width);
        eye.Height = Math.Min(limit, desc.Height);
        int x = Start(desc.Width, eye.Width, -l / (r - l));
        int y = Start(desc.Height, eye.Height, upper / (upper - lower));
        s.Crop = new Box { Left=x, Top=y, Right=x+eye.Width, Bottom=y+eye.Height, Back=1 };
        eye.Left = l + x * (r - l) / desc.Width;
        eye.Right = l + s.Crop.Right * (r - l) / desc.Width;
        eye.Top = -upper + y * (upper - lower) / desc.Height;
        eye.Bottom = -upper + s.Crop.Bottom * (upper - lower) / desc.Height;
        eye.Rgba = new byte[eye.Width * eye.Height * 4];
        var staging = new TextureDesc { Width=eye.Width, Height=eye.Height, Format=desc.Format,
            Mips=1, Array=1, Samples=1, Usage=3, Cpu=0x20000 }; // STAGING, CPU_ACCESS_READ
        Marshal.ThrowExceptionForHR(Method<CreateTexture>(device, 5)(device, ref staging, IntPtr.Zero, out s.Staging));
    }

    internal void CenterOn(float[] dial)
    {
        if(pending || failure!=null)return;
        Move(a,dial);Move(b,dial);
    }
    static void Move(Source s,float[] dial)
    {
        var e=s.Eye;
        var p=Pose.Mul(Pose.Inverse(e.EyeToHead),dial);
        if(p[11]>=-.1f)return;
        int x=Start(s.FullW,e.Width,(-p[3]/p[11]-s.X0)/(s.StepX*s.FullW));
        int y=Start(s.FullH,e.Height,(p[7]/p[11]-s.Y0)/(s.StepY*s.FullH));
        s.Crop=new Box{Left=x,Top=y,Right=x+e.Width,Bottom=y+e.Height,Back=1};
        e.Left=s.X0+x*s.StepX;e.Right=e.Left+e.Width*s.StepX;
        e.Top=s.Y0+y*s.StepY;e.Bottom=e.Top+e.Height*s.StepY;
    }
    private static int Start(int size, int span, float center) =>
        Math.Max(0, Math.Min(size - span, (int)Math.Round(center * size - span * .5)));

    // false / null error means retry on the next VR tick, without advancing the pose
    // paired with this request. Images belong to this object until the next request.
    internal bool TryRead(out StereoEye left, out StereoEye right, out string error)
    {
        left = right = null;
        error = failure;
        if (error != null) return false;
        try
        {
            if (!pending)
            {
                a.Ready = b.Ready = false;
                // This timestamp marks copy submission, not the game's render time.
                a.Eye.SampleTicks = b.Eye.SampleTicks = Stopwatch.GetTimestamp();
                copy(context, a.Staging, 0, 0, 0, 0, a.Texture, 0, ref a.Crop);
                copy(context, b.Staging, 0, 0, 0, 0, b.Texture, 0, ref b.Crop);
                flush(context);
                pending = true;
                return false;
            }
            if (Stopwatch.GetTimestamp() - a.Eye.SampleTicks > Stopwatch.Frequency / 2)
                throw new TimeoutException(L.T("Lecture du miroir trop lente", "Mirror readback timed out"));
            if (!Read(a) || !Read(b)) return false;
            pending = false;
            left = a.Eye;
            right = b.Eye;
            return true;
        }
        catch (Exception ex)
        {
            error = failure = ex.Message;
            Dispose();
            return false;
        }
    }

    private unsafe bool Read(Source s)
    {
        if (s.Ready) return true;
        int hr = map(context, s.Staging, 0, 1, 0x100000, out Mapped m); // READ | DO_NOT_WAIT
        if (hr == unchecked((int)0x887A000A)) return false; // DXGI_ERROR_WAS_STILL_DRAWING
        Marshal.ThrowExceptionForHR(hr);
        try
        {
            int row = s.Eye.Width * 4;
            if (m.Data == IntPtr.Zero || m.Pitch < row) throw new InvalidOperationException("D3D11 Map");
            fixed (byte* pixels = s.Eye.Rgba)
            {
                for (int y = 0; y < s.Eye.Height; y++)
                {
                    uint* src = (uint*)((byte*)m.Data + y * m.Pitch);
                    uint* dst = (uint*)(pixels + y * row);
                    if (!s.Swizzle) Buffer.MemoryCopy(src, dst, row, row);
                    else for (int x = 0; x < s.Eye.Width; x++)
                    {
                        uint c = src[x];
                        dst[x] = 0xff000000 | (c & 0x0000ff00) | ((c & 255) << 16) | ((c >> 16) & 255);
                    }
                }
            }
        }
        finally { unmap(context, s.Staging, 0); }
        s.Ready = true;
        return true;
    }

    private static void Drop(ref IntPtr p)
    {
        if (p != IntPtr.Zero) Marshal.Release(p);
        p = IntPtr.Zero;
    }
    private void Close(Source s)
    {
        Drop(ref s.Staging);
        Drop(ref s.Texture);
        if (s.Mirror != IntPtr.Zero) release(s.Mirror); // Runtime-owned SRV
        s.Mirror = IntPtr.Zero;
        // A detector may still be reading a submitted pair after cancellation.
        // Never mutate its buffers here. They are never saved or shared externally.
        s.Eye = null;
    }
    public void Dispose()
    {
        failure ??= "StereoCapture closed";
        Close(a);
        Close(b);
        Drop(ref context);
        Drop(ref device);
    }
}
