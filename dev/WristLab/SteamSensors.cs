using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

namespace WristLab;

internal sealed partial class WatchRuntime
{
    // Use the loaded build's own polling, device labels and tracker logic.
    // Background mode only: no dashboard, compositor texture, audio or haptics.
    sealed class SteamSensors : IDisposable
    {
        readonly WatchRuntime host;
        readonly Thread worker;
        readonly ManualResetEvent stop=new ManualResetEvent(false);
        public volatile Array Devices;
        public volatile string Status="Recherche…";
        [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr LoadLibraryEx(string name,IntPtr file,uint flags);
        [DllImport("kernel32",ExactSpelling=true,CharSet=CharSet.Ansi)]
        static extern IntPtr GetProcAddress(IntPtr lib,string name);
        [DllImport("kernel32")]
        static extern bool FreeLibrary(IntPtr lib);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate uint Init(ref int error,int type,IntPtr info);
        [UnmanagedFunctionPointer(CallingConvention.StdCall,CharSet=CharSet.Ansi)]
        delegate IntPtr Api(string version,ref int error);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate void Signal();
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        [return:MarshalAs(UnmanagedType.I1)]
        delegate bool Poll(IntPtr ev,uint size);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate void Poses(int origin,float prediction,IntPtr buffer,uint count);
        static TDelegate Export<TDelegate>(IntPtr dll,string name) where TDelegate:Delegate
            =>Marshal.GetDelegateForFunctionPointer<TDelegate>(GetProcAddress(dll,name));
        static TDelegate Fn<TDelegate>(IntPtr table,int index) where TDelegate:Delegate
            =>Marshal.GetDelegateForFunctionPointer<TDelegate>(Marshal.ReadIntPtr(table,index*IntPtr.Size));

        public SteamSensors(WatchRuntime runtime)
        {
            host=runtime;
            Devices=Array.CreateInstance(host.T("VrDeviceStatus"),0);
            worker=new Thread(Run){Name="Wrist Lab SteamVR",IsBackground=true};
            worker.Start();
        }
        static int Server()
        {
            var processes=Process.GetProcessesByName("vrserver");
            try{return processes.Length==0?0:processes[0].Id;}
            finally{foreach(var p in processes)p.Dispose();}
        }
        void Run()
        {
            var empty=Devices;
            object vr=null;
            try
            {
                while(!stop.WaitOne(0))
                {
                    int server=Server();
                    if(server==0)Status="SteamVR arrêté";
                    else
                    {
                        vr??=host.New("Vr");
                        ReadSession(server,vr,empty);
                        Devices=empty;
                        Status="Reconnexion…";
                    }
                    if(stop.WaitOne(2500))break;
                }
            }
            catch(Exception){Status="VR indisponible";Devices=empty;}
            finally
            {
                if(vr!=null)
                {
                    if(vr is IDisposable owned)owned.Dispose();
                    else foreach(string field in new[]{"ev","poseBuf"})
                        if(Get(vr,field) is IntPtr ptr && ptr!=IntPtr.Zero)Marshal.FreeHGlobal(ptr);
                }
            }
        }
        void ReadSession(int server,object vr,Array empty)
        {
            string path=Call(host.T("Vr"),"RuntimeDll") as string;
            if(string.IsNullOrEmpty(path) || !Path.IsPathRooted(path) || !File.Exists(path))
                throw new NotSupportedException();
            var dll=LoadLibraryEx(path,IntPtr.Zero,0x1100);
            if(dll==IntPtr.Zero)throw new DllNotFoundException();
            Signal shutdown=null;
            IntPtr ev=IntPtr.Zero;
            try
            {
                var api=Export<Api>(dll,"VR_GetGenericInterface");
                var close=Export<Signal>(dll,"VR_ShutdownInternal");
                int error=0;
                Export<Init>(dll,"VR_InitInternal2")(ref error,3,IntPtr.Zero);
                if(error!=0)return;
                shutdown=close;
                var sys=api("FnTable:IVRSystem_019",ref error);
                if(sys==IntPtr.Zero)return;
                var prefs=api("FnTable:IVRSettings_002",ref error);
                // v1.2.10 openvr_capi.h, IVRSystem_019 and IVRSettings_002.
                void Bind(string name,IntPtr table,int index)
                {
                    var f=vr.GetType().GetField(name,Flags);
                    if(f!=null)f.SetValue(vr,table==IntPtr.Zero?null:Marshal.GetDelegateForFunctionPointer(
                        Marshal.ReadIntPtr(table,index*IntPtr.Size),f.FieldType));
                }
                Bind("controllerRole",sys,19);Bind("deviceClass",sys,20);Bind("deviceConnected",sys,21);
                Bind("boolProperty",sys,22);Bind("floatProperty",sys,23);Bind("readProperty",sys,28);
                Bind("readSetting",prefs,9);
                var poll=Fn<Poll>(sys,30);
                var poses=Fn<Poses>(sys,11);
                ev=Marshal.AllocHGlobal(256);
                Set(vr,"Devices",empty);Set(vr,"lastBatteryTick",0L);
                long nextProbe=0;
                while(!stop.WaitOne(0))
                {
                    if(Now>=nextProbe)
                    {
                        if(Server()!=server)return;
                        nextProbe=Now+Stopwatch.Frequency;
                    }
                    for(int i=0;i<64 && poll(ev,64);i++)
                    {
                        int type=Marshal.ReadInt32(ev);
                        if(type==700){Fn<Signal>(sys,45)();return;}
                        if(type==100 || type==101 || type==106 || type==111)Set(vr,"lastBatteryTick",0L);
                    }
                    Call(vr,"UpdateDevices");
                    if(Method(vr.GetType(),"CheckSignals",2)!=null && Get(vr,"poseBuf") is IntPtr ptr && ptr!=IntPtr.Zero)
                    {
                        poses(1,0,ptr,64);
                        Call(vr,"CheckSignals",Now,false);
                    }
                    Devices=Get(vr,"Devices") as Array??empty;
                    Status="SteamVR · "+Devices.Length;
                    if(stop.WaitOne(210))return;
                }
            }
            finally
            {
                if(ev!=IntPtr.Zero)Marshal.FreeHGlobal(ev);
                shutdown?.Invoke();FreeLibrary(dll);
            }
        }
        public void Dispose()
        {
            stop.Set();
            if(worker.Join(2500))stop.Dispose();
        }
    }
}
