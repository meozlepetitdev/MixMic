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

	private IntPtr device;

	private IntPtr context;

	private IntPtr texture;

	private readonly DUpdate update;

	private readonly DFlush flush;

	public IntPtr Handle => texture;

	[DllImport("d3d11.dll")]
	private static extern int D3D11CreateDevice(IntPtr adapter, int driver, IntPtr sw, int flags, IntPtr levels, int nLevels, int sdk, out IntPtr device, out int level, out IntPtr context);

	private static T Method<T>(IntPtr obj, int slot) where T : class
	{
		return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size), typeof(T));
	}

	public GpuTexture(int w, int h)
	{
		Marshal.ThrowExceptionForHR(D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 40, IntPtr.Zero, 0, 7, out device, out var _, out context));
		Desc d = default;
		d.Width = w;
		d.Height = h;
		d.Mips = (d.Array = (d.Samples = 1));
		d.Format = 87;
		d.Bind = 40;
		d.Misc = 2;
		int num = Method<DCreateTex>(device, 5)(device, ref d, IntPtr.Zero, out texture);
		if (num < 0)
		{
			Dispose();
			Marshal.ThrowExceptionForHR(num);
		}
		update = Method<DUpdate>(context, 48);
		flush = Method<DFlush>(context, 111);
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
		flush(context);
	}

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
