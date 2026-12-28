using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Diagnostics;
using System.Text;
using MixMic;

internal static class WristDiscoveryTests
{
    static int checks;
    static void Check(bool ok,string message)
    {
        if(!ok)throw new Exception(message);
        checks++;
    }

    sealed class LocalServer : IDisposable
    {
        internal readonly TcpListener Server=new TcpListener(IPAddress.Loopback,0);
        internal int Http=>((IPEndPoint)Server.LocalEndpoint).Port;
        internal volatile string Host="VRChat-Client-AABBCC", Data;
        internal volatile int Delay,Port=9021;
        internal readonly ManualResetEvent Started=new ManualResetEvent(false);
        volatile bool open=true;
        internal LocalServer()
        {
            Server.Start();
            new Thread(Run){ IsBackground=true }.Start();
        }
        void Run()
        {
            while(open)
            {
                try
                {
                    using var c=Server.AcceptTcpClient();
                    c.ReceiveTimeout=1000;
                    using var stream=c.GetStream();
                    var reader=new StreamReader(stream,Encoding.ASCII);
                    var path=reader.ReadLine().Split(' ')[1];
                    while(!string.IsNullOrEmpty(reader.ReadLine())){}
                    var body=path=="/?HOST_INFO"?
                        "{\"NAME\":\""+Host+"\",\"OSC_TRANSPORT\":\"UDP\",\"OSC_PORT\":"+Port+"}":
                        path=="/avatar"?Data:"{}";
                    int wait=Delay;
                    Started.Set();
                    if(wait>0)Thread.Sleep(wait);
                    var response=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: "+
                        body.Length+"\r\nConnection: close\r\n\r\n"+body);
                    stream.Write(response,0,response.Length);
                }
                catch(Exception e) when (e is IOException || e is SocketException || e is ObjectDisposedException){}
            }
        }
        public void Dispose(){open=false;Server.Stop();}
    }

    // Local watch centre -50, 0, -35 mm and an identity rotation.
    const string Key="MMW2_L_FFCE0000FFDD0000000000007FFF0044012C010400B40672";
    static string Body(string key,string scale="1.25",string eye="1.75",string extra="")=>
        "{\"CONTENTS\":{\"eyeheight\":{\"VALUE\":["+eye+"]},\"parameters\":{\"CONTENTS\":{"+
        "\"ScaleFactor\":{\"VALUE\":["+scale+"]},\""+key+"\":{\"TYPE\":\"T\"}"+extra+"}}}}";
    static WristProfile Wait(WristDiscovery w,Func<WristProfile,bool> ok,string label)
    {
        var t=Stopwatch.StartNew();
        WristProfile profile;
        do
        {
            profile=w.Poll(true);
            if(ok(profile)){Check(true,label);return profile;}
            Thread.Sleep(15);
        }while(t.ElapsedMilliseconds<3500);
        throw new Exception(label);
    }
    static void Main(string[] args)
    {
        var now=DateTime.UtcNow;
        string file=Path.Combine(args[0],"output_log_demo.txt");
        string log="2026.12.24 04:34:01 Debug      -  Advertising Service VRChat-Client-AABBCC of type OSCQuery on 53509\r\n";
        File.WriteAllText(file,"prefix "+log+log);
        Check(WristDiscovery.Announced(args[0],now)?.Http==53509,"advertisement");
        Check(WristDiscovery.Announced(args[0],now.AddMinutes(2))==null,"stale launch");
        File.WriteAllText(file,"prefix "+log+new string('x',66000)+"\n"+log);
        Check(WristDiscovery.Announced(args[0],now)==null,"bounded and anchored");
        using var s=new LocalServer { Data=Body(Key) };
        var service=new WristDiscovery.Service(s.Http,s.Host);
        using var w=new WristDiscovery(()=>new[]{service},60);
        Check(w.Poll(false)==null && w.Port==9000,"off");
        var first=Wait(w,p=>p?.Marker==Key && p.Scale==1.25f && p.Hand==1,"active");
        Check(w.Port==9021,"custom UDP port");
        s.Port=9022;
        var same=Wait(w,p=>p!=null && w.Port==9022,"port change");
        Check(ReferenceEquals(same,first),"preserve unchanged snapshot");
        Check(!first.IntegratedCase,"original Auto avatar keeps its existing case");
        s.Data=Body(Key.Replace("MMW2","MMW3"));
        Wait(w,p=>p?.IntegratedCase==true && p.Hand==1,"v3 selects integrated case");
        s.Data=Body(Key.Replace("MMW2","MMW4").Replace("0044","1018"),extra:
            ",\"MMW_TA_SenderLocalPositionX\":{\"VALUE\":[-0.032]},\"MMW_TC_SenderLocalPositionZ\":{\"VALUE\":[0.012]}");
        var proto=Wait(w,p=>p?.ContactPose==true && !p.IntegratedCase,"v4 keeps Unity case");
        var initial=w.InitialContacts(proto);
        Check(initial!=null && initial[0]==-.032f && initial[8]==.012f && float.IsNaN(initial[4]),"signed seed with absent fields");
        Check(w.InitialContacts(first)==null,"never seed from a different avatar");
        Check(Math.Abs(proto.Width-.0412f)<1e-6f,"v4 width in hundredths of mm");
        Check(!w.StereoSupported(proto),"original v4 without stereo cannot capture");
        s.Data=Body(proto.Marker,extra:",\"MMW_Stereo\":{\"TYPE\":\"F\"}");
        Wait(w,p=>ReferenceEquals(p,proto) && w.StereoSupported(p),"v4 local stereo parameter");
        Check(!w.StereoSupported(first),"wrong profile cannot borrow the stereo parameter");
        s.Data=Body(proto.Marker);
        Wait(w,p=>p!=null && !w.StereoSupported(p),"removed parameter invalidates stereo");
        s.Data=Body(Key,extra:",\""+Key.Replace("MMW2","MMW3")+"\":{}");
        Wait(w,p=>p==null,"mixed case profiles rejected");
        s.Data=Body(Key.Replace("_L_","_R_"),"null");
        Wait(w,p=>p!=null && p.Hand==2 && Math.Abs(p.Scale-1.75f/1.65f)<.0001f,"hand + eye fallback");
        s.Data=Body(Key,"null","null");
        Wait(w,p=>p!=null && p.Scale==1,"no scale fallback");
        s.Data=Body("Other");
        Wait(w,p=>p==null,"avatar without watch");
        s.Data=Body(Key.Replace("FFCE","000Q"));
        s.Port=9023;
        Wait(w,p=>p==null && w.Port==9023,"invalid marker");
        s.Data=Body(Key);
        Wait(w,p=>p!=null,"reload");
        s.Data=Body(Key,extra:",\""+Key.Replace("_L_","_R_")+"\":{}");
        Wait(w,p=>p==null,"ambiguous profile");
        s.Data=Body(Key);
        Wait(w,p=>p!=null,"reload 2");
        s.Host="VRChat-Client-OTHER";
        Wait(w,p=>p==null && w.Port==9000,"wrong host");
        s.Host=service.Name;
        Wait(w,p=>p!=null,"reconnect");
        s.Data="not json";
        Wait(w,p=>p==null,"bad JSON");
        s.Data=Body(Key);
        Wait(w,p=>p!=null,"after invalid response");
        s.Data=Body("MMW2_R_00320000FFDD0000000000007FFF00440127011C00CC0672","1");
        var fixture=Wait(w,p=>p?.Hand==2 && Math.Abs(p.Lower-.284f)<.00001,"right SDK robot");
        Check(Math.Abs(fixture.Offset[3]-.05f)<.00001,"right SDK robot offset");
        s.Data=Body(Key,"1");
        Wait(w,p=>p?.Hand==1,"back to left");
        s.Started.Reset();
        s.Delay=400;
        Thread.Sleep(100);
        w.Poll(true);
        Check(s.Started.WaitOne(1200),"slow server");
        var watch=Stopwatch.StartNew();
        for(int i=0;i<10000;i++)w.Poll(true);
        Check(watch.ElapsedMilliseconds<200,"watch thread blocked");
        Check(w.Poll(false)==null && w.Port==9000,"disable during query");
        Thread.Sleep(470);
        s.Delay=0;
        Check(w.Poll(true)==null,"old response leaked");
        Wait(w,p=>p?.Marker==Key,"reactivation");
        Console.WriteLine("OSCQuery: "+checks+" checks passed (local fake server).");
    }
}
