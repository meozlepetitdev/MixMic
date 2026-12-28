using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Node = System.Collections.Generic.Dictionary<string,object>;

namespace MixMic;

// Read-only OSCQuery client. No UDP listener or mDNS advertisement required.
// The watch thread only reads a snapshot and schedules one background work item.
internal sealed class WristDiscovery : IDisposable
{
    internal sealed class Service
    {
        internal readonly int Http;
        internal readonly string Name;
        internal Service(int http,string name=null){Http=http;Name=name;}
    }

    sealed class State
    {
        internal readonly int Port;
        internal readonly string Marker;
        internal readonly float Scale;
        internal readonly WristProfile Profile;
        internal readonly float[] InitialContacts;
        internal readonly bool Stereo;
        internal readonly long Stamp=Stopwatch.GetTimestamp();
        internal State(int port,string marker,float scale,State old,Node parameters)
        {
            Port=port; Marker=marker; Scale=scale;
            if(marker!=null)Profile=old?.Marker==marker && old.Scale==scale ? old.Profile : WristProfile.Parse(marker,scale);
            if(Profile?.ContactPose==true)
            {
                Stereo=Field(parameters,"MMW_Stereo") is Node;
                InitialContacts=new float[9];
                for(int i=0;i<9;i++)
                {
                    string key="MMW_T"+"ABC"[i/3]+"_SenderLocalPosition"+"XYZ"[i%3];
                    var item=Field(parameters,key) as Node;
                    if(!(Field(item,"VALUE") is object[] a && a.Length==1 &&
                        float.TryParse(Convert.ToString(a[0],CultureInfo.InvariantCulture),NumberStyles.Float,
                            CultureInfo.InvariantCulture,out InitialContacts[i])))InitialContacts[i]=float.NaN;
                }
            }
        }
    }

    readonly Func<IEnumerable<Service>> locate;
    readonly long interval;
    volatile State state;
    int pending,session;
    long next;
    bool enabled;
    internal int Port=>state?.Port??9000;
    internal bool StereoSupported(WristProfile expected)
    {
        var s=state;
        return s!=null && s.Stereo && ReferenceEquals(s.Profile,expected) &&
            Stopwatch.GetTimestamp()-s.Stamp<Stopwatch.Frequency*3;
    }
    internal float[] InitialContacts(WristProfile expected)
    {
        var s=state;
        return s!=null && ReferenceEquals(s.Profile,expected)?s.InitialContacts:null;
    }
    internal WristDiscovery()
    {
        locate=LocalServices;
        interval=Stopwatch.Frequency*1600/1000;
    }
    internal WristDiscovery(Func<IEnumerable<Service>> locate,int period)
    {
        this.locate=locate;
        interval=Stopwatch.Frequency*period/1000;
    }

    internal WristProfile Poll(bool active)
    {
        if(!active){Dispose();return null;}
        enabled=true;
        var now=Stopwatch.GetTimestamp();
        var current=state;
        if(current!=null && now-current.Stamp>5*Stopwatch.Frequency)
        {
            if(ReferenceEquals(state,current))state=null;
            current=state;
        }
        if(now>=next && Interlocked.CompareExchange(ref pending,1,0)==0)
        {
            next=now+interval;
            int id=Volatile.Read(ref session);
            ThreadPool.QueueUserWorkItem(_=>Refresh(id));
        }
        return current?.Profile;
    }

    public void Dispose()
    {
        if(!enabled)return;
        enabled=false;
        Interlocked.Increment(ref session);
        state=null;
        next=0;
    }

    void Refresh(int id)
    {
        State found=null;
        bool temporaryFailure=false;
        try
        {
            foreach(var service in locate())
            {
                if(id!=Volatile.Read(ref session))return;
                try
                {
                    if(service.Http<1024 || service.Http>65535)continue;
                    Node info=Request(service.Http,"/?HOST_INFO",32768);
                    string name=Field(info,"NAME") as string;
                    if(name==null || !name.StartsWith("VRChat-Client",StringComparison.OrdinalIgnoreCase) ||
                        (service.Name!=null && name!=service.Name) ||
                        (Field(info,"OSC_TRANSPORT") is string t && !t.Equals("UDP",StringComparison.OrdinalIgnoreCase)) ||
                        !(Field(info,"OSC_PORT") is int port) || port<1024 || port>65535)continue;
                    if(id!=Volatile.Read(ref session))return;
                    Node avatar=Request(service.Http,"/avatar",2*1024*1024);
                    var fields=Field(avatar,"CONTENTS") as Node;
                    var parameters=Field(Field(fields,"parameters") as Node,"CONTENTS") as Node;
                    string marker=null;
                    if(parameters!=null)
                    {
                        foreach(string key in parameters.Keys)
                        {
                            if(!WristProfile.IsMarker(key))continue;
                            if(marker!=null){marker=null;break;} // Ambiguous installation.
                            marker=key;
                        }
                    }
                    float scale=Value(parameters,"ScaleFactor");
                    if(scale<=0)
                    {
                        float eye=Value(fields,"eyeheight");
                        scale=eye>0?-eye:1;
                    }
                    found=new State(port,marker,scale,state,parameters);
                    break;
                }
                catch(WebException e) when (e.Status==WebExceptionStatus.Timeout ||
                    e.Status==WebExceptionStatus.RequestCanceled || e.Status==WebExceptionStatus.ReceiveFailure)
                {
                    // A missed reply must not snap the watch back to the controller.
                    // Poll expires the last successful observation after five seconds.
                    temporaryFailure=true;
                }
                catch(Exception e) when (e is WebException || e is IOException ||
                    e is ArgumentException || e is InvalidOperationException || e is FormatException) {}
            }
        }
        // Discovery must never terminate the audio or overlay process.
        catch(Exception) {}
        finally
        {
            if(id==Volatile.Read(ref session))
            {
                if(found!=null || !temporaryFailure)state=found;
                if(id!=Volatile.Read(ref session))state=null;
            }
            Interlocked.Exchange(ref pending,0);
        }
    }

    static object Field(Node map,string name)=>map!=null && map.TryGetValue(name,out var value)?value:null;
    static float Value(Node map,string name)
    {
        var item=Field(map,name) as Node;
        if(Field(item,"VALUE") is object[] a && a.Length==1 &&
            float.TryParse(Convert.ToString(a[0],CultureInfo.InvariantCulture),NumberStyles.Float,
                CultureInfo.InvariantCulture,out var n) && n>0 && n<=100)return n;
        return 0;
    }

    static Node Request(int port,string path,int limit)
    {
        var req=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:"+port+path);
        req.Proxy=null;
        req.AllowAutoRedirect=false;
        req.Timeout=req.ReadWriteTimeout=850;
        req.KeepAlive=false;
        req.Accept="application/json";
        // Bound total duration too, including a peer that trickles bytes.
        using var timer=new Timer(_=>req.Abort(),null,1500,Timeout.Infinite);
        using var reply=(HttpWebResponse)req.GetResponse();
        if(reply.StatusCode!=HttpStatusCode.OK || reply.ContentLength>limit)throw new InvalidDataException();
        using var input=reply.GetResponseStream();
        using var stream=new MemoryStream();
        byte[] buffer=new byte[8192];
        int n;
        while((n=input.Read(buffer,0,buffer.Length))>0)
        {
            if(stream.Length+n>limit)throw new InvalidDataException();
            stream.Write(buffer,0,n);
        }
        string json=Encoding.UTF8.GetString(stream.GetBuffer(),0,(int)stream.Length);
        return new JavaScriptSerializer{MaxJsonLength=limit,RecursionLimit=18}.DeserializeObject(json) as Node;
    }

    // Only the service announcement at the start of the active VRChat session
    // matters. Never parse social events, keep log lines, or log identifiers.
    const string Announcement="Advertising Service ";
    static readonly Regex Advertised=new Regex(
        @"^\d{4}\.\d\d\.\d\d \d\d:\d\d:\d\d\s+(?:Debug|Log)\s+-\s+Advertising Service (VRChat-Client-[a-zA-Z0-9]+) of type OSCQuery on (\d{1,5})\r?$",
        RegexOptions.Multiline|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));

    internal static Service Announced(string directory,DateTime started)
    {
        if(!Directory.Exists(directory))return null;
        FileInfo newest=null;
        foreach(var file in new DirectoryInfo(directory).EnumerateFiles("output_log_*.txt"))
        {
            if(file.CreationTimeUtc<started.AddSeconds(-2) || file.CreationTimeUtc>started.AddMinutes(3))continue;
            if(newest==null || file.CreationTimeUtc>newest.CreationTimeUtc)newest=file;
        }
        if(newest==null)return null;
        using var f=newest.Open(FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        byte[] bytes=new byte[65536];
        int len=f.Read(bytes,0,bytes.Length);
        string header=Encoding.UTF8.GetString(bytes,0,len);
        if(!header.Contains(Announcement))return null;
        var matches=Advertised.Matches(header);
        if(matches.Count==0)return null;
        var entry=matches[matches.Count-1];
        return new Service(int.Parse(entry.Groups[2].Value,CultureInfo.InvariantCulture),entry.Groups[1].Value);
    }

    [DllImport("iphlpapi.dll")]
    static extern uint GetExtendedTcpTable(IntPtr rows,ref int size,bool sort,int family,int table,uint reserved);

    // HTTP.sys may own HttpListener sockets on Windows. Use only a port
    // announced for this launch or explicitly owned by VRChat on loopback.
    // Accessed by at most one discovery worker. Avoid rereading the log
    // header on every refresh once the endpoint for this launch is known.
    int lastPid;
    long lastLaunch;
    Service cached;
    IEnumerable<Service> LocalServices()
    {
        var apps=Process.GetProcessesByName("VRChat");
        if(apps.Length!=1)
        {
            foreach(var app in apps)app.Dispose();
            yield break;
        }
        using var game=apps[0];
        Service announced=null;
        try
        {
            var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "AppData","LocalLow","VRChat","VRChat");
            var start=game.StartTime.ToUniversalTime();
            if(lastPid==game.Id && lastLaunch==start.Ticks)announced=cached;
            if(announced==null)
            {
                lastPid=game.Id;
                lastLaunch=start.Ticks;
                cached=null;
                announced=cached=Announced(dir,start);
            }
        }
        catch(Exception) {}
        if(announced!=null){yield return announced;yield break;}
        int size=0;
        const int AF_INET=2,OwnerPidListener=3;
        GetExtendedTcpTable(IntPtr.Zero,ref size,false,AF_INET,OwnerPidListener,0);
        if(size<4 || size>1024*1024)yield break;
        var table=Marshal.AllocHGlobal(size);
        try
        {
            if(GetExtendedTcpTable(table,ref size,false,AF_INET,OwnerPidListener,0)!=0)yield break;
            int count=Math.Min((size-4)/24,Marshal.ReadInt32(table)),sent=0;
            for(int i=0;i<count && sent<3;i++)
            {
                IntPtr row=IntPtr.Add(table,4+i*24);
                if(Marshal.ReadInt32(row,20)!=game.Id || Marshal.ReadInt32(row,4)!=0x0100007f)continue;
                int port=(Marshal.ReadByte(row,8)<<8)|Marshal.ReadByte(row,9);
                if(port<1024)continue;
                sent++;
                yield return new Service(port);
            }
        }
        finally{Marshal.FreeHGlobal(table);}
    }
}
