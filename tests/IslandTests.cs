using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MixMic;

internal static class IslandTests
{
    static int checks;
    static void Check(bool ok,string message)
    {
        if(!ok)throw new InvalidOperationException(message);
        checks++;
    }

    private const string Frame="{\"target\":\"xsoverlay\",\"command\":\"SendNotification\",\"jsonData\":\"{\\\"title\\\":\\\"<b>Prêt</b>\\\",\\\"timeout\\\":46,\\\"sourceApp\\\":\\\"Studio\\\",\\\"content\\\":\\\"Reçu\\\"}\"}";
    private static async Task SocketTest()
    {
        var feed=new IslandFeed();
        using var server=new IslandServer(feed);
        Check(!server.Running,"off by default");
        server.Enable(true);
        Check(server.Running,"local listener unavailable");
        using var limit=new CancellationTokenSource(5500);
        using var client=new ClientWebSocket();
        client.Options.Proxy=null;
        await client.ConnectAsync(new Uri("ws://127.0.0.1:42071/?client=IslandTests"),limit.Token);
        byte[] bytes=Encoding.UTF8.GetBytes(Frame);
        await client.SendAsync(new ArraySegment<byte>(bytes,0,9),WebSocketMessageType.Text,false,limit.Token);
        await client.SendAsync(new ArraySegment<byte>(bytes,9,bytes.Length-9),WebSocketMessageType.Text,true,limit.Token);
        while(feed.Waiting==0)await Task.Delay(20,limit.Token);
        var item=feed.Take(Stopwatch.GetTimestamp());
        Check(item.Title=="Prêt" && item.Body=="Reçu" && item.Source=="Studio" && item.Seconds==10,"valid XSOverlay frame");
        using var browser=new ClientWebSocket();
        browser.Options.Proxy=null;
        browser.Options.SetRequestHeader("Origin","https://example.org");
        bool denied=false;
        try{await browser.ConnectAsync(new Uri("ws://127.0.0.1:42071/?client=Browser"),limit.Token);}
        catch(WebSocketException){denied=true;}
        Check(denied,"browser denied");
        server.Enable(false);
        Check(!server.Running && feed.Until==0,"shutdown");
        server.Enable(true);
        Check(server.Running,"restart");
    }

    private static void CheckBlackSurfaces(Engine engine,Media media)
    {
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".png");
        try
        {
            using var photo=new Bitmap(256,256);
            using(var g=Graphics.FromImage(photo))g.Clear(Color.Magenta);
            photo.Save(path,System.Drawing.Imaging.ImageFormat.Png);
            Wallpaper.Use(Wallpaper.Read(path,false));
            Settings.WristImage=true;
            Settings.BackgroundDim=0;
            Settings.SmartGlance=Settings.SmartIsland=true;
            media.SetCover(new Bitmap(photo));
            Check(Wallpaper.Active && media.CoverPalette!=null,"wallpaper and cover fixtures");
            media.Now.Duration=180;
            long tick=Stopwatch.Frequency*130;
            foreach(WatchLight light in Enum.GetValues(typeof(WatchLight)))
            foreach(bool amoled in new[]{false,true})
            foreach(bool colors in new[]{true,false})
            {
                Settings.Light=light;
                Settings.WristAmoled=amoled;
                Settings.IslandColors=colors;
                Settings.Face=(WatchFace)((amoled?2:0)+(colors?1:0));
                var time=new DateTime(2026,1,1,light==WatchLight.Auto?23:12,45,0);
                var feed=new IslandFeed();
                using var watch=new WristView(engine,media){Inbox=feed};
                void Frame(bool reduced)
                {
                    tick+=Stopwatch.Frequency/36;
                    watch.RenderFrame(time,tick,reduced,34);
                }
                void Black(int x,int y)
                {
                    var c=watch.Image.GetPixel(x,y);
                    Check(c.ToArgb()==Color.Black.ToArgb(),$"non-black at {x},{y}: {c}, {light}, amoled={amoled}, colors={colors}, {feed.Current?.Kind}");
                }
                void Compact()
                {
                    var r=watch.WatchBounds;
                    Black(208,(int)Math.Ceiling(r.Top)+4);
                    Black(208,(int)Math.Floor(r.Bottom)-5);
                    Black((int)Math.Ceiling(r.Left)+4,320);
                    Black((int)Math.Floor(r.Right)-5,320);
                    Check(watch.Image.GetPixel(0,320).A==0,"outside transparent");
                    Check(watch.At(new PointF(r.Left+2,r.Top+2))=="","transparent corner inert");
                }
                watch.SetExpanded(false,tick,true);
                Frame(true);
                Compact();
                foreach(IslandKind kind in Enum.GetValues(typeof(IslandKind)))
                {
                    void Send()=>feed.Post(new IslandNotice {Key="test:"+tick,Kind=kind,Title="MixMic",Source="TEST",Body="Test",
                        Battery=12,Slot=BodySlot.LeftFoot,Seconds=4},tick);
                    watch.Hover="notice";
                    Send();
                    Frame(true);
                    Compact();
                    Check(watch.At(new PointF(200,320))=="notice","compact notice active");
                    feed.Dismiss();
                    Frame(true);
                    watch.SetExpanded(true,tick,true);
                    Send();
                    Frame(true);
                    if(kind==IslandKind.Song)
                        Check(feed.Current==null && watch.At(new PointF(180,75))!="notice","open player suppresses song banner");
                    else
                    {
                        Check(feed.Current?.Kind==kind,"visible banner for "+kind);
                        Black(208,13);
                        Black(15,68);
                        Black(400,68);
                        Black(208,122);
                        Check(watch.At(new PointF(12,10))=="","banner corner inert");
                    }
                    feed.Dismiss();
                    watch.SetExpanded(false,tick,true);
                    Frame(true);
                    if(amoled || !colors)continue;
                    Send();
                    for(int i=0;i<80;i++)
                    {
                        if(i==40)feed.Dismiss();
                        Frame(false);
                        Compact();
                    }
                    Check(watch.WatchBounds.Width==272,"rest after closing");
                }
            }
        }
        finally
        {
            Wallpaper.Use(null);
            media.SetCover(null);
            if(File.Exists(path))File.Delete(path);
        }
    }

    static void CheckPower()
    {
        long tick=Stopwatch.Frequency;
        string folder=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        try
        {
            var history=new TrackerHistory(folder);
            var meter=new TrackerRuntime(history);
            var device=new VrDeviceStatus("Tracker",40,true){Serial="test-ankle",Tracker=true};
            void Read(int minute,int level)
            {
                device.Battery=level;
                TrackerHistory.Observe(meter,device,minute*60*tick);
            }
            for(int i=0;i<10;i++)
            {
                Read(i,40+i/2);
                Check(device.MinutesToFull<0,"charge needs a reliable window");
            }
            Read(10,45);
            Check(device.MinutesToFull==110 && device.MinutesLeft<0,"learn charge slope");
            history.Flush();
            meter=new TrackerRuntime(new TrackerHistory(folder));
            Read(11,50);
            Check(device.MinutesToFull==100,"charging history survives restart");
            device.Charging=false;
            Read(12,50);
            Check(device.MinutesToFull<0 && device.MinutesLeft<0,"charge and discharge isolated");
            device.Charging=true;
            Read(13,100);
            Check(device.MinutesToFull<0,"no countdown after full charge");
            device.Serial="";
            Read(14,50);
            Check(device.MinutesToFull<0,"anonymous device never inherits charge history");
        }
        finally
        {
            if(Directory.Exists(folder))
            {
                File.Delete(Path.Combine(folder,"tracker-rates.txt"));
                Directory.Delete(folder);
            }
        }
        var feed=new IslandFeed();
        void Sample(int sec,int battery,int minutes,bool charging=false)=>feed.Observe(null,new[]{
            new VrDeviceStatus("Tracker",battery,charging){Tracker=true,Serial="ankle",Slot=BodySlot.LeftFoot,
                MinutesLeft=charging?-1:minutes,MinutesToFull=charging?minutes:-1}},sec*tick);
        Sample(1,23,25);
        Check(feed.Waiting==0,"no premature warning");
        Sample(2,20,20);
        Check(feed.Take(2*tick)?.Predictive==true,"predictive alert before percentage threshold");
        Sample(3,19,15);
        Check(feed.Current.Minutes==15 && feed.Waiting==0,"refresh without repeated ETA");
        Sample(4,19,90,true);
        Check(feed.ShouldClose(4*tick),"charging cancels prediction");
        feed.Dismiss();
        Check(feed.Take(5*tick)?.Minutes==90,"show estimated charge time");
        feed.Clear();
        Sample(6,15,40);
        Check(feed.Take(6*tick)?.Predictive==false,"ordinary threshold preserved");
        feed.Dismiss();
        Sample(606,8,20);
        Check(feed.Take(606*tick)?.Predictive==true,"slow device later reaches time threshold");
        feed.Clear();
        Sample(607,10,20);
        Check(feed.Waiting==1,"one alert for simultaneous thresholds");
        Settings.BatteryAlertsEnabled=false;
        Sample(608,10,15);
        Check(feed.Waiting==0,"disable both alerts");
        Settings.BatteryAlertsEnabled=true;
    }

    static void CheckFriendExport()
    {
        const string id="usr_00000000-0000-4000-8000-000000000001";
        const string other="usr_00000000-0000-4000-8000-000000000002";
        const string header="UserID,DisplayName,Memo\r\n";
        var csv=FriendExport.Parse("\uFEFF"+header+id+",\"Mira, 李\",\"Memo \"\"secret\"\", "+other+"\"\r\n"+id+",Mira,\r\n");
        Check(csv.Count==1 && csv.Contains(id),"VRCX deduplicated and ignored names and memos");
        var json=FriendExport.Parse("{\"friends\":[\""+id+"\",\""+other+"\"]}");
        Check(json.Count==2 && json.Contains(id) && json.Contains(other),"VRCX JSON");
        Check(FriendExport.Parse("Mira\nMira\n"+id,true).Count==2,"legacy TXT");
        foreach(var bad in new[]{"","copied by accident",header,header+id+",Mira,\nwrong,Mira,",
            "{\"friends\":[]}","{\"friends\":[null]}","{\"friends\":[\""+id+"\",\"oops\"]}"})
        {
            bool rejected=false;
            try{FriendExport.Parse(bad);}catch(InvalidDataException){rejected=true;}
            Check(rejected,"protect previous friend list");
        }
        var events=new System.Collections.Generic.List<string>();
        using var log=new VrChatLog((name,kind)=>events.Add(kind+" "+name),csv);
        const string prefix="2026.01.01 12:00:00 Log        -  [Behaviour] OnPlayer";
        log.Accept(prefix+"Joined Mira ("+other+")",DateTime.UtcNow);
        log.Accept(prefix+"Joined Renamed ("+id+")",DateTime.UtcNow);
        log.Accept(prefix+"Left Renamed ("+id+")",DateTime.UtcNow);
        Check(string.Join("|",events)=="join Renamed|leave Renamed","ID follows renamed friends only");
    }

    static void CheckIslandMotion()
    {
        long T(double s)=>(long)((500+s)*Stopwatch.Frequency);
        var local=new DateTime(2026,1,1,10,0,0);
        using var engine=new Engine("Spotify",Engine.DefaultDevice){MicFound=true};
        using var media=new Media{Now=new NowPlaying{Title="Fixture",Artist="MixMic",Duration=90}};
        var feed=new IslandFeed((tone,volume)=>{});
        Settings.SmartGlance=Settings.SmartIsland=true;
        using var watch=new WristView(engine,media){Inbox=feed};
        watch.SetExpanded(false,T(0),true);
        void Sleeve(Color color)
        {
            var image=new Bitmap(160,160);
            using(var g=Graphics.FromImage(image))g.Clear(color);
            media.SetCover(image);
        }
        bool Draw(double s,bool reduced=false)=>watch.RenderFrame(local,T(s),reduced,1);
        Sleeve(Color.Coral);
        Draw(0,true);
        int quiet=watch.Image.GetPixel(136,341).ToArgb();
        engine.VoicePeak=.3f;
        Draw(.1,true);
        Check(quiet!=watch.Image.GetPixel(136,341).ToArgb() && !watch.IsAnimating,"voice indicator follows meter without a reduced-motion loop");
        engine.VoiceMuted=true;
        Draw(.101,true);
        Check(quiet==watch.Image.GetPixel(136,341).ToArgb(),"mute removes activity immediately");
        Sleeve(Color.Aqua);
        Draw(.2);
        Draw(.3);
        Check(watch.IsAnimating && watch.Image.GetPixel(113,320).A==255,"solid artwork handoff");
        Sleeve(Color.Gold);
        Draw(.31);
        Draw(2);
        Draw(2.1);
        Check(watch.Image.GetPixel(113,320).ToArgb()==Color.Gold.ToArgb() && !watch.IsAnimating,"latest artwork settles after rapid skip");
        feed.Post(new IslandNotice{Key="charge",Kind=IslandKind.Power,Title="Tracker",Battery=46,
            Glyph="charge",Minutes=90,Seconds=4},T(3));
        Draw(3);
        Draw(3.75);
        Check(watch.IsAnimating && watch.WatchBounds.Height>=139,"charging pulse after unfolding");
        Draw(5);
        Draw(5.1);
        Check(!Draw(5.2) && !watch.IsAnimating,"no permanent charging loop");
    }

    static void CheckBursts(Engine e,Media m)
    {
        int sounds=0;
        var feed=new IslandFeed((tone,volume)=>sounds++);
        var time=new DateTime(2026,1,1,14,25,0);
        long T(double sec)=>(long)((200+sec)*Stopwatch.Frequency);
        IslandNotice Message(int n)=>new IslandNotice{Key=(n%2==0?"app:":"vrc:join:")+n,Kind=IslandKind.Message,
            Tone=n%2==0?1:13,Source=n%2==0?"Discord":"VRChat",Title="Sender"+n,Body="Hello "+n,
            Seconds=4,Volume=1};
        Settings.IslandSound=true;
        Settings.GroupMessages=true;
        Settings.SmartGlance=Settings.SmartIsland=true;
        using var watch=new WristView(e,m){Inbox=feed};
        watch.SetExpanded(false,T(0),true);
        feed.Post(Message(0),T(0));
        watch.RenderFrame(time,T(0),false,0);
        watch.RenderFrame(time,T(.85),false,0);
        var box=watch.WatchBounds;
        Check(box.Width==396 && box.Height==176,"burst banner open");
        for(int i=1;i<=9;i++)
        {
            long now=T(.85+i*.045);
            feed.Post(Message(i),now);
            watch.RenderFrame(time,now,false,0);
            Check(feed.Waiting<=1 && watch.WatchBounds==box,"stable burst silhouette");
        }
        watch.RenderFrame(time,T(1.7),false,0);
        Check(feed.Current?.Count==10 && feed.Current.Title=="Sender9" && feed.Current.Mixed &&
            feed.Waiting==0 && sounds==1,"one opening, one sound, latest of ten across sources");
        Check(watch.WatchBounds==box && watch.Image.GetPixel(208,238).ToArgb()==Color.Black.ToArgb() &&
            watch.At(new PointF(200,320))=="notice","AMOLED burst and hit area");
        Settings.Streamer=true;
        watch.RenderFrame(time,T(2.2),true,0);
        Check(feed.Current.MaskedTitle!="Sender9" && !watch.IsAnimating,"streamer and reduced motion");
        Settings.Streamer=false;
        var urgent=Message(10);
        urgent.Warning=true;urgent.Tone=11;
        feed.Post(urgent,T(2.3));
        watch.RenderFrame(time,T(2.31),false,0);
        Check(feed.Current==urgent && sounds==2 && watch.WatchBounds==box,"priority interrupts without folding");
        watch.RenderFrame(time,T(6.4),false,0);
        Check(feed.Current?.Count==10 && watch.WatchBounds==box && sounds==2,"resume silently after priority");
        feed.Clear();
        feed.Post(Message(0),T(12));
        for(int i=1;i<110;i++)feed.Post(Message(i),T(12));
        Check(feed.Waiting==1 && feed.Take(T(12)).Count==110 && sounds==3,"hidden wrist burst stays bounded");
        feed.Clear();
        var silent=Message(0);silent.Volume=0;
        feed.Post(silent,T(20));
        feed.Post(Message(1),T(20.1));
        feed.Post(Message(2),T(20.2));
        Check(sounds==4,"first eligible chime only");
        var call=Message(3);call.Call=true;call.Tone=4;
        feed.Post(call,T(20.3));
        Check(feed.Waiting==2 && feed.Take(T(20.4))==call && sounds==5,"calls remain separate");
        feed.Clear();
        feed.Post(Message(0),T(21));
        feed.Take(T(21));
        var pending=Message(1);
        pending.Avatar=new Bitmap(4,4);
        feed.Post(pending,T(21.1));
        feed.Post(urgent,T(21.2));
        feed.Dismiss(entireBurst:true);
        Check(pending.Avatar==null && feed.Waiting==1 && feed.Take(T(21.3))==urgent,
            "dismiss burst during refresh does not replay or discard a priority alert");
        feed.Clear();
        int before=sounds;
        for(int i=0;i<5;i++)
            feed.Post(new IslandNotice{Key="power:"+i,Kind=IslandKind.Power,Title="Tracker "+i,
                DeviceId=i.ToString(),Glyph="charge",Seconds=3,NotBefore=T(23.5)},T(23));
        Check(feed.Take(T(23.1))==null && sounds==before,"no chime before cable settles");
        feed.Observe(null,Array.Empty<VrDeviceStatus>(),T(23.6));
        Check(sounds==before+1 && feed.Waiting==5,"one hardware chime");
        Check(feed.Take(T(24)).DeviceId=="0" && feed.Take(T(27),sameSurface:true).DeviceId=="1" &&
            sounds==before+1,"distinct hardware targets in one shell without replay");
        feed.Clear();
        before=sounds;
        Parallel.For(0,40,i=>feed.Post(Message(i),T(30+i*.001)));
        Check(feed.Waiting==1 && feed.Take(T(30.1)).Count==40 && sounds==before+1,"concurrent mixed sources");
        feed.Clear();
        feed.Post(Message(0),T(31));
        feed.Post(Message(1),T(34));
        Check(feed.Waiting==2,"three seconds starts a new mixed burst");
        feed.Clear();
        var thread=Message(0);
        feed.Post(thread,T(40));
        var reply=Message(2);reply.Title=thread.Title;
        feed.Post(reply,T(45.9));
        Check(feed.Waiting==1 && feed.Take(T(46)).Count==2,"six-second Discord conversation window");
        feed.Clear();
        Settings.IslandSound=false;
    }

    static void CheckEvents()
    {
        var received=new System.Collections.Generic.List<string>();
        using var log=new VrChatLog((name,kind)=>received.Add(kind+" "+name),new[]{"usr_amy","Mira"});
        const string prefix="2026.01.01 12:00:00 Log        -  ";
        var start=new DateTime(2026,1,1,12,0,0,DateTimeKind.Utc);
        void Behaviour(string text,int second)=>log.Accept(prefix+"[Behaviour] "+text,start.AddSeconds(second));
        Behaviour("Entering Room: Studio",0);
        Behaviour("OnPlayerJoined Amy (usr_amy)",1);
        Behaviour("OnPlayerJoined Other (usr_other)",14);
        Behaviour("OnPlayerJoined Mira (usr_mira)",16);
        Behaviour("OnPlayerJoined Mira (usr_mira)",17);
        Behaviour("OnPlayerLeft Amy (usr_amy)",18);
        Behaviour("OnDisconnected: DisconnectByClientLogic",20);
        Behaviour("OnConnectedToMaster",21);
        Behaviour("Entering Room: Rooftop",22);
        Behaviour("OnDisconnected: ServerTimeout",42);
        Behaviour("OnConnectionFail: Timeout",43);
        Check(string.Join("|",received)=="world Studio|join Mira|leave Amy|world Rooftop|network VRChat","room, friends, silent transfer, one network alert");
        received.Clear();
        foreach(string type in new[]{"boop","invite","requestInvite","friendRequest","inviteResponse","requestInviteResponse"})
        {
            string row=prefix+"Received Notification: <Notification from username:Mira, sender user id: usr_test to usr_local of type: "+type+", id: not_"+type+", m seen:False>";
            log.Accept(row,start);
            log.Accept(row,start);
            log.Accept(row.Replace("not_","old_").Replace("seen:False","seen:True"),start);
        }
        Check(received.Count==6 && received[0]=="boop Mira" && received[2]=="requestInvite Mira","six supported events, no duplicates or seen events");
        var feed=new IslandFeed();
        foreach(var pair in new[]{("boop",2),("invite",3),("world",10),("network",11),("error",11),("join",13),("leave",14),("offline",14)})
        {
            feed.PostVrChat("VRChat",pair.Item1,false);
            var item=feed.Take(Stopwatch.GetTimestamp());
            Check(item?.Tone==pair.Item2 && item.Warning==(pair.Item2==11) && item.Volume==0,"VRChat sound "+pair.Item1);
            feed.Dismiss();
        }
        var serializer=new System.Web.Script.Serialization.JavaScriptSerializer();
        string Event(string title,string body)=>LocalNoticeSocket.Normalize(serializer.Serialize(new{
            sender="Vencord",target="xsoverlay",command="SendNotification",jsonData=serializer.Serialize(new{
                title,content=body,sourceApp="Vencord",volume=.22,timeout=4})}));
        var dm=IslandNotice.Parse(Event("Mira","Un message"),"Equicord");
        var call=IslandNotice.Parse(Event("Mira is calling you...","Incoming call"),"Equicord");
        Check(dm?.Tone==1 && dm.Volume==.22f && dm.Source=="Discord","XSOverlay message sound and volume");
        Check(call?.Tone==4 && call.Call && call.Title=="Mira","XSOverlay call sound");
        long tick=Stopwatch.Frequency;
        var inbox=new IslandFeed();
        void Send(string title,int i)=>inbox.Post(IslandNotice.Parse(Event(title,"Message "+i),"Equicord"),tick*i);
        Send("Mira",1); Send("Mira",2);
        Check(inbox.Waiting==1 && inbox.Take(2*tick)?.Count==2,"two queued messages merge");
        Send("Mira",3);Send("Mira",4);Send("Mira",5);
        var update=inbox.RefreshGroup(5*tick);
        Check(update?.Count==5 && update.Body=="Message 5" && inbox.Waiting==0 && !inbox.ShouldClose(7*tick),"live burst replaces text");
        Send("Mira (Studio, #chat)",6);
        var multi=inbox.RefreshGroup(6*tick);
        Check(multi?.Count==6 && multi.Mixed && multi.Title=="Mira (Studio, #chat)" && inbox.Waiting==0,
            "summarize the newest channel in place");
        Send("Mira",13);
        Check(inbox.Take(13*tick)?.Count==1 && inbox.Waiting==0,"burst expires");
        inbox.Clear();
        Settings.GroupMessages=false;
        Send("Mira",1);Send("Mira",2);
        Check(inbox.Waiting==2,"opt out");
        Settings.GroupMessages=true;
        Settings.SmartDnd=true;
        Check(!inbox.Quiet(dm),"DND off outside VR");
        inbox.BusyInVr=true;
        Check(inbox.Quiet(dm) && !inbox.Quiet(call) && !inbox.Quiet(new IslandNotice{Kind=IslandKind.Lost}) &&
            !inbox.Quiet(new IslandNotice{Kind=IslandKind.Battery}),"DND keeps critical alerts");
        Settings.SmartDnd=false;
    }

    // Explicit, local-only smoke test. Never print log text, names, IDs or paths.
    static void ReplayLogs()
    {
        string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            @"AppData\LocalLow\VRChat\VRChat");
        var counts=new System.Collections.Generic.SortedDictionary<string,int>();
        int logs=0,received=0;
        foreach(string path in Directory.EnumerateFiles(folder,"output_log_*.txt"))
        {
            using var log=new VrChatLog((_,kind)=>counts[kind]=counts.TryGetValue(kind,out int n)?n+1:1,null);
            logs++;
            foreach(string line in File.ReadLines(path))
            {
                if(line.Length<36 || line.Length>8192 || line[0]!='2')continue;
                if(line.Contains("Received Notification:"))received++;
                if(line.Contains("[Behaviour]") || line.Contains("Received Notification:"))
                    log.Accept(line,DateTime.UtcNow);
            }
        }
        Console.WriteLine($"Files {logs}, incoming notification lines {received}");
        foreach(var pair in counts)Console.WriteLine(pair.Key+" "+pair.Value);
    }

    static void Main(string[] args)
    {
        if(Array.IndexOf(args,"--local-replay")>=0){ReplayLogs();return;}
        if(Array.IndexOf(args,"--count-friends")>=0){Console.WriteLine("Local friend count: "+VrChatLog.LoadFriends().Count);return;}
        L.Set("fr");
        Settings.IslandSound=false;
        CheckPower();
        CheckFriendExport();
        CheckEvents();
        foreach(string name in NotificationSound.Keys)
        {
            using var sound=typeof(NotificationSound).Assembly.GetManifestResourceStream("Chime."+name+".wav");
            Check(sound!=null && sound.Length>44 && sound.Length<=144044,"embedded chime "+name);
        }
        var social=new IslandNotice{Kind=IslandKind.Message,Source="Discord",Title="Alice (Server, #room)",Body="Alice et @Marco"};
        social.PrepareMask();
        Check(social.MaskedTitle=="A•••e" && social.MaskedBody=="A•••e et @M•••o","streamer mask");
        for(int i=0;i<=100;i++)
        {
            float p=i/100f;
            var island=Vr.WristFade(p,true);
            var dial=Vr.WristFade(p,false);
            Check(island.Opacity==(p==0?0:1) && island.Brightness==p,"opaque SteamVR island fade");
            Check(dial.Opacity==p && dial.Brightness==1,"restore full dial tint");
        }
        Check(IslandNotice.Parse(Frame.Replace("SendNotification","PlayAudio"),"ignored")==null,"unknown command");
        Check(IslandNotice.Parse(Frame.Replace("xsoverlay","another"),"ignored")==null,"wrong target");
        Check(IslandNotice.Parse("{malformed","ignored")==null,"invalid JSON");
        Check(IslandNotice.Parse(new string('a',8193),"ignored")==null,"large message");
        var feed=new IslandFeed();
        long T(double sec)=>(long)((100+sec)*Stopwatch.Frequency);
        Settings.GroupMessages=false;
        for(int i=0;i<20;i++)feed.Post(IslandNotice.Parse(Frame.Replace("Prêt","Prêt"+i),"x"),T(0));
        Check(feed.Waiting==8,"bounded");
        Settings.GroupMessages=true;
        Check(feed.Take(T(25))==null,"expire hidden messages");
        var song=new NowPlaying{AppId="Spotify",Title="One",Playing=true,CanToggle=true};
        VrDeviceStatus[] Tracker(int battery,TrackerState state=TrackerState.Normal,bool charging=false)=>new[]{
            new VrDeviceStatus("Tracker",battery,charging){Tracker=true,Index=3,Serial="island-1",Slot=BodySlot.LeftFoot,Signal=state}};
        feed.Observe(song,Tracker(98),T(1));
        Check(feed.Waiting==0,"startup");
        var two=song.Copy();two.Title="Two";
        feed.Observe(two,Tracker(97),T(2));
        Check(feed.Take(T(2))?.Title=="Two","new track");
        feed.Observe(two,Tracker(15),T(2.5));
        Check(feed.ShouldClose(T(2.5)),"tracker priority");
        feed.Dismiss();
        Check(feed.Take(T(3))?.Battery==15,"low battery");
        feed.Observe(two,Tracker(14),T(4));
        Check(feed.Waiting==1,"only the interrupted song remains");
        Check(feed.Current.Battery==14,"refresh active battery");
        feed.Observe(two,Tracker(13,charging:true),T(4.5));
        Check(feed.ShouldClose(T(4.5)),"charging");
        feed.Dismiss();
        var resumed=feed.Take(T(4.5));
        Check(resumed?.Title=="Two" && resumed.Seconds==2.5 && resumed.Volume==0,"resume unread song without replaying sound");
        feed.Dismiss();
        feed.Observe(two,Tracker(32,TrackerState.Lost),T(5));
        feed.Observe(two,Tracker(32),T(7));
        Check(feed.Waiting==1 && feed.Take(T(7))?.Kind==IslandKind.Restored,"no obsolete loss");
        feed.Clear();
        feed.Observe(song,Tracker(27),T(8));
        feed.Observe(song,Tracker(28,charging:true),T(9));
        Check(feed.Take(T(9.1))==null,"filter cable bounce");
        Check(feed.Take(T(9.6))?.Glyph=="charge","charging");
        feed.Observe(song,Tracker(29,charging:true),T(9.8));
        Check(feed.Current.Battery==29 && feed.Waiting==0,"update charge in place");
        feed.Observe(song,Tracker(100,charging:true),T(10));
        Check(feed.ShouldClose(T(10)),"replace charging");
        feed.Dismiss();
        Check(feed.Take(T(11))?.Glyph=="check","100 percent");
        feed.Dismiss();
        feed.Observe(song,Tracker(100),T(12));
        Check(feed.Take(T(13))?.Glyph=="battery","unplug");
        feed.Dismiss();
        feed.Observe(song,Array.Empty<VrDeviceStatus>(),T(14));
        Check(feed.Take(T(14))?.Kind==IslandKind.Lost,"disconnect");
        feed.Dismiss();
        feed.Observe(song,Tracker(98),T(15));
        Check(feed.Take(T(15))?.Kind==IslandKind.Restored,"reconnect");
        feed.Clear();
        var headset=new[]{new VrDeviceStatus("Casque",73,false,true)};
        var powered=new[]{new VrDeviceStatus("Casque",74,true,true)};
        feed.Observe(song,headset,T(16));
        feed.Observe(song,powered,T(17));
        Check(feed.Take(T(18))?.Source=="CASQUE","headset charge");
        feed.Dismiss();
        var paused=song.Copy();paused.Playing=false;
        feed.Observe(paused,powered,T(19));
        Check(feed.Take(T(20))?.Glyph=="pause","pause event");
        feed.Dismiss();
        feed.Observe(song,powered,T(21));
        Check(feed.Take(T(22))?.Glyph=="play","resume event");
        feed.Clear();
        for(int i=1;i<=30;i++)feed.Status("volume","SPOTIFY","Volume",i+" %","volume",T(23+i*.02),.4);
        Check(feed.Waiting==1 && feed.Take(T(23.8))==null && feed.Take(T(24.1))?.Body=="30 %","volume coalescing");
        feed.Clear();
        Settings.Light=WatchLight.Day;
        Settings.SmartGlance=true;
        Settings.IslandTrackers=true;
        using var e=new Engine("Spotify",Engine.DefaultDevice);
        using var m=new Media();
        m.Now=song;
        using var w=new WristView(e,m){Inbox=feed,Devices=Tracker(12)};
        w.ObserveIsland(T(0));
        w.OnVisible(0,true,T(0),false);
        var time=new DateTime(2026,12,22,15,12,0);
        bool Draw(double sec,bool reduced=false)=>w.RenderFrame(time,T(sec),reduced,31);
        Draw(0);
        for(int i=1;i<=36;i++){
            Draw(i/36.0);
            Check(w.WatchBounds.Width<=416 && w.WatchBounds.Height<=150,"contained animation");
        }
        Check(w.At(new PointF(200,320))=="notice" && w.At(new PointF(200,110))=="","hit area");
        Check(!Draw(1.3),"static notification is cached");
        w.Click("notice");
        Draw(1.4,true);
        Check(w.At(new PointF(125,140))=="body","tracker deep link");
        w.Click("back");
        feed.Post(IslandNotice.Parse(Frame,"app"),T(2));
        Draw(2,true);
        Check(w.At(new PointF(180,75))=="notice" && w.At(new PointF(201,367))=="play","full dial keeps transport");
        Check(!w.IsAnimating,"reduce motion");
        w.Click("notice");
        Draw(3,true);
        Check(w.At(new PointF(180,75))=="tools","clock opens tools");
        w.Click("tools");
        Draw(3.2,true);
        feed.Post(new IslandNotice{Kind=IslandKind.Battery,Key="test",Title="Tracker",Battery=8,Seconds=3},T(4));
        Draw(4,true);
        Check(w.At(new PointF(180,75))=="notice","notification over tools");
        w.Click("notice");
        Draw(4.1,true);
        Check(w.At(new PointF(125,140))=="body","tracker deep link from tools");
        CheckBursts(e,m);
        CheckIslandMotion();
        CheckBlackSurfaces(e,m);
        using(var live=new WristView(e,m){Inbox=new IslandFeed()})
        {
            Settings.SmartGlance=Settings.SmartIsland=Settings.LiveGlance=true;
            m.Now=new NowPlaying{Title="Live",Playing=true,CanToggle=true,Duration=120,At=DateTime.UtcNow};
            live.OnVisible(0,true,T(10),true);
            live.RenderFrame(time,T(10),true,30);
            Check(live.IslandScale==Settings.IslandSize && live.WatchBounds.Height==206,"live activity geometry");
            Check(live.At(new PointF(337,365))=="island-play" && live.At(new PointF(145,290))=="notice","live play target");
            live.ObserveIsland(T(10));
            var before=live.WatchBounds;
            Settings.GroupMessages=false;
            foreach(string title in new[]{"Second","Third"})
            {
                var next=m.Now.Copy();
                next.Title=title;
                next.Artist="Singer";
                m.Now=next;
                live.ObserveIsland(T(10.08));
            }
            live.RenderFrame(time,T(10.1),false,0);
            Check(live.Inbox.Current?.Title=="Third" && live.Inbox.Waiting==0,"rapid changes coalesce in place");
            Check(live.IsAnimating && live.WatchBounds==before && live.At(new PointF(337,365))=="island-play","stable music touch area");
            live.RenderFrame(time,T(10.18),false,1);
            Check(live.WatchBounds==before && live.Image.GetPixel(208,222).ToArgb()==Color.Black.ToArgb(),"AMOLED stays open during transition");
            live.RenderFrame(time,T(10.25),true,1);
            live.RenderFrame(time,T(10.26),true,1);
            Check(!live.IsAnimating && live.WatchBounds==before,"reduce motion settles mid-song transition");
            var stopped=m.Now.Copy();
            stopped.Playing=false;
            m.Now=stopped;
            live.ObserveIsland(T(10.3));
            live.RenderFrame(time,T(10.3),true,1);
            Check(live.Inbox.Waiting==0 && live.At(new PointF(337,365))=="island-play" &&
                live.Inbox.Until>T(11),"paused activity keeps resume button, no duplicate banner");
            Settings.GroupMessages=true;
            live.Click("notice");
            live.RenderFrame(time,T(11),true,31);
            Check(live.IslandScale==1 && !live.Capsule,"title opens normal sized watch");
            live.Click("session"); live.Click("run"); live.Click("back");
            live.OnVisible(0,true,T(12),true);
            live.RenderFrame(time,T(12),true,32);
            Check(live.At(new PointF(337,365))=="island-timer","timer takes precedence");
            live.Click("island-timer");
            var elapsed=live.TimerElapsed;
            System.Threading.Thread.Sleep(10);
            Check(elapsed==live.TimerElapsed,"timer pauses from island");
        }
        if(Array.IndexOf(args,"--socket")>=0)SocketTest().GetAwaiter().GetResult();
        Console.WriteLine(checks+" Smart Island checks passed.");
    }
}
