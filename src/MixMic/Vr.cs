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
	public uint Index;
	public BodySlot Slot;
	public bool Tracker;
	public string Serial;
	public string Name;
	public int Battery;
	public bool Charging;
	public bool IsHeadset;
	public int MinutesLeft = -1;
	public int MinutesToFull = -1;
	public TrackerState Signal;
	public long DisconnectedAt;
	internal VrDeviceStatus WithSignal(TrackerState state)
	{
		var copy = (VrDeviceStatus)MemberwiseClone();
		copy.Signal = state;
		return copy;
	}

	public VrDeviceStatus(string name, int battery = -1, bool charging = false, bool isHeadset = false)
	{
		Name = name;
		Battery = battery;
		Charging = charging;
		IsHeadset = isHeadset;
		if (isHeadset) Slot = BodySlot.Head;
	}
}

internal partial class Vr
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

	[UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
	private delegate uint DReadProperty(uint device, int property, StringBuilder value, uint size, ref int error);

	[UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
	private delegate void DReadSetting(string section, string key, StringBuilder value, uint size, ref int error);

	private DReadProperty readProperty;
	private DReadSetting readSetting;

	private string DeviceString(uint device, int property)
	{
		int error = 0;
		var text = new StringBuilder(512);
		uint length = readProperty(device, property, text, 512, ref error);
		return error == 0 && length > 1 && length <= 512 ? text.ToString() : "";
	}

	private BodySlot TrackerSlot(uint device, string serial)
	{
		if (readSetting == null) return BodySlot.None;
		string type = DeviceString(device, 1036);
		string[] keys = { type == "" ? "" : "/devices/" + type,
			serial == "" ? "" : "/devices/htc/vive_tracker" + serial,
			serial == "" ? "" : "/devices/lighthouse/" + serial };
		var text = new StringBuilder(256);
		foreach (string key in keys)
		{
			if (key.Length == 0) continue;
			int error = 0;
			text.Clear();
			readSetting("trackers", key, text, 256, ref error);
			if (error == 0 && text.Length != 0) return TrackerMap.Parse(text.ToString());
		}
		return BodySlot.None;
	}

	private DDeviceClass deviceClass;
	private DConnected deviceConnected;
	private DControllerRole controllerRole;
	private DFloatProperty floatProperty;
	private DBoolProperty boolProperty;
	private long lastBatteryTick;
	private long sessionStart;
	private VrDeviceStatus[] alertDevices;
	private int alertThreshold, alertHand;
	private bool dashboardSlide;
	private readonly BatteryAlerts alerts = new BatteryAlerts();
	public volatile VrDeviceStatus[] Devices = Array.Empty<VrDeviceStatus>();
	private readonly WristOsc avatarOsc = new();
	private WristPlacement appliedPlacement;
	private float[] wristTransform = Pose.WristFromController;
	private float wristScale = float.NaN;
	private long alignmentRequest;
	private long alignmentSteadySince;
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
	private delegate int DOverlayColor(ulong h, float red, float green, float blue);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DRelative(ulong h, uint device, float[] m);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void DPoses(int origin, float predict, IntPtr poses, uint count);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate uint DRole(int role);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void DOutputAdapter(ref int index);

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
	private int outputAdapter = -1;

	private ulong main;

	private ulong thumb;

	private readonly IntPtr ev = Marshal.AllocHGlobal(256);

	public string Status = L.T("SteamVR arrêté", "SteamVR not running");

	public static bool Disabled = false;

	private bool gpuFailed;

	private DateTime lastSeen;

	private DCreateOverlay createOverlay;

	private DAlpha alpha;
	private DOverlayColor overlayColor;

	private DWidth setWidth;

	private DRelative relative;

	private DDestroy show;

	private DDestroy hide;

	private DInput setInput;

	private DScale setScale;

	private DPoses poses;

	private DRole role;

	private readonly IntPtr poseBuf = Marshal.AllocHGlobal(5120);
	private const uint HmdIndex = 0;
	private const uint DeviceCount = 64;
	private const int StandingOrigin = 1;
	private const int DevicePoseBytes = 80;
	private const int TrackingRunningOk = 200;

	private readonly float[] headsetPose = new float[12];
	private readonly float[] watchPose = new float[12];
	private readonly float[] pointerPose = new float[12];
	private byte[] rawScratch;
	private byte[] watchScratch;

	private ulong wrist;
	private GpuTexture wristGpu;
	private bool wristGpuFailed;
	private bool wristFramePending;
	private long lastWristRawUpload;
	private long nextWristGpuAttempt, nextWristCreation;

	private uint wristDevice = uint.MaxValue;

	private int wristHand;

	private float wristAlpha;
	private float submittedWristAlpha;
	private float submittedWristBrightness = 1f;
	private bool submittedIsland;

	private MotionSpring wristVisibility = new MotionSpring(0);

	public bool WristAnimating => Connected && wrist != 0 && wristVisibility.IsActive;
	public bool WristCompatibility => wristGpuFailed;

	private bool wristShown;
	private long hiddenSince, lastSleepProbe;

	private readonly WristPresence presence = new WristPresence();
	private bool wristFacing => presence.Visible;
	private readonly TrackerRuntime[] trackerRuntime = new TrackerRuntime[64];
	private readonly TrackerSignal[] trackerSignals = new TrackerSignal[64];
	private TrackerHistory trackerHistory;
	private long lastSignalCheck;
	private readonly float[] stableWrist = new float[12], stableHead = new float[12];
	private uint steadyDevice;
	private long steadySample;

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	[return: MarshalAs(UnmanagedType.I1)]
	private delegate bool DGetControllerState(uint device, out WristControllerState state, uint size);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	[return: MarshalAs(UnmanagedType.I1)]
	private delegate bool DDashboardVisible();

	private DGetControllerState getControllerState;
	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int DIntProperty(uint device,int property,ref int error);
	private DIntProperty intProperty;
	private bool pressureGrip;
	private DDashboardVisible dashboardVisible;
	// IVRRenderModels_006 slot 14. The tip is the pointing pose supplied by
	// the driver (https://github.com/ValveSoftware/openvr/wiki/Input-Profiles).
	[UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
	[return: MarshalAs(UnmanagedType.I1)]
	private delegate bool DComponent(string model, string component, ref WristControllerState state,
		ref byte mode, IntPtr result);

	private DComponent componentState;
	private uint aimDevice = uint.MaxValue;
	private bool hasTip;
	private readonly WristAim aimCorrection = new WristAim();
	private readonly float[] tipPose = new float[12], watchWorld = new float[12], worldToWatch = new float[12],
		pointerLocal = new float[12], tipLocal = new float[12];

	private unsafe void ResolveTip(uint device, WristControllerState state)
	{
		aimDevice = device;
		int error=0;
		// Prop_Axis2Type_Int32 and k_eControllerAxis_Trigger.
		pressureGrip=intProperty(device,3004,ref error)==3 && error==0;
		aimCorrection.Reset();
		hasTip = false;
		if (componentState == null) return;
		string model = DeviceString(device, 1003);
		if (model.Length == 0) return;
		// RenderModel_ComponentState_t contains two 3x4 matrices and a uint.
		float* result = stackalloc float[25];
		byte mode = 0;
		if (!componentState(model, "tip", ref state, ref mode, (IntPtr)result)) return;
		Marshal.Copy((IntPtr)(result + 12), tipPose, 0, 12);
		hasTip = Pose.IsRigid(tipPose);
	}

	private readonly WristPointer directPointer = new WristPointer();

	private string laserHover = "";

	private long lastContactTick;
	private long lastHapticTick;

	private WristView view;

	public bool Connected { get; private set; }
	internal long WatchSessionStart => Connected ? sessionStart : 0;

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
			Feedback((uint)pointerDevice, 700, Stopwatch.GetTimestamp());
		}
	}

	private void Feedback(uint device, ushort duration, long now)
	{
		if (device >= 64 || (lastHapticTick != 0 && now - lastHapticTick < Stopwatch.Frequency * .12))
			return;
		haptic(device, 0u, duration);
		lastHapticTick = now;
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

	private int connectedServer;
	public static bool ServerRunning() => ServerId() > 0;
	private static int ServerId()
	{
		Process[] servers = Process.GetProcessesByName("vrserver");
		try { return servers.Length == 0 ? 0 : servers[0].Id; }
		finally { foreach (Process process in servers) process.Dispose(); }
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
		if (Disabled) return;
		int server;
		try { server = ServerId(); }
		catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { return; }
		if (Connected && connectedServer == server) return;
		// A crashed runtime sends no Quit event. Never use handles from
		// the previous compositor against the new process.
		if (Connected) Close(serverLost: true);
		if (server == 0)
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
				getControllerState = Fn<DGetControllerState>(intPtr2, 34); // IVRSystem_019
				dashboardVisible = Fn<DDashboardVisible>(intPtr, 66); // IVROverlay_019
				haptic = Fn<DHaptic>(intPtr2, 36);
				ackQuit = Fn<DAckQuit>(intPtr2, 45);
				addManifest = Fn<DAddManifest>(intPtr3, 0);
				setAuto = Fn<DSetAuto>(intPtr3, 17);
				getAuto = Fn<DGetAuto>(intPtr3, 18);
				createOverlay = Fn<DCreateOverlay>(intPtr, 1);
				// Valve openvr_capi.h v1.2.10, VR_IVROverlay_FnTable (019).
				overlayColor = Fn<DOverlayColor>(intPtr, 14);
				alpha = Fn<DAlpha>(intPtr, 16);
				setWidth = Fn<DWidth>(intPtr, 22);
				relative = Fn<DRelative>(intPtr, 35);
				show = Fn<DDestroy>(intPtr, 41);
				hide = Fn<DDestroy>(intPtr, 42);
				setInput = Fn<DInput>(intPtr, 47);
				setScale = Fn<DScale>(intPtr, 49);
				poses = Fn<DPoses>(intPtr2, 11);
				role = Fn<DRole>(intPtr2, 18);
				outputAdapter = -1;
				Fn<DOutputAdapter>(intPtr2, 7)(ref outputAdapter);
				deviceClass = Fn<DDeviceClass>(intPtr2, 20);
				deviceConnected = Fn<DConnected>(intPtr2, 21);
				controllerRole = Fn<DControllerRole>(intPtr2, 19);
				boolProperty = Fn<DBoolProperty>(intPtr2, 22);
				floatProperty = Fn<DFloatProperty>(intPtr2, 23);
				intProperty = Fn<DIntProperty>(intPtr2, 24);
				readProperty = Fn<DReadProperty>(intPtr2, 28);
				int optionalError = 0;
				IntPtr compositor=dGeneric("FnTable:IVRCompositor_022",ref optionalError);
				sceneStats=compositor==IntPtr.Zero || optionalError!=0 ? null : Fn<ReadSceneStats>(compositor,11);
				optionalError=0;
				IntPtr settings = dGeneric("FnTable:IVRSettings_002", ref optionalError);
				readSetting = settings == IntPtr.Zero ? null : Fn<DReadSetting>(settings, 9);
				optionalError = 0;
				IntPtr models = dGeneric("FnTable:IVRRenderModels_006", ref optionalError);
				componentState = models == IntPtr.Zero ? null : Fn<DComponent>(models, 14);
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
				sessionStart = Stopwatch.GetTimestamp();
				connectedServer = server;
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
				gpu = new GpuTexture(b.Width, b.Height, outputAdapter, wristGpu);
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
		if (!SubmitTexture(main, gpu, b, r))
		{
			gpu.Dispose();
			gpu = null;
			gpuFailed = true;
			Upload(main, b);
		}
	}

	private bool SubmitTexture(ulong overlay, GpuTexture texture, Bitmap frame, Rectangle dirty)
	{
		texture.Upload(frame, dirty);
		var native = new Tex { handle = texture.Handle, type = 0, colorSpace = 1 }; // DirectX, gamma
		int result = setTexture(overlay, ref native);
		// Submit the update and OpenVR's copy in order on the same D3D11 context.
		texture.Flush();
		return result == 0;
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

	private unsafe float F(int off) => *(float*)((byte*)ev + off);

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
			int kind = Marshal.ReadInt32(ev);
			if ((kind == 100 || kind == 101 || kind == 102) && (uint)Marshal.ReadInt32(ev, 4) == aimDevice)
				aimDevice = uint.MaxValue;
			if (kind == 700)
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

	public void Close(bool serverLost = false)
	{
		sceneStats=null;
		nextSceneSample=0;
		if (Connected)
		{
			Connected = false;
			Devices = Array.Empty<VrDeviceStatus>();
			lastBatteryTick = 0;
			Array.Clear(trackerRuntime, 0, trackerRuntime.Length);
			Array.Clear(trackerSignals, 0, trackerSignals.Length);
			trackerHistory?.Flush();
			alertDevices = null;
			alerts.Reset();
			appliedPlacement = null;
			Status = L.T("SteamVR arrêté", "SteamVR not running");
			if (serverLost) wrist = 0;
			ReleaseSignal(serverLost);
			ReleaseWrist();
			rawScratch = null;
			if (!serverLost) destroy(main);
			main = thumb = 0;
			connectedServer = 0;
			shutdown();
			if (gpu != null)
			{
				gpu.Dispose();
				gpu = null;
			}
			gpuFailed = false;
		}
	}

	private float[] PoseOf(uint device, float[] array)
	{
		if (device >= DeviceCount)
		{
			return null;
		}
		int num = (int)device * DevicePoseBytes;
		// TrackedDevicePose_t ends with bPoseIsValid and bDeviceIsConnected.
		if (Marshal.ReadByte(poseBuf, num + 76) == 0 || Marshal.ReadByte(poseBuf, num + 77) == 0)
		{
			return null;
		}
		Marshal.Copy(IntPtr.Add(poseBuf, num), array, 0, array.Length);
		return Pose.IsRigid(array) ? array : null;
	}

	private unsafe bool IsSteady(uint device)
	{
		// TrackedDevicePose_t contains linear and angular velocity immediately after its matrix.
		IntPtr pose = IntPtr.Add(poseBuf, (int)device * DevicePoseBytes);
		if (Marshal.ReadInt32(pose, 72) != TrackingRunningOk) return false;
		float* velocity = (float*)IntPtr.Add(pose, 48);
		float linear = velocity[0] * velocity[0] + velocity[1] * velocity[1] + velocity[2] * velocity[2];
		float angular = velocity[3] * velocity[3] + velocity[4] * velocity[4] + velocity[5] * velocity[5];
		return linear < .22f * .22f && angular < .85f * .85f;
	}

	private void ReleaseWrist()
	{
		Dev.Hybrid.Reset();
		discovery.Dispose();
		SelectProfile(null,view);
		SetIntegratedCase(false);
		avatarOsc.Dispose();
		aimDevice = uint.MaxValue;
		if (wrist != 0)
		{
			destroy(wrist);
			wrist = 0;
		}
		wristGpu?.Dispose();
		wristGpu = null;
		wristGpuFailed = wristFramePending = false;
		nextWristGpuAttempt = nextWristCreation = 0;
		dashboardSlide = false;
		view?.EndSlide();
		view?.ResetGrab(true);
		view?.TrimIdleBuffers();
		hiddenSince = lastSleepProbe = 0;
		watchScratch = null;
		view = null;
		wristDevice = uint.MaxValue;
		wristHand = 0;
		appliedPlacement = null;
		wristScale = float.NaN;
		alignmentRequest = alignmentSteadySince = 0;
		wristShown = false;
		presence.Reset();
		wristAlpha = submittedWristAlpha = 0f;
		submittedWristBrightness = 1f;
		submittedIsland = false;
		lastContactTick = lastWristRawUpload = 0;
		laserHover = "";
		directPointer.Reset();
		wristVisibility.Snap(0);
	}

	private void SubmitWristAlpha(float value)
	{
		if (value == submittedWristAlpha) return;
		if (value > 0f && value < 1f && Math.Abs(value - submittedWristAlpha) < 1f / 255f) return;
		if (alpha(wrist, value) == 0) submittedWristAlpha = value;
	}

	// Lowering overlay alpha would show the scene through the black pixels.
	// Modulate RGB instead until the island is actually hidden. Track the mode
	// of the last successful upload, including during tracking loss and retries.
	internal static (float Opacity, float Brightness) WristFade(float value, bool island)
		=> island ? (value > 0 ? 1f : 0f, value) : (value, 1f);

	private void SubmitWristVisibility()
	{
		var fade = WristFade(wristAlpha, submittedIsland);
		float b = fade.Brightness*Settings.WristBrightness;
		if (b != submittedWristBrightness && (b == 1 || b == 0 || Math.Abs(b - submittedWristBrightness) >= 1f / 255f))
		{
			if (overlayColor(wrist, b, b, b) == 0) submittedWristBrightness = b;
		}
		SubmitWristAlpha(fade.Opacity);
	}

	private void HideWrist()
	{
		SubmitWristAlpha(0f);
		if (wristShown && hide(wrist) == 0)
		{
			wristShown = false;
			hiddenSince = Stopwatch.GetTimestamp();
		}
		laserHover = "";
		wristAlpha = 0f;
		wristVisibility.Snap(0);
	}

	private bool SubmitWristFrame(WristView frame, long now, bool full)
	{
		Rectangle dirty=full?new Rectangle(0,0,WristView.W,WristView.H):frame.DirtyPixels;
		Bitmap bitmap=housing==null?frame.Image:housing.Compose(frame.Image,ref dirty);
		if (!wristGpuFailed || now >= nextWristGpuAttempt)
		{
			try
			{
				full |= wristGpu == null;
				wristGpu ??= new GpuTexture(bitmap.Width, bitmap.Height, outputAdapter, gpu);
				if (SubmitTexture(wrist, wristGpu, bitmap, full ? new Rectangle(0, 0, bitmap.Width, bitmap.Height) : dirty))
				{
					wristGpuFailed = false;
					watchScratch = null;
					return true;
				}
			}
			catch (Exception ex) when (ex is ExternalException || ex is ArgumentException ||
				ex is DllNotFoundException || ex is EntryPointNotFoundException)
			{
				// Raw upload remains available for adapters without D3D11 overlay sharing.
			}
			wristGpu?.Dispose();
			wristGpu = null;
			wristGpuFailed = true;
			nextWristGpuAttempt = now + 30 * Stopwatch.Frequency;
		}

		lastWristRawUpload = now;
		return Upload(wrist, bitmap);
	}

	private void WristClick(WristView view, string id, uint device)
	{
		if (string.IsNullOrEmpty(id)) return;
		long now = Stopwatch.GetTimestamp();
		// The compositor laser and the physical tip can report the same contact.
		if (lastContactTick != 0 && now - lastContactTick < Stopwatch.Frequency * .15) return;
		lastContactTick = now;
		view.Click(id);
		view.Pressed = id;
		if (id != "pulse") Feedback(device, WristFeedback(id), now);
	}

	internal static ushort WristFeedback(string id) => id switch
	{
		"mini-open" or "run" or "session" => 3100,
		"back" or "mini-close" or "gain" or "dev-slide" => 850,
		"prev" or "next" or "mini-prev" or "mini-next" => 1650,
		"send" or "mic" => 3500,
		_ => 2500
	};

	private void UpdateWristVisibility(bool tracked, bool facing, long now, bool smart)
	{
		presence.Update(tracked, facing, now, smart);
		float target = wristFacing ? 1f : 0f;
		wristVisibility.Advance(now);
		if (wristVisibility.Target != target)
			wristVisibility.Retarget(target,
				MotionPreferences.Reduced ? MotionTokens.WearEffectsFast :
				target > 0 ? MotionTokens.WearEffectsDefault : smart ? MotionTokens.WearEffectsSlow : MotionTokens.WearEffectsFast, now);
		// Visibility is an optical property and must remain within the compositor range.
		wristAlpha = Math.Max(0f, Math.Min(1f, wristVisibility.Value));
		if (target == 0 && !wristVisibility.IsActive) wristAlpha = 0f;
	}

	private void CheckSignals(long now, bool canVibrate)
	{
		if (now - lastSignalCheck < Stopwatch.Frequency / 5) return;
		lastSignalCheck = now;
		VrDeviceStatus[] changed = null;
		for (int j = 0; j < Devices.Length; j++)
		{
			var d = Devices[j];
			if (!d.Tracker || d.DisconnectedAt != 0 || d.Index >= DeviceCount) continue;
			var signal = trackerSignals[d.Index];
			if (signal == null || d.Serial != signal.Serial) continue;
			int offset = (int)d.Index * DevicePoseBytes;
			bool connected = Marshal.ReadByte(poseBuf, offset + 77) != 0;
			bool valid = Marshal.ReadByte(poseBuf, offset + 76) != 0 &&
				Marshal.ReadInt32(poseBuf, offset + 72) == TrackingRunningOk;
			if (signal.Sample(connected, valid, now) && canVibrate && Settings.TrackingAlerts)
				alerts.Queue(now);
			if (d.Signal == signal.State) continue;
			changed ??= (VrDeviceStatus[])Devices.Clone();
			changed[j] = d.WithSignal(signal.State);
		}
		if (changed != null) Devices = changed;
	}

	// Wrist Lab also polls devices without an overlay or a controller role delegate.
	private void UpdateDevices()=>UpdateDevicesForWatch(null);
	private void UpdateDevicesForWatch(WristView view)
	{
		long now = Stopwatch.GetTimestamp();
		if (lastBatteryTick != 0 && (now - lastBatteryTick) / (double)Stopwatch.Frequency < 5.0) return;
		lastBatteryTick = now;
		List<VrDeviceStatus> result = new List<VrDeviceStatus>();
		int tracker = 0, controller = 0;
		for (uint i = 0; i < 64; i++)
		{
			if (!deviceConnected(i)) { trackerRuntime[i] = null; trackerSignals[i] = null; continue; }
			int type = deviceClass(i);
			if (type != 3) trackerSignals[i] = null;
			string name;
			BodySlot slot = BodySlot.None;
			if (type == 1) name = L.T("Casque", "Headset");
			else if (type == 2)
			{
				int r = controllerRole(i);
				if(view!=null && (r==1 || r==2) && role(r)==i)
				{
					// OpenVR Prop_ModelNumber_String, then Prop_ControllerType_String.
					string model=DeviceString(i,1001);
					if(string.IsNullOrWhiteSpace(model))model=DeviceString(i,7000);
					bool previouslyBound=Settings.Model(r)!="";
					if(Settings.SelectModel(r,model) && previouslyBound && view.CalibrationHand==r)
						view.FinishPlacement(r,false);
				}
				slot = r == 1 ? BodySlot.LeftHand : r == 2 ? BodySlot.RightHand : BodySlot.None;
				controller++;
				name = r == 1 ? L.T("Manette gauche", "Left controller") :
					r == 2 ? L.T("Manette droite", "Right controller") : L.T("Manette ", "Controller ") + controller;
			}
			else if (type == 3) name = L.T("Tracker ", "Tracker ") + (++tracker);
			else { trackerRuntime[i] = null; continue; }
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
			var status = new VrDeviceStatus(name, battery, charging, type == 1) { Index = i };
			status.Serial = DeviceString(i, 1002);
			if (type == 2) status.Slot = slot;
			if (type == 3)
			{
				status.Tracker = true;
				status.Slot = TrackerSlot(i, status.Serial);
				if (trackerSignals[i] == null || trackerSignals[i].Serial != status.Serial)
					trackerSignals[i] = new TrackerSignal(status.Serial);
				status.Signal = trackerSignals[i].State;
			}
			if (battery >= 0 && !string.IsNullOrWhiteSpace(status.Serial))
			{
				trackerHistory ??= new TrackerHistory(Settings.Dir);
				TrackerHistory.Observe(trackerRuntime[i] ??= new TrackerRuntime(trackerHistory), status, now);
			}
			else trackerRuntime[i] = null;
			result.Add(status);
		}
		VrDeviceStatus[] old = Devices;
		trackerHistory?.Flush();
		// Briefly keep removed devices visible, without inheriting their charge or role on slot reuse.
		foreach (var prev in old)
		{
			if (!prev.Tracker || string.IsNullOrEmpty(prev.Serial) ||
				(prev.DisconnectedAt != 0 && now - prev.DisconnectedAt >= 30 * Stopwatch.Frequency) ||
				result.Exists(d => d.Index == prev.Index || d.Serial == prev.Serial)) continue;
			var gone = prev.WithSignal(TrackerState.Disconnected);
			if (gone.DisconnectedAt == 0) gone.DisconnectedAt = now;
			gone.MinutesToFull = gone.MinutesLeft = gone.Battery = -1;
			gone.Charging = false;
			result.Add(gone);
		}
		bool same = old.Length == result.Count;
		for (int i = 0; same && i < old.Length; i++)
			same = old[i].Index == result[i].Index && old[i].Slot == result[i].Slot && old[i].Serial == result[i].Serial &&
				old[i].Name == result[i].Name && old[i].Battery == result[i].Battery &&
				old[i].MinutesLeft == result[i].MinutesLeft && old[i].MinutesToFull == result[i].MinutesToFull &&
				old[i].Charging == result[i].Charging &&
				old[i].IsHeadset == result[i].IsHeadset && old[i].Signal == result[i].Signal &&
				old[i].DisconnectedAt == result[i].DisconnectedAt;
		if (!same) Devices = result.ToArray();
	}

	private bool ApplyWristPlacement(int hand, uint device, WristPlacement placement,float factor=1)
	{
		bool newAnchor = device != wristDevice || hand != wristHand;
		if (newAnchor || appliedPlacement == null || !appliedPlacement.SameTransform(placement))
		{
			float[] transform = Pose.Placement(placement);
			// SteamVR updates the pose as the controller moves. Submit only local placement changes.
			if (relative(wrist, device, transform) != 0) return false;
			appliedPlacement = placement.Copy();
			wristTransform = transform;
			wristDevice = device;
			wristHand = hand;
			if (newAnchor)
			{
				HideWrist();
				presence.Reset();
				directPointer.Reset();
			}
		}
		float scale = Pose.EffectiveScale(placement)*factor;
		if (scale != wristScale && setWidth(wrist, WristView.WidthMeters * scale) == 0) wristScale = scale;
		return true;
	}

	private bool TryAlignWrist(WristView wristView, int hand, uint device, float[] controller, float[] headset,
		WristPlacement placement, long now)
	{
		if (wristView.CalibrationHand != hand || wristView.Alignment != WristAlignment.Waiting) return false;
		long request = wristView.AlignmentRequestedAt;
		if (request != alignmentRequest)
		{
			alignmentRequest = request;
			alignmentSteadySince = 0;
		}
		long elapsed = now - request;
		if (elapsed >= Stopwatch.Frequency * 8)
		{
			wristView.CompleteHeadAlignment(null);
			return false;
		}
		if (elapsed < Stopwatch.Frequency * .55 || controller == null || headset == null ||
			!IsSteady(HmdIndex) || !IsSteady(device))
		{
			alignmentSteadySince = 0;
			return false;
		}
		if (alignmentSteadySince == 0 || device != steadyDevice || now - steadySample > Stopwatch.Frequency * .15)
		{
			alignmentSteadySince = steadySample = now;
			steadyDevice = device;
			Array.Copy(controller, stableWrist, 12);
			Array.Copy(headset, stableHead, 12);
			return false;
		}
		// Average only the calibration. SteamVR still tracks the live wrist directly.
		double dt = (now - steadySample) / (double)Stopwatch.Frequency;
		steadySample = now;
		Pose.SmoothGrip(stableWrist, controller, dt / 3);
		Pose.SmoothGrip(stableHead, headset, dt / 3);
		if (now - alignmentSteadySince < Stopwatch.Frequency * .25) return false;
		controller = stableWrist;
		headset = stableHead;
		WristPlacement aligned;
		bool fitted = wristView.RecenterRequested
			? Pose.TryFitWrist(hand, controller, headset, placement, out aligned)
			: Pose.TryFaceHead(controller, headset, placement, out aligned);
		if (!fitted) return false;
		float[] current = Pose.Placement(aligned);
		Pose.Facing(controller, headset, current, out float distance);
		if (distance > 1.15f || Pose.ViewingDirection(controller, headset, current) <= .18f ||
			!ApplyWristPlacement(hand, device, aligned))
			return false;
		wristView.CompleteHeadAlignment(aligned);
		laserHover = "";
		directPointer.Reset();
		return true;
	}

	public void UpdateWrist(int hand, WristView v, int game = 0)
	{
		var detected=discovery.Poll(Connected && hand!=0 && Settings.AvatarOsc);
		SelectProfile(Settings.FreeWrist?null:detected,v);
		v.Calibration=Dev;
		v.StereoOwner=this;
		Dev.Tick(ContactState,Stopwatch.GetTimestamp());
		bool useAuto=profile!=null && (!v.Adjusting || v.CalibrationHand==profile.Hand);
		SetIntegratedCase(useAuto && profile.IntegratedCase);
		if(useAuto)hand=profile.Hand;
		avatarOsc.Configure(discovery.Port,detected!=null);
		if (!Connected || hand==0 || !Settings.AvatarOsc) avatarOsc.Dispose();
		long now = Stopwatch.GetTimestamp();
		if(!Connected || hand==0)v.UpdateSleep(null,now,false);
		if(!Connected || hand==0 || !Settings.SmartIsland)v.ResetIsland();
		if (!Connected)
		{
			v.EndSlide();
			v.ResetGrab(true);
			if (v.Alignment == WristAlignment.Waiting) v.CompleteHeadAlignment(null);
			return;
		}
		v.SessionStart = sessionStart;
		UpdateDevicesForWatch(v);
		v.Devices = Devices;
		if (hand == 0)
		{
			v.EndSlide();
			if (alertDevices != null) { alertDevices = null; alerts.Reset(); }
			v.TestVibration = false;
			if (wrist != 0)
			{
				ReleaseWrist();
				v.Pressed = "";
				v.Hover = "";
			}
			return;
		}
		if (wrist == 0)
		{
			if (now < nextWristCreation) return;
			ulong h = 0uL;
			if (createOverlay("local.mixmic.wrist", L.T("MixMic au poignet", "MixMic wrist"), ref h) != 0)
			{
				nextWristCreation = now + Stopwatch.Frequency;
				if (v.Alignment == WristAlignment.Waiting &&
					now - v.AlignmentRequestedAt >= Stopwatch.Frequency * 8) v.CompleteHeadAlignment(null);
				return;
			}
			wrist = h;
			submittedWristAlpha = -1f;
			SubmitWristAlpha(0f);
			setInput(wrist, 1);
			Vec2 v2 = default;
			v2.x = WristView.W;
			v2.y = WristView.H;
			setScale(wrist, ref v2);
		}
		// Desktop animations can run much faster than the sleeping watch needs.
		// Keep device monitoring above this gate and never defer calibration.
		if (!Stereo.Active && !wristShown && !wristFacing && !wristVisibility.IsActive && !v.Adjusting && hand == wristHand)
		{
			if (now - lastSleepProbe < Stopwatch.Frequency * .04) return;
			lastSleepProbe = now;
			if (hiddenSince != 0 && now - hiddenSince > Stopwatch.Frequency * 20)
			{
				v.TrimIdleBuffers();
				watchScratch = null;
				hiddenSince = 0;
			}
		}
		WristPlacement placement = v.CalibrationPlacement ?? (hand == 1 ? Settings.WristLeft : Settings.WristRight) ?? WristPlacement.Default;
		uint device = role(hand);
		uint otherDevice = role(hand == 1 ? 2 : 1);
		if (device < DeviceCount)
		{
			int limit = Settings.BatteryAlertsEnabled ? Settings.BatteryAlert : 0;
			if (alertDevices != Devices || limit != alertThreshold || alertHand != hand)
			{
				alertDevices = Devices;
				alertThreshold = limit;
				alertHand = hand;
				alerts.Observe(Devices, limit, now);
			}
		if(v.Inbox!=null && System.Threading.Interlocked.Exchange(ref v.Inbox.Pulse,0)!=0 && Settings.SoundPulse)alerts.Queue(now);
		if (v.TestVibration) { v.TestVibration = false; alerts.Queue(now); }
			if (alerts.Pulse(now, lastHapticTick)) Feedback(device, 3800, now);
		}
		// Use a single pose snapshot so the headset and both controllers share the same origin.
		poses(StandingOrigin, 0f, poseBuf, DeviceCount);
		CheckSignals(now, device < DeviceCount);
		v.Devices = Devices;
		float[] head = PoseOf(HmdIndex, headsetPose);
		v.UpdateSleep(head,now);
		float[] controller = PoseOf(device, watchPose);
		bool solved=!useAuto || ApplyAuto(device,head,controller,now,v.CalibrationPlacement??AutoTrim);
		bool measuring=Stereo.Measuring;
		CheckStereoSignal(now);
		if(measuring)
		{
			if(Stereo.Measuring)ReadStereo(now,device,head,useAuto && solved && head!=null && controller!=null);
			// Do not replay clicks collected while the overlay was hidden.
			while(pollOverlay(wrist,ev,64u)){}
			return;
		}
		if (!useAuto && !TryAlignWrist(v, hand, device, controller, head, placement, now) && controller != null)
			ApplyWristPlacement(hand, device, placement,v.IslandScale);
		bool tracked = solved && head != null && controller != null && wristDevice == device && wristHand == hand &&
			!float.IsNaN(wristScale);
		bool facing = false;
		bool peripheral=false;
		if (tracked)
		{
			float front = Pose.Facing(controller, head, wristTransform, out float distance, watchWorld);
			float gaze = Pose.ViewingDirection(controller, head, wristTransform);
			v.ReadingAngle(front,gaze);
			facing = presence.InView(front, gaze, distance, head[7] - watchWorld[7], Settings.SmartWrist);
			peripheral=!facing && v.Peripheral(front,gaze,distance,head[7]-watchWorld[7]);
			if (v.Adjusting || v.Calibrating) facing = distance < 1.15f && gaze > -.2f;
		}
		bool wasFacing = wristFacing;
		v.ReadingPose(tracked && facing, now);
		UpdateWristVisibility(tracked, facing, now, Settings.SmartWrist && !v.Adjusting && !v.Calibrating);
		// The ambient watch is already opaque. A second alpha ramp on wake
		// would blank it for a frame before the dashboard transition starts.
		if(v.Ambient && wristFacing && tracked)
		{
			wristVisibility.Snap(1);
			wristAlpha=1;
		}
		if (wristFacing && tracked && !v.Sleeping && !v.Calibrating)
			v.OnVisible(game, !wasFacing && (!wristShown || v.Ambient), now, MotionPreferences.Reduced);
		v.WristHidden=(!wristShown || v.Ambient) && !wristFacing;
		if(Settings.SmartIsland)v.ObserveIsland(now);
		bool wristInteractive = tracked && wristShown && wristFacing && facing && !v.Ambient && (!v.Starting || v.Calibrating);
		bool dashboard = wristInteractive && dashboardVisible();
		if (dashboardSlide && !dashboard) { v.EndSlide(); dashboardSlide = false; }
		if (!dashboard) laserHover = "";
		string hover = "";
		v.CursorPoint = null;
		float[] pointer = wristInteractive && otherDevice != device ? PoseOf(otherDevice, pointerPose) : null;
		float[] ray = null;
		if (pointer != null)
		{
			Pose.Inverse(watchWorld, worldToWatch);
			Pose.Mul(worldToWatch, pointer, pointerLocal);
			if (aimDevice != otherDevice)
			{
				getControllerState(otherDevice, out WristControllerState initialState, 64);
				ResolveTip(otherDevice, initialState);
			}
			ray = hasTip ? Pose.Mul(pointerLocal, tipPose, tipLocal) : pointerLocal;
		}
		if (pointer == null || dashboard)
		{
			Dev.Mount.Interrupt();
			v.ResetGrab(true);
			directPointer.Reset();
			if (!dashboardSlide) v.EndSlide();
		}
		else
		{
			bool valid = getControllerState(otherDevice, out WristControllerState state, 64);
			if(!pressureGrip)state.GripPressure=0;
			bool grabbed = v.Grabbing;
			var anchor=useAuto?autoWorld:controller;
			bool consumed=!Stereo.Applied && !v.Calibrating && (v.Adjusting
				? v.UpdateGrab(device, otherDevice, anchor, pointer, ray, wristScale,
					aimCorrection.X, aimCorrection.Y, valid, state, head, now,pointerLocal)
				: v.QuickGrab(hand,device,otherDevice,anchor,pointer,pointerLocal,ray,wristScale,
					aimCorrection.X,aimCorrection.Y,valid,state,head,now));
			if (!Stereo.Applied && v.Calibrating && Dev.Target && UsingContacts)
			{
				bool dragging=Dev.Mount.Dragging;
				consumed=Dev.Mount.Grip(otherDevice,pointer,valid,state,now);
				if(dragging!=Dev.Mount.Dragging)Feedback(otherDevice,1450,now);
				if(consumed){hover="";v.CursorPoint=null;v.EndSlide();}
			}
			else Dev.Mount.Interrupt();
			if (consumed)
			{
				directPointer.Reset();
				if (grabbed != v.Grabbing) Feedback(otherDevice, 1450, now);
				if(v.Adjusting && !useAuto)ApplyWristPlacement(hand, device, v.CalibrationPlacement);
			}
			else
			{
				string hit = directPointer.Update(v, otherDevice, pointerLocal, wristScale, valid, state, out hover,
					ray, aimCorrection.X, aimCorrection.Y);
				if (hit != "") WristClick(v, hit, otherDevice);
			}
		}
		// Send the placement actually accepted by OpenVR, including grip edits.
		if(Settings.AvatarOsc)
		{
			if(tracked)v.UpdateAvatar(avatarOsc,hand,appliedPlacement,now,wristFacing);
			else avatarOsc.Dispose();
		}
		PointF? reference = null;
		while (pollOverlay(wrist, ev, 64u))
		{
			int num5 = Marshal.ReadInt32(ev);
			PointF p = new PointF(F(16), WristView.H - F(20));
			if(housing!=null)p=WristCase.ScreenPoint(p);
			switch (num5)
			{
			case 300:
				if (dashboard)
				{
					laserHover = v.At(p);
					if (ray != null && (uint)Marshal.ReadInt32(ev, 4) == otherDevice && F(8) < .05f)
						reference = p;
					if (dashboardSlide) v.Slide(p.X);
				}
				break;
			case 301:
			{
				string text3 = v.At(p);
				if (text3 != "" && dashboard)
				{
					if (text3 == "gain" || text3 == "dev-slide") v.CursorPoint = Point.Truncate(p);
					WristClick(v, text3, (uint)Marshal.ReadInt32(ev, 4));
					dashboardSlide = v.Sliding;
				}
				break;
			}
			case 302:
			case 304:
				if (dashboardSlide) { v.EndSlide(); dashboardSlide = false; }
				laserHover = "";
				break;
			}
		}
		if (reference.HasValue && IsSteady(device) && IsSteady(otherDevice))
			aimCorrection.Observe(ray, reference.Value, wristScale);
		if (v.Pressed != "" && Stopwatch.GetTimestamp() - lastContactTick > Stopwatch.Frequency * .12)
		{
			v.Pressed = "";
		}
		v.Hover = dashboard ? laserHover : hover;
		// Never submit a peripheral texture after a lost pose. Hold the last
		// successful ambient frame during the brief attention debounce.
		bool ambient=tracked && !wristFacing && (peripheral || facing && v.Ambient);
		if (ambient)
			wristAlpha=1;
		else if(v.Ambient)
		{
			v.EndAmbient();
			wristFramePending=true;
		}
		if (wristAlpha <= 0f)
		{
			if (!wristFacing) HideWrist();
			return;
		}
		// Fade the last good texture. No layout or texture upload is needed
		// while tracking is lost or the wrist is turning away.
		if (!tracked || (!wristFacing && !ambient))
		{
			if (wristShown) SubmitWristVisibility();
			return;
		}
		// Throttle before rasterization on the raw fallback. Never throttle
		// visibility, pose tracking, haptics or input processing.
		bool waitForUpload = wristGpuFailed && now < nextWristGpuAttempt &&
			now - lastWristRawUpload < Stopwatch.Frequency * (v.CursorPoint.HasValue || v.Waking ? .065 : .12);
		if (waitForUpload && !wristShown) return;
		bool full = wristFramePending || view != v || !wristShown;
		if (!waitForUpload) wristFramePending |= (ambient ? v.DrawAmbient(DateTime.Now) :
			v.RenderFrame(DateTime.Now, now, MotionPreferences.Reduced)) || view != v;
		if (!waitForUpload && wristFramePending && SubmitWristFrame(v, now, full))
		{
			view = v;
			submittedIsland = v.HasIslandSurface;
			wristFramePending = false;
		}
		// Present only after a frame succeeds, and retain the last frame on failure.
		if (view == null || (!wristShown && wristFramePending)) return;
		SubmitWristVisibility();
		if (!wristShown && submittedWristAlpha > 0f)
		{
			wristShown = show(wrist) == 0;
			if (wristShown) hiddenSince = 0;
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
