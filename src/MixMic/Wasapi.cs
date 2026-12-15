using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MixMic;

internal static class Wasapi
{
	public const int Loopback = 131072;

	public const int Event = 262144;

	public const int SrcQuality = 134217728;

	public const int AutoConvert = int.MinValue;

	private static Guid iidClient = new Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");

	[DllImport("Mmdevapi.dll", ExactSpelling = true, PreserveSig = false)]
	private static extern void ActivateAudioInterfaceAsync([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid iid, ref PropVariant prms, IActivateAudioInterfaceCompletionHandler handler, out IActivateAudioInterfaceAsyncOperation op);

	[DllImport("ole32.dll")]
	private static extern int PropVariantClear(ref PropVariant v);

	public static IMMDevice Find(int flow, string nameContains)
	{
		IMMDeviceEnumerator iMMDeviceEnumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
		iMMDeviceEnumerator.EnumAudioEndpoints(flow, 1, out var devices);
		devices.GetCount(out var count);
		for (int i = 0; i < count; i++)
		{
			devices.Item(i, out var device);
			if (Name(device).IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return device;
			}
		}
		return null;
	}

	public static List<IMMDevice> All(int flow)
	{
		List<IMMDevice> list = new List<IMMDevice>();
		IMMDeviceEnumerator iMMDeviceEnumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
		iMMDeviceEnumerator.EnumAudioEndpoints(flow, 1, out var devices);
		devices.GetCount(out var count);
		for (int i = 0; i < count; i++)
		{
			devices.Item(i, out var device);
			list.Add(device);
		}
		return list;
	}

	public static string DefaultOutput(out bool bluetooth)
	{
		bluetooth = false;
		try
		{
			IMMDeviceEnumerator iMMDeviceEnumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
			iMMDeviceEnumerator.GetDefaultAudioEndpoint(0, 0, out var device);
			device.OpenPropertyStore(0, out var store);
			PropKey key = new PropKey
			{
				fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),
				pid = 24
			};
			store.GetValue(ref key, out var v);
			bluetooth = ((v.vt == 31) ? Marshal.PtrToStringUni(v.ptr) : "")?.StartsWith("BTH", StringComparison.OrdinalIgnoreCase) ?? false;
			return Name(device);
		}
		catch (COMException)
		{
			return "";
		}
	}

	public static string Name(IMMDevice d)
	{
		d.OpenPropertyStore(0, out var store);
		PropKey key = new PropKey
		{
			fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),
			pid = 14
		};
		store.GetValue(ref key, out var v);
		string text = ((v.vt == 31) ? Marshal.PtrToStringUni(v.ptr) : "");
		PropVariantClear(ref v);
		return text ?? "";
	}

	public static IAudioClient Client(IMMDevice d)
	{
		if (d == null)
		{
			throw new Exception(L.T("Périphérique introuvable", "Device not found"));
		}
		d.Activate(ref iidClient, 23, IntPtr.Zero, out var obj);
		return (IAudioClient)obj;
	}

	public static IAudioClient ProcessClient(int pid)
	{
		IntPtr intPtr = Marshal.AllocHGlobal(12);
		try
		{
			Marshal.WriteInt32(intPtr, 0, 1);
			Marshal.WriteInt32(intPtr, 4, pid);
			Marshal.WriteInt32(intPtr, 8, 0);
			PropVariant prms = new PropVariant
			{
				vt = 65,
				blobSize = 12,
				blobData = intPtr
			};
			ActivationHandler activationHandler = new ActivationHandler();
			ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref iidClient, ref prms, activationHandler, out var op);
			if (!activationHandler.Done.WaitOne(5000))
			{
				throw new TimeoutException(L.T("Activation de la capture trop longue", "Capture took too long to start"));
			}
			op.GetActivateResult(out var hr, out var obj);
			Marshal.ThrowExceptionForHR(hr);
			return (IAudioClient)obj;
		}
		finally
		{
			Marshal.FreeHGlobal(intPtr);
		}
	}

	public static T Service<T>(IAudioClient c)
	{
		Guid iid = typeof(T).GUID;
		c.GetService(ref iid, out var svc);
		return (T)svc;
	}
}
