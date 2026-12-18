using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace MixMic;

internal sealed class VrDeviceStatus
{
	public string Name;
	public int Battery;
	public bool Charging;
	public bool IsHeadset;

	public VrDeviceStatus(string name, int battery = -1, bool charging = false, bool isHeadset = false)
	{
		Name = name;
		Battery = battery;
		Charging = charging;
		IsHeadset = isHeadset;
	}
}

internal class Vr
{
	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DDeviceClass(uint device);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	[return: MarshalAs(UnmanagedType.I1)]
	private delegate bool DConnected(uint device);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DControllerRole(uint device);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate float DFloatProperty(uint device, int property, ref int error);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	[return: MarshalAs(UnmanagedType.I1)]
	private delegate bool DBoolProperty(uint device, int property, ref int error);

	private DDeviceClass deviceClass;
	private DConnected deviceConnected;
	private DControllerRole controllerRole;
	private DFloatProperty floatProperty;
	private DBoolProperty boolProperty;
	private long lastBatteryTick;
	public volatile VrDeviceStatus[] Devices = Array.Empty<VrDeviceStatus>();
	private WristPlacement appliedPlacement;
	private float[] wristTransform = Pose.WristFromController;
	private float wristScale = 1f;
	[UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
	private delegate uint DInit(ref int err, int type, string info);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate void DShutdown();

	[UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
	private delegate IntPtr DGeneric(string name, ref int err);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
	[return: MarshalAs(UnmanagedType.I1)]
	private delegate bool DValid(string name);

	[UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
	private delegate int DCreate(string key, string name, ref ulong main, ref ulong thumb);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DDestroy(ulong h);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DWidth(ulong h, float m);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	[return: MarshalAs(UnmanagedType.I1)]
	private delegate bool DVisible(ulong h);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	[return: MarshalAs(UnmanagedType.I1)]
	private delegate bool DPollOverlay(ulong h, IntPtr ev, uint size);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DInput(ulong h, int method);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DScale(ulong h, ref Vec2 v);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DRaw(ulong h, IntPtr data, uint w, uint hgt, uint bpp);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	[return: MarshalAs(UnmanagedType.I1)]
	private delegate bool DPoll(IntPtr ev, uint size);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void DAckQuit();

	[UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
	private delegate int DAddManifest(IntPtr utf8Path, [MarshalAs(UnmanagedType.I1)] bool temp);

	[UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
	private delegate int DSetAuto(string key, [MarshalAs(UnmanagedType.I1)] bool on);

	[UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
	[return: MarshalAs(UnmanagedType.I1)]
	private delegate bool DGetAuto(string key);

	private struct Vec2
	{
		public float x;

		public float y;
	}

	private struct Tex
	{
		public IntPtr handle;

		public int type;

		public int colorSpace;
	}

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DTexture(ulong h, ref Tex t);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void DHaptic(uint device, uint axis, ushort us);

	[UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
	private delegate int DCreateOverlay(string key, string name, ref ulong h);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DAlpha(ulong h, float a);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DRelative(ulong h, uint device, float[] m);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void DPoses(int origin, float predict, IntPtr poses, uint count);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate uint DRole(int role);

	private const string Key = "local.mixmic";

	private const string OverlayVersion = "IVROverlay_019";

	private const string SystemVersion = "IVRSystem_019";

	private const string AppsVersion = "IVRApplications_006";

	private const int PoseSize = 80;

	private const int MaxDevices = 64;

	private DHaptic haptic;

	private int pointerDevice = -1;

	private static IntPtr lib;

	private DShutdown shutdown;

	private DPollOverlay pollOverlay;

	private DPoll poll;

	private DAckQuit ackQuit;

	private DRaw setRaw;

	private DVisible visible;

	private DDestroy destroy;

	private DAddManifest addManifest;

	private DSetAuto setAuto;

	private DGetAuto getAuto;

	private DTexture setTexture;

	private GpuTexture gpu;

	private ulong main;

	private ulong thumb;

	private readonly IntPtr ev = Marshal.AllocHGlobal(256);

	public string Status = L.T("SteamVR arrêté", "SteamVR not running");

	public static bool Disabled = false;

	private bool gpuFailed;

	private DateTime lastSeen;

	private DCreateOverlay createOverlay;

	private DAlpha alpha;

	private DWidth setWidth;

	private DRelative relative;

	private DDestroy show;

	private DDestroy hide;

	private DInput setInput;

	private DScale setScale;

	private DPoses poses;

	private DRole role;

	private readonly IntPtr poseBuf = Marshal.AllocHGlobal(5120);

	private readonly float[] headsetPose = new float[12];
	private readonly float[] watchPose = new float[12];
	private readonly float[] pointerPose = new float[12];
	private byte[] rawScratch;
	private byte[] watchScratch;

	private ulong wrist;

	private uint wristDevice = uint.MaxValue;

	private int wristHand;

	private float wristAlpha;

	private bool wristShown;

	private bool wristFacing;

	private long lastWristTick;

	private long lastTrackingTick;

	private long facingChangeTick;

	private bool facingCandidate;

	private bool armed = true;

	private string laserHover = "";

	private DateTime pressedAt;

	private WristView view;

	public bool Connected { get; private set; }

	public bool IsVisible
	{
		get
		{
			if (Connected)
			{
				return visible(main);
			}
			return false;
		}
	}

	public bool WristShown
	{
		get
		{
			if (Connected)
			{
				return wristShown;
			}
			return false;
		}
	}

	public bool AutoLaunch
	{
		get
		{
			if (Connected)
			{
				return getAuto("local.mixmic");
			}
			return false;
		}
	}

	public event Action Quit;

	public event Action<Point, bool> Pointer;

	public event Action PointerUp;

	public event Action PointerLeave;

	public event Action Shown;

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern IntPtr LoadLibrary(string p);

	[DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
	private static extern IntPtr GetProcAddress(IntPtr m, string n);

	public void Tick()
	{
		if (Connected && pointerDevice > 0 && pointerDevice < 64)
		{
			haptic((uint)pointerDevice, 0u, 700);
		}
	}

	public static string RuntimeDll()
	{
		string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "openvr\\openvrpaths.vrpath");
		if (!File.Exists(path))
		{
			return null;
		}
		Match match = Regex.Match(File.ReadAllText(path), "\"runtime\"\\s*:\\s*\\[\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
		if (!match.Success)
		{
			return null;
		}
		string text = Path.Combine(match.Groups[1].Value.Replace("\\\\", "\\").Replace("\\/", "/"), "bin\\win64\\openvr_api.dll");
		if (!File.Exists(text))
		{
			return null;
		}
		return text;
	}

	private static T Export<T>(string name) where T : class
	{
		IntPtr procAddress = GetProcAddress(lib, name);
		if (procAddress == IntPtr.Zero)
		{
			throw new Exception("openvr_api : " + name + " absent");
		}
		return (T)(object)Marshal.GetDelegateForFunctionPointer(procAddress, typeof(T));
	}

	private static T Fn<T>(IntPtr table, int index) where T : class
	{
		return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(table, index * IntPtr.Size), typeof(T));
	}

	private static void Load()
	{
		if (!(lib != IntPtr.Zero))
		{
			string text = RuntimeDll();
			if (text == null)
			{
				throw new Exception(L.T("SteamVR introuvable", "SteamVR not found"));
			}
			lib = LoadLibrary(text);
			if (lib == IntPtr.Zero)
			{
				throw new Exception(L.T("openvr_api.dll non chargée", "openvr_api.dll not loaded"));
			}
		}
	}

	public static bool ServerRunning()
	{
		Process[] processesByName = Process.GetProcessesByName("vrserver");
		Process[] array = processesByName;
		foreach (Process process in array)
		{
			process.Dispose();
		}
		return processesByName.Length > 0;
	}

	public static string CheckInterfaces()
	{
		Load();
		int err = 0;
		Export<DInit>("VR_InitInternal2")(ref err, 4, null);
		DValid dValid = Export<DValid>("VR_IsInterfaceVersionValid");
		string text = "init=" + err + " ";
		string[] array = new string[4] { "IVROverlay_019", "IVRSystem_019", "IVRApplications_006", "IVROverlay_999" };
		foreach (string text2 in array)
		{
			object obj = text;
			text = string.Concat(obj, text2, "=", dValid(text2), " ");
		}
		Export<DShutdown>("VR_ShutdownInternal")();
		return text;
	}

	public void TryConnect()
	{
		if (Disabled || Connected)
		{
			return;
		}
		if (!ServerRunning())
		{
			Status = L.T("SteamVR arrêté", "SteamVR not running");
			return;
		}
		try
		{
			Load();
			DInit dInit = Export<DInit>("VR_InitInternal2");
			DGeneric dGeneric = Export<DGeneric>("VR_GetGenericInterface");
			shutdown = Export<DShutdown>("VR_ShutdownInternal");
			int err = 0;
			dInit(ref err, 3, null);
			if (err != 0)
			{
				Status = L.F("SteamVR pas prêt ({0})", "SteamVR not ready ({0})", err);
				return;
			}
			shutdown();
			dInit(ref err, 2, null);
			if (err != 0)
			{
				Status = L.F("Connexion SteamVR : erreur {0}", "SteamVR connection: error {0}", err);
				return;
			}
			try
			{
				IntPtr intPtr = dGeneric("FnTable:IVROverlay_019", ref err);
				IntPtr intPtr2 = dGeneric("FnTable:IVRSystem_019", ref err);
				IntPtr intPtr3 = dGeneric("FnTable:IVRApplications_006", ref err);
				if (intPtr == IntPtr.Zero || intPtr2 == IntPtr.Zero || intPtr3 == IntPtr.Zero)
				{
					throw new Exception(L.F("interface OpenVR absente ({0})", "OpenVR interface missing ({0})", err));
				}
				destroy = Fn<DDestroy>(intPtr, 2);
				visible = Fn<DVisible>(intPtr, 43);
				pollOverlay = Fn<DPollOverlay>(intPtr, 45);
				setRaw = Fn<DRaw>(intPtr, 60);
				setTexture = Fn<DTexture>(intPtr, 58);
				poll = Fn<DPoll>(intPtr2, 30);
				haptic = Fn<DHaptic>(intPtr2, 36);
				ackQuit = Fn<DAckQuit>(intPtr2, 45);
				addManifest = Fn<DAddManifest>(intPtr3, 0);
				setAuto = Fn<DSetAuto>(intPtr3, 17);
				getAuto = Fn<DGetAuto>(intPtr3, 18);
				createOverlay = Fn<DCreateOverlay>(intPtr, 1);
				alpha = Fn<DAlpha>(intPtr, 16);
				setWidth = Fn<DWidth>(intPtr, 22);
				relative = Fn<DRelative>(intPtr, 35);
				show = Fn<DDestroy>(intPtr, 41);
				hide = Fn<DDestroy>(intPtr, 42);
				setInput = Fn<DInput>(intPtr, 47);
				setScale = Fn<DScale>(intPtr, 49);
				poses = Fn<DPoses>(intPtr2, 11);
				role = Fn<DRole>(intPtr2, 18);
				deviceClass = Fn<DDeviceClass>(intPtr2, 20);
				deviceConnected = Fn<DConnected>(intPtr2, 21);
				controllerRole = Fn<DControllerRole>(intPtr2, 19);
				boolProperty = Fn<DBoolProperty>(intPtr2, 22);
				floatProperty = Fn<DFloatProperty>(intPtr2, 23);
				int num = Fn<DCreate>(intPtr, 65)("local.mixmic", "MixMic", ref main, ref thumb);
				if (num != 0)
				{
					throw new Exception(L.F("création du panneau : {0}", "panel creation: {0}", num));
				}
				Fn<DWidth>(intPtr, 22)(main, 2.583f);
				Fn<DInput>(intPtr, 47)(main, 1);
				Vec2 v = default;
				v.x = 1280f;
				v.y = 720f;
				Fn<DScale>(intPtr, 49)(main, ref v);
				Connected = true;
				Status = L.T("SteamVR connecté", "SteamVR connected");
				using Bitmap b = Panel.Icon(128, bar: true);
				Upload(thumb, b);
			}
			catch
			{
				shutdown();
				Connected = false;
				throw;
			}
		}
		catch (Exception ex)
		{
			Status = ex.Message;
		}
	}

	public void Draw(Bitmap b, Rectangle r)
	{
		if (!Connected || r.IsEmpty)
		{
			return;
		}
		lastSeen = DateTime.UtcNow;
		if (gpu == null && !gpuFailed)
		{
			try
			{
				gpu = new GpuTexture(b.Width, b.Height);
				r = new Rectangle(0, 0, b.Width, b.Height);
			}
			catch (Exception)
			{
				gpuFailed = true;
			}
		}
		if (gpu == null)
		{
			Upload(main, b);
			return;
		}
		gpu.Upload(b, r);
		Tex t = default;
		t.handle = gpu.Handle;
		t.type = 0;
		t.colorSpace = 1;
		if (setTexture(main, ref t) != 0)
		{
			gpu.Dispose();
			gpu = null;
			gpuFailed = true;
			Upload(main, b);
		}
	}

	public void Trim()
	{
		if ((DateTime.UtcNow - lastSeen).TotalSeconds > 30.0)
		{
			gpu?.Dispose();
			gpu = null;
			rawScratch = null;
		}
	}

	private bool Upload(ulong handle, Bitmap b)
	{
		int length = b.Width * b.Height * 4;
		ref byte[] scratch = ref (handle == wrist ? ref watchScratch : ref rawScratch);
		if (scratch == null || scratch.Length < length)
			scratch = new byte[length];
		byte[] array = scratch;
		BitmapData bitmapData = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			Marshal.Copy(bitmapData.Scan0, array, 0, length);
		}
		finally
		{
			b.UnlockBits(bitmapData);
		}
		for (int i = 0; i < length; i += 4)
		{
			byte b2 = array[i];
			array[i] = array[i + 2];
			array[i + 2] = b2;
		}
		GCHandle gCHandle = GCHandle.Alloc(array, GCHandleType.Pinned);
		try
		{
			return setRaw(handle, gCHandle.AddrOfPinnedObject(), (uint)b.Width, (uint)b.Height, 4u) == 0;
		}
		finally
		{
			gCHandle.Free();
		}
	}

	private float F(int off)
	{
		return BitConverter.ToSingle(BitConverter.GetBytes(Marshal.ReadInt32(ev, off)), 0);
	}

	public void Pump()
	{
		while (Connected && pollOverlay(main, ev, 64u))
		{
			int num = Marshal.ReadInt32(ev);
			pointerDevice = ((num == 300 || num == 301) ? Marshal.ReadInt32(ev, 4) : (-1));
			Point arg = new Point((int)F(16), 720 - (int)F(20));
			switch (num)
			{
			case 301:
				if (Pointer != null)
				{
					Pointer(arg, arg2: true);
				}
				continue;
			case 300:
				if (Pointer != null)
				{
					Pointer(arg, arg2: false);
				}
				continue;
			case 302:
				if (PointerUp != null)
				{
					PointerUp();
				}
				continue;
			case 304:
				if (PointerLeave != null)
				{
					PointerLeave();
					continue;
				}
				break;
			}
			if (num == 500 && Shown != null)
			{
				Shown();
			}
		}
		pointerDevice = -1;
		while (Connected && poll(ev, 64u))
		{
			if (Marshal.ReadInt32(ev) == 700)
			{
				if (Quit != null)
				{
					Quit();
				}
				ackQuit();
				Close();
			}
		}
	}

	public void Close()
	{
		if (Connected)
		{
			Connected = false;
			Devices = Array.Empty<VrDeviceStatus>();
			lastBatteryTick = 0;
			appliedPlacement = null;
			Status = L.T("SteamVR arrêté", "SteamVR not running");
			if (wrist != 0)
			{
				destroy(wrist);
				wrist = 0uL;
			}
			watchScratch = rawScratch = null;
			destroy(main);
			shutdown();
			if (gpu != null)
			{
				gpu.Dispose();
				gpu = null;
			}
		}
	}

	private float[] PoseOf(uint device, float[] array)
	{
		if (device >= 64)
		{
			return null;
		}
		int num = (int)(device * 80);
		if (Marshal.ReadByte(poseBuf, num + 76) == 0)
		{
			return null;
		}
		Marshal.Copy(IntPtr.Add(poseBuf, num), array, 0, array.Length);
		return array;
	}

	private void HideWrist()
	{
		if (wristShown)
		{
			hide(wrist);
			wristShown = false;
		}
		wristAlpha = 0f;
	}

	private void UpdateWristVisibility(bool tracked, bool facing)
	{
		long now = Stopwatch.GetTimestamp();
		double dt = lastWristTick == 0 ? 0.045 : Math.Min(0.1, (now - lastWristTick) / (double)Stopwatch.Frequency);
		lastWristTick = now;
		if (tracked) lastTrackingTick = now;
		bool recent = lastTrackingTick != 0 && (now - lastTrackingTick) / (double)Stopwatch.Frequency < 0.35;
		// Brief tracking gaps should not hide and re-create the overlay.
		bool desired = tracked ? facing : (recent && wristFacing);
		if (desired != facingCandidate)
		{
			facingCandidate = desired;
			facingChangeTick = now;
		}
		if (desired != wristFacing && (now - facingChangeTick) / (double)Stopwatch.Frequency >= (desired ? 0.12 : 0.22))
			wristFacing = desired;
		float step = Settings.ReduceMotion ? 1f : (float)(dt / 0.18);
		wristAlpha = wristFacing ? Math.Min(1f, wristAlpha + step) : Math.Max(0f, wristAlpha - step);
	}

	private void UpdateDevices()
	{
		long now = Stopwatch.GetTimestamp();
		if (lastBatteryTick != 0 && (now - lastBatteryTick) / (double)Stopwatch.Frequency < 5.0) return;
		lastBatteryTick = now;
		List<VrDeviceStatus> result = new List<VrDeviceStatus>();
		int tracker = 0, controller = 0;
		for (uint i = 0; i < 64; i++)
		{
			if (!deviceConnected(i)) continue;
			int type = deviceClass(i);
			string name;
			if (type == 1) name = L.T("Casque", "Headset");
			else if (type == 2)
			{
				int r = controllerRole(i);
				controller++;
				name = r == 1 ? L.T("Manette gauche", "Left controller") :
					r == 2 ? L.T("Manette droite", "Right controller") : L.T("Manette ", "Controller ") + controller;
			}
			else if (type == 3) name = L.T("Tracker ", "Tracker ") + (++tracker);
			else continue;
			int error = 0, battery = -1;
			bool charging = false;
			// Drivers may omit battery support or return an error for individual properties.
			bool provides = boolProperty(i, 1026, ref error);
			if (provides || error != 0)
			{
				error = 0;
				float level = floatProperty(i, 1012, ref error);
				if (error == 0 && !float.IsNaN(level) && level >= 0f && level <= 1f)
					battery = (int)Math.Round(level * 100f);
				error = 0;
				bool isCharging = boolProperty(i, 1011, ref error);
				charging = error == 0 && isCharging;
			}
			result.Add(new VrDeviceStatus(name, battery, charging, type == 1));
		}
		VrDeviceStatus[] old = Devices;
		bool same = old.Length == result.Count;
		for (int i = 0; same && i < old.Length; i++)
			same = old[i].Name == result[i].Name && old[i].Battery == result[i].Battery &&
				old[i].Charging == result[i].Charging && old[i].IsHeadset == result[i].IsHeadset;
		if (!same) Devices = result.ToArray();
	}

	public void UpdateWrist(int hand, WristView v)
	{
		if (!Connected)
		{
			return;
		}
		UpdateDevices();
		v.Devices = Devices;
		if (hand == 0)
		{
			if (wrist != 0)
			{
				destroy(wrist);
				wrist = 0uL;
				wristShown = false;
				wristAlpha = 0f;
				wristDevice = uint.MaxValue;
				watchScratch = null;
				view = null;
				wristFacing = facingCandidate = false;
				lastWristTick = lastTrackingTick = facingChangeTick = 0;
			}
			return;
		}
		if (wrist == 0)
		{
			ulong h = 0uL;
			if (createOverlay("local.mixmic.wrist", L.T("MixMic au poignet", "MixMic wrist"), ref h) != 0)
			{
				return;
			}
			wrist = h;
			appliedPlacement = null;
			wristDevice = uint.MaxValue;
			wristShown = false;
			wristAlpha = 0f;
			view = null;
			wristFacing = facingCandidate = false;
			lastWristTick = lastTrackingTick = facingChangeTick = 0;
			alpha(wrist, 0f);
			setWidth(wrist, WristView.WidthMeters);
			setInput(wrist, 1);
			Vec2 v2 = default;
			v2.x = WristView.W;
			v2.y = WristView.H;
			setScale(wrist, ref v2);
		}
		WristPlacement placement = v.CalibrationPlacement ?? (hand == 1 ? Settings.WristLeft : Settings.WristRight) ?? WristPlacement.Default;
		if (appliedPlacement == null || !appliedPlacement.Matches(placement) || wristHand != hand)
		{
			appliedPlacement = placement.Copy();
			wristTransform = Pose.Placement(appliedPlacement);
			wristScale = Pose.EffectiveScale(appliedPlacement);
			setWidth(wrist, WristView.WidthMeters * wristScale);
			wristDevice = uint.MaxValue;
		}
		uint num = role((hand == 1) ? 1 : 2);
		uint num2 = role((hand != 1) ? 1 : 2);
		if (num < 64 && (num != wristDevice || hand != wristHand))
		{
			if (relative(wrist, num, wristTransform) == 0)
			{
				wristDevice = num;
				wristHand = hand;
			}
		}
		poses(1, 0f, poseBuf, 64u);
		float[] array = PoseOf(0u, headsetPose);
		float[] array2 = PoseOf(num, watchPose);
		bool tracked = array != null && array2 != null && wristDevice == num;
		bool flag = false;
		if (tracked)
		{
			float num3 = Pose.Facing(array2, array, wristTransform, out float distance);
			// Different enter and exit thresholds avoid flicker near the edge.
			flag = num3 > (wristFacing ? 0.43f : 0.58f) && distance < (wristFacing ? 0.95f : 0.88f);
			if (v.Adjusting && distance < 1f) flag = true;
		}
		UpdateWristVisibility(tracked, flag);
		string text = "";
		float[] array3 = tracked && wristFacing && flag ? PoseOf(num2, pointerPose) : null;
		if (tracked && wristFacing && flag && array3 != null)
		{
			float[] array4 = Pose.ToPanel(array2, Pose.Tip(array3), wristTransform);
			float num4 = array4[2];
			string text2 = v.At(Pose.Pixel(array4, wristScale));
			if (num4 < 0.05f && num4 > -0.04f)
			{
				text = text2;
			}
			if (num4 > 0.02f)
			{
				armed = true;
			}
			if (armed && num4 <= 0.006f && num4 > -0.04f && text2 != "")
			{
				armed = false;
				v.Click(text2);
				v.Pressed = text2;
				pressedAt = DateTime.UtcNow;
				if (num2 < 64)
				{
					haptic(num2, 0u, 2500);
				}
			}
		}
		while (pollOverlay(wrist, ev, 64u))
		{
			int num5 = Marshal.ReadInt32(ev);
			PointF p = new PointF(F(16), WristView.H - F(20));
			switch (num5)
			{
			case 300:
				laserHover = v.At(p);
				break;
			case 301:
			{
				string text3 = v.At(p);
				if (text3 != "")
				{
					v.Click(text3);
					v.Pressed = text3;
					pressedAt = DateTime.UtcNow;
				}
				break;
			}
			case 304:
				laserHover = "";
				break;
			}
		}
		if (v.Pressed != "" && (DateTime.UtcNow - pressedAt).TotalMilliseconds > 200.0)
		{
			v.Pressed = "";
		}
		v.Hover = ((text != "") ? text : laserHover);
		if (wristAlpha <= 0f)
		{
			HideWrist();
			return;
		}
		if (v.Render() || view != v)
		{
			if (!Upload(wrist, v.Image))
			{
				view = null;
				return;
			}
			view = v;
		}
		alpha(wrist, wristAlpha);
		if (!wristShown)
		{
			wristShown = show(wrist) == 0;
		}
	}

	public void SetAutoLaunch(bool on)
	{
		if (!Connected)
		{
			return;
		}
		string location = Assembly.GetExecutingAssembly().Location;
		string text = Path.Combine(Settings.Dir, "mixmic.vrmanifest");
		string contents = "{\"source\":\"builtin\",\"applications\":[{\"app_key\":\"local.mixmic\",\"launch_type\":\"binary\",\"binary_path_windows\":\"" + location.Replace("\\", "\\\\") + "\",\"arguments\":\"--vr\",\"is_dashboard_overlay\":true,\"strings\":{" + ManifestStrings() + "}}]}";
		Directory.CreateDirectory(Settings.Dir);
		File.WriteAllText(text, contents, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		if (on)
		{
			byte[] bytes = Encoding.UTF8.GetBytes(text + "\0");
			GCHandle gCHandle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
			try
			{
				addManifest(gCHandle.AddrOfPinnedObject(), temp: false);
			}
			finally
			{
				gCHandle.Free();
			}
		}
		setAuto("local.mixmic", on);
	}

	private static string ManifestStrings()
	{
		string[,] array = new string[14, 2]
		{
			{ "en_us", "Music in your VR microphone" },
			{ "fr_fr", "La musique dans votre micro VR" },
			{ "de_de", "Musik in deinem VR-Mikrofon" },
			{ "es_es", "Música en tu micrófono de VR" },
			{ "it_it", "Musica nel tuo microfono VR" },
			{ "pt_br", "Música no seu microfone de VR" },
			{ "pl_pl", "Muzyka w Twoim mikrofonie VR" },
			{ "nl_nl", "Muziek in je VR-microfoon" },
			{ "tr_tr", "VR mikrofonunda müzik" },
			{ "ru_ru", "Музыка в вашем VR-микрофоне" },
			{ "uk_ua", "Музика у вашому VR-мікрофоні" },
			{ "ja_jp", "VR マイクに音楽を" },
			{ "ko_kr", "VR 마이크로 음악을" },
			{ "zh_cn", "把音乐送进你的 VR 麦克风" }
		};
		StringBuilder stringBuilder = new StringBuilder();
		for (int i = 0; i < array.GetLength(0); i++)
		{
			stringBuilder.Append((i == 0) ? "" : ",").Append('"').Append(array[i, 0])
				.Append("\":{\"name\":\"MixMic\",\"description\":\"")
				.Append(array[i, 1])
				.Append("\"}");
		}
		return stringBuilder.ToString();
	}
}
