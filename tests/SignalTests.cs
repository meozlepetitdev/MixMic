using System;
using System.Text;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace MixMic;

internal static class SignalTests
{
    const string Id="usr_00000000-0000-4000-8000-000000000001";
    static int checks;
    static void Check(bool flag,string message)
    {
        if(!flag)throw new Exception(message);
        checks++;
    }

    [STAThread]
    static void Main(string[] args)
    {
        L.Set("fr");
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var key=new RSACng(3072);
        string modulus=Convert.ToBase64String(key.ExportParameters(false).Modulus);
        var json=new JavaScriptSerializer();
        byte[] Pack(long issued,long expires,bool damage=false)
        {
            var alerts=new[]{new{hash=SignalList.Hash(Id),until=now+120}};
            var raw=Encoding.UTF8.GetBytes(json.Serialize(new {version=1,issued,expires,alerts}));
            byte[] sig=key.SignData(raw,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            if(damage)sig[0]^=1;
            return Encoding.UTF8.GetBytes(json.Serialize(new{payload=Convert.ToBase64String(raw),signature=Convert.ToBase64String(sig)}));
        }
        var bytes=Pack(now,now+3600);
        var list=SignalList.Parse(bytes,now,0,modulus);
        const string Owner="usr_00000000-0000-4000-8000-000000000003";
        Check(SignalLocal.ParseProfile("https://vrchat.com/home/user/"+Id)==Id,"trusted profile link");
        Check(SignalLocal.ParseProfile("https://example.invalid/"+Id)==null,"reject unknown host");
        Check(SignalLocal.Normalize(Id+","+Owner+","+Id+",x")==Id+","+Owner,"normalized unique IDs");
        Check(SignalLocal.ReportUrl(Id)==SignalFeed.Origin+"/#report="+Id && SignalLocal.ReportUrl("name")==null,"fragment only");
        var records=new SignalLocal();
        for(int i=1;i<=40;i++)
        {
            string userId="usr_00000000-0000-4000-8000-"+i.ToString("D12");
            records.Arrived(userId,"Sample");records.Alerted(userId,"Sample");
        }
        Check(records.Entries(1).Length==32 && records.Entries(2).Length==24,"bounded history");
        var candidate=records.Entries(1)[0];
        records.Clear(roomOnly:true);
        Check(!records.CanReport(candidate) && records.Entries(2).Length==24,"room-scoped selection");
        records.ClearHistory();
        Check(records.Entries(2).Length==0,"clear history");
        string login="2026.01.01 00:00:00 Debug      -  [Authentication - Test] Preforming post login checks for Name ("+Owner+")";
        Check(VrChatLog.LoginAccount(login)==Owner && VrChatLog.LoginAccount("chat "+login)==null,"anchored local account");
        string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string journal=Path.Combine(root,"synthetic.log");
            string secondLogin=login.Replace(Owner,Id);
            File.WriteAllText(journal,login+"\r\n"+new string('x',16050)+"\n"+new string('z',60)+"\n"+secondLogin+"\r\n");
            Check(VrChatLog.ReadAccount(journal)==Id,"last login spans a read boundary");
            File.WriteAllText(journal,new string('x',32768)+login+"\n"+login);
            Check(VrChatLog.ReadAccount(journal)==Owner,"skip long line and read final login");
            File.WriteAllText(journal,new string('x',1048576)+"\n"+login);
            Check(VrChatLog.ReadAccount(journal)==null,"bounded profile scan");
            Check(SignalList.Hash(Id.Replace("001","ABC"))==SignalList.Hash(Id.Replace("001","abc")),"canonical ID");
            string path=Path.Combine(root,"test.vrcset"),ledger=Path.Combine(root,"test.queue");
            string manual=Owner.PadRight(64)+"005\r\n";
            File.WriteAllText(path,manual);
            int Run(bool game,long t,bool on=true)=>SignalHides.Reconcile(path,ledger,Owner,new[]{Id,Owner,"name"},list,t,on,()=>game);
            Check(Run(true,now)==1 && File.ReadAllText(path)==manual,"defer until exit");
            Check(Run(false,now)==0 && File.ReadAllText(path)==manual+Id.PadRight(64)+"004\r\n","targeted hide only");
            Check(File.ReadAllText(ledger+".bak")==manual,"recoverable backup");
            SignalLocal.Trust(Id,true);
            Run(false,now);
            Check(File.ReadAllText(path)==manual,"trust reverses automatic hide");
            Run(false,now);
            Check(File.ReadAllText(path)==manual,"trust suppresses hide");
            SignalLocal.Trust(Id,false);
            Run(false,now);
            Run(false,now+121);
            Check(File.ReadAllText(path)==manual,"expired alert removed");
            foreach(string code in new[]{"004","005"})
            {
                string text=Id.PadRight(64)+code+"\r\n";
                File.WriteAllText(path,text);
                Run(false,now);Run(false,now,false);
                Check(File.ReadAllText(path)==text,"preserve existing "+code);
            }
            File.WriteAllText(path,manual);
            Run(false,now);Run(false,now,false);
            Check(File.ReadAllText(path)==manual,"undo after disabling");
            Run(false,now);
            File.WriteAllText(path,manual);Run(false,now);
            Check(File.ReadAllText(path)==manual,"manual change wins");
            File.WriteAllText(path,"invalid");
            try{Run(false,now);throw new Exception("malformed file accepted");}
            catch(InvalidDataException){Check(File.ReadAllText(path)=="invalid","unknown format untouched");}
        }
        finally{Directory.Delete(root,true);}
        Check(NotificationSound.Keys[NotificationSound.Signal]=="signal","dedicated sound");
        Check(Settings.Option(new System.Collections.Generic.Dictionary<string,string>{{"mask","32768"}},"mask",65535)==32768,"16th mute bit");
        Check(list.Contains(Id,now),"reported player");
        Check(!list.Contains(Id,now+120),"expiry");
        Check(!list.Contains(Id.Replace("001","002"),now) && !list.Contains("Pixel",now),"avoid aliases");
        void Reject(byte[] data,long floor=0)
        {
            try{SignalList.Parse(data,now,floor,modulus);}
            catch(InvalidDataException){checks++;return;}
            throw new Exception("accepted invalid feed");
        }
        Reject(bytes,now+1);
        Reject(Pack(now,now+180000));
        Reject(Pack(now-200,now-1));
        Reject(Pack(now+350,now+3600));
        Reject(Pack(now,now+3600,true));
        Reject(new byte[SignalList.Limit+1]);
        int hits=0;
        using var log=new VrChatLog((name,kind)=>{},new string[0]);
        log.Joined=(id,name)=>{if(list.Contains(id,now))hits++;};
        void Event(string line)=>log.Accept("2026.01.01 12:00:00 Log        -  [Behaviour] "+line,DateTime.UtcNow);
        Event("Entering Room: Fiction");
        Event($"OnPlayerJoined Pixel ({Id})");
        Event($"OnPlayerJoined Pixel ({Id})");
        Check(hits==1,"one alert for nonfriend on arrival");
        Event($"OnPlayerLeft Pixel ({Id})");
        Event($"OnPlayerJoined NewName ({Id})");
        Check(hits==2,"return with changed name");
        Settings.IslandSound=false;
        Settings.Streamer=true;
        Settings.SmartIsland=true;
        var feed=new IslandFeed();
        using var server=new IslandServer(feed);
        string shown=null;
        server.Alert=(name,demo)=>shown=name;
        server.TestSignal();
        Check(shown!=null && shown!="Pixel","streamer privacy");
        var notice=feed.Take(Stopwatch.GetTimestamp());
        Check(notice?.Warning==true && !notice.CanGroup && notice.Volume==0,"priority on wrist, no double sound");
        Settings.SmartIsland=false;
        shown=null;
        server.TestSignal();
        Check(shown!=null && feed.Waiting==0,"headset without wrist");
        const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Instance;
        Settings.Streamer=false;
        Settings.SignalAlerts=true;
        var cached=new SignalFeed();
        var feedType=typeof(SignalFeed);
        var confirm=feedType.GetMethod("ConfirmCached",Hidden);
        var cacheFile=Path.GetTempFileName();
        try
        {
            File.SetLastWriteTimeUtc(cacheFile,DateTime.UtcNow.AddHours(-2));
            void ExpectReject()
            {
                try{confirm.Invoke(cached,new object[]{cacheFile});}
                catch(TargetInvocationException ex) when(ex.InnerException is InvalidDataException){checks++;return;}
                throw new Exception("accepted 304 without valid cached list");
            }
            ExpectReject();
            feedType.GetField("etag",Hidden).SetValue(cached,"test");
            feedType.GetField("current",Hidden).SetValue(cached,SignalList.Parse(Pack(now-20,now-1),now-10,0,modulus));
            ExpectReject();
            feedType.GetField("current",Hidden).SetValue(cached,list);
            feedType.GetField("failed",Hidden).SetValue(cached,true);
            confirm.Invoke(cached,new object[]{cacheFile});
            Check(cached.Current==list && cached.Current.Expires==now+3600 && cached.Match(Id),"304 retains signed expiry");
            Check(cached.Status.StartsWith("Liste vérifiée") && File.GetLastWriteTimeUtc(cacheFile)>DateTime.UtcNow.AddMinutes(-1),"304 clears failure");
            Check(cached.CanRefresh,"manual refresh available");
            feedType.GetField("manualAfter",Hidden).SetValue(cached,now+60);
            Check(!cached.CanRefresh && cached.Cooldown>0,"manual cooldown");
        }
        finally{File.Delete(cacheFile);}
        shown=null;
        var type=typeof(IslandServer);
        log.Joined=(id,name)=>type.GetMethod("Joined",Hidden).Invoke(server,new object[]{id,name});
        log.Left=id=>type.GetMethod("Left",Hidden).Invoke(server,new object[]{id});
        log.ResetRoom=()=>type.GetMethod("ResetRoom",Hidden).Invoke(server,null);
        void Pump()=>type.GetMethod("PumpSignals",Hidden).Invoke(server,null);
        void Flush()
        {
            type.GetField("showAfter",Hidden).SetValue(server,0L);
            Pump();
        }
        Event("Entering Room: Trial");
        Event($"OnPlayerJoined Pixel ({Id})");
        Pump();
        Check(shown==null,"no unverified alert");
        typeof(SignalFeed).GetField("current",Hidden).SetValue(server.Signals,list);
        Pump();Flush();
        Check(shown=="Pixel","cold start arrival checked after signature verification");
        Check(server.Local.Entries(2).Length==1,"one alert in session");
        shown=null;
        Event("Entering Room: List refresh");
        var earlier=SignalList.Parse(Pack(now-10,now+3600),now+130,0,modulus);
        feedType.GetField("current",Hidden).SetValue(server.Signals,earlier);
        Pump();
        Event($"OnPlayerJoined Pixel ({Id})");
        Flush();
        Check(shown==null,"no match before refresh");
        feedType.GetField("current",Hidden).SetValue(server.Signals,list);
        Pump();Flush();
        Check(shown=="Pixel","newly matched recent arrival");
        shown=null;
        feedType.GetField("current",Hidden).SetValue(server.Signals,SignalList.Parse(bytes,now,0,modulus));
        Pump();Flush();
        Check(shown==null,"no duplicate after refresh");
        SignalLocal.Trust(Id,true);
        shown=null;
        Event("Entering Room: Trusted");
        Event($"OnPlayerJoined Pixel ({Id})");
        Flush();
        Check(shown==null && server.Local.Entries(2).Length==2,"trusted user has no alert");
        SignalLocal.Trust(Id,false);
        shown=null;
        Event("Entering Room: Trial2");
        Event($"OnPlayerJoined Pixel ({Id})");
        Event($"OnPlayerLeft Pixel ({Id})");
        Flush();
        Check(shown==null,"cancel on departure");
        Event($"OnPlayerJoined Pixel ({Id})");
        Event("Entering Room: Trial3");
        Flush();
        Check(shown==null,"cancel on room change");
        Event($"OnPlayerJoined Pixel ({Id})");
        Settings.SignalAlerts=false;
        Flush();
        Check(shown==null,"cancel on opt out");
        Check(server.Local.Entries(1).Length==0 && server.Local.Entries(2).Length==0,"clear private memory on opt out");
        string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"SignalPreview");
        Directory.CreateDirectory(dir);
        using(var card=Vr.SignalCard("Pixel",false))card.Save(Path.Combine(dir,"alerte.png"),ImageFormat.Png);
        using var engine=new Engine("Spotify","Steam Streaming Microphone");
        using var media=new Media();
        using var perf=new Perf();
        using var panel=new Panel(engine,new Vr(),media,perf){IslandServer=server};
        typeof(Panel).GetMethod("Navigate",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(panel,new object[]{11,12});
        do{panel.Update();}while(panel.Busy);
        panel.Image.Save(Path.Combine(dir,"options.png"),ImageFormat.Png);
        Settings.SignalAlerts=true;
        Settings.ReduceMotion=true;
        server.Local.Arrived(Id,"Pixel");
        server.Local.Arrived(Owner,"Astra");
        typeof(Panel).GetMethod("SelectSignal",Hidden).Invoke(panel,new object[]{1});
        do{panel.Update();}while(panel.Busy);
        panel.Image.Save(Path.Combine(dir,"arrivals.png"),ImageFormat.Png);
        using var watch=new WristView(engine,media){SignalPeople=server.Local};
        watch.PreviewScreen("alerts");
        watch.Render();
        watch.Click("signal-report");
        watch.Render();
        watch.Image.Save(Path.Combine(dir,"signal-watch.png"),ImageFormat.Png);
        watch.Click("report-0");
        watch.Render();
        watch.Image.Save(Path.Combine(dir,"signal-confirm.png"),ImageFormat.Png);
        Check(watch.At(new System.Drawing.PointF(210,551))=="report-open","confirmation on wrist");
        Settings.Streamer=true;
        watch.Render();
        Check(watch.At(new System.Drawing.PointF(210,551))!="report-open","streamer prevents reporting");
        if(args.Length>0)
        {
            SignalList.Parse(File.ReadAllBytes(args[0]),now);
            Console.WriteLine("Signature of the downloaded feed verified.");
        }
        Console.WriteLine(checks+" Signal VR checks passed.");
    }
}
