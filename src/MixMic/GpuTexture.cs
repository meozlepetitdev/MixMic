using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MixMic;

internal class GpuTexture : IDisposable
{
	private struct Desc
	{
		public int Width;

		public int Height;

		public int Mips;

		public int Array;

		public int Format;

		public int Samples;

		public int Quality;

		public int Usage;

		public int Bind;

		public int Cpu;

		public int Misc;
	}

	private struct Box
	{
		public int Left;

		public int Top;

		public int Front;

		public int Right;

		public int Bottom;

		public int Back;
	}

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DCreateTex(IntPtr self, ref Desc d, IntPtr init, out IntPtr tex);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void DUpdate(IntPtr self, IntPtr res, int sub, ref Box box, IntPtr data, int row, int depth);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void DFlush(IntPtr self);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DEnumAdapters(IntPtr self, uint index, out IntPtr adapter);

	private IntPtr device;

	private IntPtr context;

	private IntPtr texture;

	private readonly DUpdate update;

	private readonly DFlush flush;

	public IntPtr Handle => texture;

	[DllImport("d3d11.dll")]
	private static extern int D3D11CreateDevice(IntPtr adapter, int driver, IntPtr sw, int flags, IntPtr levels, int nLevels, int sdk, out IntPtr device, out int level, out IntPtr context);

	[DllImport("dxgi.dll", ExactSpelling = true)]
	private static extern int CreateDXGIFactory(ref Guid iid, out IntPtr factory);

	private static T Method<T>(IntPtr obj, int slot) where T : class
	{
		return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size), typeof(T));
	}

	private static IntPtr OpenAdapter(int index)
	{
		if (index < 0) return IntPtr.Zero;
		Guid factoryId = new Guid("7b7166ec-21c7-44ae-b21a-c9ae321ae369"); // IDXGIFactory
		if (CreateDXGIFactory(ref factoryId, out IntPtr factory) < 0) return IntPtr.Zero;
		try
		{
			int result = Method<DEnumAdapters>(factory, 7)(factory, (uint)index, out IntPtr adapter);
			return result >= 0 ? adapter : IntPtr.Zero;
		}
		finally
		{
			Marshal.Release(factory);
		}
	}

	public GpuTexture(int width, int height, int adapterIndex, GpuTexture other)
	{
		try
		{
			if (other != null)
			{
				device = other.device;
				context = other.context;
				Marshal.AddRef(device);
				Marshal.AddRef(context);
			}
			else
			{
				IntPtr adapter = OpenAdapter(adapterIndex);
				try
				{
					// With an enumerated adapter, D3D_DRIVER_TYPE_UNKNOWN is required.
					int driver = adapter == IntPtr.Zero ? 1 : 0;
					Marshal.ThrowExceptionForHR(D3D11CreateDevice(adapter, driver, IntPtr.Zero, 40, IntPtr.Zero,
						0, 7, out device, out _, out context));
				}
				finally
				{
					if (adapter != IntPtr.Zero) Marshal.Release(adapter);
				}
			}

			Desc desc = new Desc
			{
				Width = width,
				Height = height,
				Mips = 1,
				Array = 1,
				Format = 87, // DXGI_FORMAT_B8G8R8A8_UNORM, matching GDI+ on Windows
				Samples = 1,
				Quality = 0,
				Usage = 0, // D3D11_USAGE_DEFAULT
				Bind = 40, // SHADER_RESOURCE | RENDER_TARGET
				Cpu = 0,
				Misc = 2 // D3D11_RESOURCE_MISC_SHARED
			};
			Marshal.ThrowExceptionForHR(Method<DCreateTex>(device, 5)(device, ref desc, IntPtr.Zero, out texture));
			update = Method<DUpdate>(context, 48);
			flush = Method<DFlush>(context, 111);
		}
		catch
		{
			Dispose();
			throw;
		}
	}

	public void Upload(Bitmap b, Rectangle r)
	{
		BitmapData bitmapData = b.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		Box box = default;
		box.Left = r.Left;
		box.Top = r.Top;
		box.Front = 0;
		box.Right = r.Right;
		box.Bottom = r.Bottom;
		box.Back = 1;
		try
		{
			update(context, texture, 0, ref box, bitmapData.Scan0, bitmapData.Stride, 0);
		}
		finally
		{
			b.UnlockBits(bitmapData);
		}
	}

	public void Flush() => flush(context);

	public void Dispose()
	{
		if (texture != IntPtr.Zero)
		{
			Marshal.Release(texture);
		}
		if (context != IntPtr.Zero)
		{
			Marshal.Release(context);
		}
		if (device != IntPtr.Zero)
		{
			Marshal.Release(device);
		}
		texture = (context = (device = IntPtr.Zero));
	}
}
