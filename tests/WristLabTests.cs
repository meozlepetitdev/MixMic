using System;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Net.WebSockets;
using System.Threading;
using System.Text;
using System.Web.Script.Serialization;

namespace WristLab;

internal static class LabTests
{
    static int checks;
    static void Check(bool state,string text)
    {
        if(!state)throw new Exception(text);
        checks++;
    }

    internal static void ExerciseWindow(LabForm form)
    {
        form.ShowInTaskbar=false;
        form.Opacity=0;
        form.Shown+=(_,__)=>form.BeginInvoke((Action)(()=>{
            using var png=new Bitmap(form.ClientSize.Width,form.ClientSize.Height);
            form.DrawToBitmap(png,form.ClientRectangle);
            var key=typeof(LabForm).GetMethod("ProcessCmdKey",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
            key.Invoke(form,new object[]{new Message(),Keys.F5});
        }));
    }

    [STAThread]
    static void Main(string[] args)
    {
        try
        {
            if(args[0]=="--live")
            {
                LiveChecks(args[1]);
                return;
            }
            if(args[0]=="--cycle")
            {
                for(int i=1;i<args.Length;i++)
                {
                    var domain=AppDomain.CreateDomain("Cycle"+i);
                    try
                    {
                        var session=(LabSession)domain.CreateInstanceFromAndUnwrap(
                            typeof(LabSession).Assembly.Location,typeof(LabSession).FullName);
                        var next=session.Run(args[i],out string error);
                        Check(error==null && next==Path.GetFullPath(args[i]),"reload failed "+error);
                    }
                    finally {AppDomain.Unload(domain);}
                }
                Console.WriteLine(checks+" UI load and unload cycles passed.");
                return;
            }
            using var w=new WatchRuntime(args[0]);
            if(Array.IndexOf(args,"--bench")>=0)
            {
                w.Action("home");
                long first=WatchRuntime.Now;
                var elapsed=new double[600];
                int draws=0;
                for(int frame=-60;frame<elapsed.Length;frame++)
                {
                    if(frame==15)w.Action("message");
                    if(frame==340)w.Action("charge");
                    long sample=WatchRuntime.Now;
                    bool changed=w.Render(first+(frame+60)*Stopwatch.Frequency/60);
                    if(frame<0)continue;
                    elapsed[frame]=(WatchRuntime.Now-sample)*1000.0/Stopwatch.Frequency;
                    if(changed)draws++;
                }
                Array.Sort(elapsed);
                Console.WriteLine($"600 simulated frames, {draws} redraws, CPU render median {elapsed[299]:F2} ms, p95 {elapsed[569]:F2} ms, max {elapsed[599]:F2} ms");
                return;
            }
            using var ui=new LabForm(w);
            void Screenshot(string key)
            {
                using var canvas=new Bitmap(1160,832);
                using var graphics=Graphics.FromImage(canvas);
                graphics.Clear(Color.FromArgb(20,20,27));
                ui.DrawScene(graphics);
                canvas.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Lab-"+key+".png"),ImageFormat.Png);
            }
            long Now()=>Stopwatch.GetTimestamp();
            long At(double s)=>Now()+(long)(s*Stopwatch.Frequency);
            var p=new PointF(w.Image.Width*.5f,w.Image.Height*.5f);
            Check(w.Image.Width>0 && w.Image.Height>0,"image");
            string old=w.Song;
            w.Action("next");w.Render(Now());
            Check(old!=w.Song,"track");
            if(w.Island)
            {
                w.Render(At(.85));
                Screenshot("island");
                Check(ui.ToWatch(new PointF(329,450)) is PointF mapped && w.Hit(mapped)=="notice","mapped hit");
                Check(!ui.ToWatch(new PointF(0,0)).HasValue,"outside");
                Check(w.Hit(p)=="notice","song notice");
                w.Press(p);w.Release();
                w.Render(At(2));
                Check(!w.Capsule,"open from song");
                w.Action("home");w.Action("low");w.Render(Now());w.Render(At(1));
                var banner=new PointF(182,65);
                Check(w.Hit(banner)=="notice","battery banner");
                w.Press(banner);w.Release();w.Render(Now());
                Check(w.Screen=="Batteries","tracker details");
                w.Action("home");w.Action("message");w.Render(Now());w.Render(At(1));
                Check(w.Hit(banner)=="notice","external message");
                w.Action("home");w.Action("charge");w.Render(Now());
                w.Render(At(.62));w.Render(At(1.7));Check(w.CurrentNotice=="Power","charge");
                w.Pointer(null,false);w.Render(At(1.75));Screenshot("charge");
                w.Action("charge");w.Render(Now());w.Render(At(.62));w.Render(At(1.7));
                Check(w.Charge==2 && w.CurrentNotice=="Power","battery full");
                w.Action("charge");w.Render(Now());w.Render(At(.62));w.Render(At(1.7));
                Check(w.Charge==0 && w.CurrentNotice=="Power","unplug");
            }
            w.Action("home");w.Render(Now());
            if(w.Island)
            {
                Screenshot("watch");
                void Dial(string name)=>w.Image.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Wrist-"+name+".png"),ImageFormat.Png);
                Dial("player");
                if(w.Faces)
                    foreach(var name in new[]{"analog","digital","minimal","music"})
                    {
                        w.Action("face");w.Render(Now());Dial(name);
                    }
                if(w.Hit(new PointF(356,68))=="adjust")
                {
                    w.Press(new PointF(356,68));w.Release();w.Pointer(null,false);
                    w.Render(At(1));w.Render(At(2));Dial("placement");
                    w.Action("home");w.Render(Now());
                }
            }
            if(w.Glance)
            {
                w.Action("capsule");w.Render(At(2));Check(w.Capsule,"fold");
                Check(w.Hit(p)=="expand","expand hit");
                w.Press(p);w.Release();w.Render(At(2));
                Check(!w.Capsule,"unfold");
            }
            w.Action("home");w.Render(Now());
            // Ask the loaded version for the actual control. Its position
            // changed several times, including between 416 x 640 watches.
            {
                PointF play=PointF.Empty;
                for(int y=8;y<w.Image.Height && play.IsEmpty;y+=16)
                    for(int x=8;x<w.Image.Width;x+=16)
                        if(w.Hit(new PointF(x,y))=="play"){play=new PointF(x,y);break;}
                Check(w.Hit(play)=="play","native hit");
                w.Press(play);w.Release();w.Render(Now());
                Check(!w.Playing,"pause");
                w.Press(play);w.Release();w.Render(Now());
                Check(w.Playing,"resume");
            }
            if(w.Trackers){w.Action("low");w.Action("lost");w.Action("batteries");w.Render(Now());}
            if(w.Words){w.Action("words");w.Render(Now());Check(w.Screen=="Words","lyrics page");}
            if(w.Tools)
            {
                w.Action("volume");w.Render(Now());
                w.Press(new PointF(130,400));w.Pointer(new PointF(250,400),true);w.Release();w.Render(Now());
                w.Action("chrono");w.Render(Now());w.Action("alerts");w.Render(Now());
            }
            if(w.Entrance)
            {
                w.Action("intro");w.Render(At(.8));Check(w.Starting,"intro");
                w.Action("wake");w.Render(At(.3));
            }
            if(w.Lights){w.Action("night");w.Render(Now());}
            if(w.Black){w.Action("amoled");w.Render(Now());}
            if(w.Faces)for(int j=0;j<4;j++){w.Action("face");w.Action("visual");w.Render(At(.15));}
            w.Action("home");w.Render(Now());
            foreach(var size in new[]{new Size(1160,832),new Size(940,714),new Size(1592,882)})
            {
                ui.ClientSize=size;
                var middle=ui.Logical(new Point(size.Width/2,size.Height/2));
                Check(Math.Abs(middle.X-580)<.01 && Math.Abs(middle.Y-416)<.01,"window scaling");
            }
            Console.WriteLine($"{w.Version} · {w.Image.Width}x{w.Image.Height} · {checks} OK · Island {w.Island}, Glance {w.Glance}, Intro {w.Entrance}");
        }
        catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=1;}
    }

    static void LiveChecks(string path)
    {
        using var w=new WatchRuntime(path);
        const int port=42072;
        w.BeginLive(port);
        Check(w.Live && w.Listening && !w.OnlineLyrics,"live services");
        long start=WatchRuntime.Now;
        while(WatchRuntime.Now-start<4*Stopwatch.Frequency)
        {
            w.Render(WatchRuntime.Now);
            Thread.Sleep(25);
        }
        Console.WriteLine($"Windows session={w.HasSession}, Spotify={w.IsSpotify}, player error={w.WindowsError}, cover={w.Cover!=null}, playing={w.Playing}, VR={w.VrStatus}, meter={w.MeterStatus}");
        Check(!w.WindowsError,"Windows media reader failed");
        Check(!w.HasSession || w.SessionLabel=="Spotify" || w.SessionLabel=="Windows","real data only");
        Check(!w.Low && !w.Lost,"no fake trackers");
        w.Action("home");
        using var timeout=new CancellationTokenSource(5500);
        ClientWebSocket Connect(string origin,string client)
        {
            var socket=new ClientWebSocket();
            socket.Options.Proxy=null;
            socket.Options.SetRequestHeader("Origin",origin);
            try
            {
                socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/?client={client}"),timeout.Token).GetAwaiter().GetResult();
                return socket;
            }
            catch {socket.Dispose();throw;}
        }
        void Reject(string origin,string client)
        {
            try {using var unexpected=Connect(origin,client);Check(false,"origin accepted");}
            catch(WebSocketException){Check(true,"blocked");}
        }
        Reject("https://discord.com.example.org","Equicord");
        Reject("https://discord.com","Other");
        using var app=Connect("https://discord.com","Equicord");
        var json=new JavaScriptSerializer();
        string payload=json.Serialize(new{type=1,timeout=4,height=100,opacity=1,volume=.2,audioPath="default",
            title="Studio",content="Bonjour <b>@équipe</b>",useBase64Icon=true,icon=new string('a',98000),sourceApp="Vencord"});
        string frame=json.Serialize(new{sender="Vencord",target="xsoverlay",command="SendNotification",jsonData=payload,rawData=(string)null});
        var clean=MixMic.LocalNoticeSocket.Normalize(frame);
        Check(clean!=null && clean.Length<800 && clean.Contains("Bonjour") && clean.Contains("\"useBase64Icon\":false") && clean.Contains("\"icon\":\"\""),"drop oversized avatar");
        Check(MixMic.LocalNoticeSocket.Normalize(frame.Replace("SendNotification","PlaySound"))==null,"ignore non-message");
        byte[] bytes=Encoding.UTF8.GetBytes(frame);
        app.SendAsync(new ArraySegment<byte>(bytes,0,5000),WebSocketMessageType.Text,false,timeout.Token).GetAwaiter().GetResult();
        app.SendAsync(new ArraySegment<byte>(bytes,5000,bytes.Length-5000),WebSocketMessageType.Text,true,timeout.Token).GetAwaiter().GetResult();
        while(w.NotificationCount==0){timeout.Token.ThrowIfCancellationRequested(); Thread.Sleep(20);}
        w.Render(WatchRuntime.Now);
        if(w.Island)Check(w.CurrentNotice=="Message","native island Discord notification, current type "+w.CurrentNotice);
        else Check(w.Fallback.Contains("Bonjour"),"older watch side panel");
        Check(w.NotificationCount==1 && w.DiscordConnected,"Equicord active");
        w.ToggleDiscord();Check(!w.Listening && w.NotificationCount==0,"receiver stops");
        w.BeginDemo();w.Render(WatchRuntime.Now);
        Check(!w.Live && w.Song=="Après la pluie","return to demo");
        Console.WriteLine($"{checks} live checks OK.");
    }
}
