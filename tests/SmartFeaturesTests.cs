using System;
using System.IO;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing.Imaging;

namespace MixMic;

internal static class SmartFeaturesTests
{
    static int checks;
    static void Check(bool ok,string message)
    {
        if(!ok)throw new Exception(message);
        checks++;
    }

    const string Body="<tt xmlns='http://www.w3.org/ns/ttml' xmlns:m='urn:test'><body><div>"+
        "<p begin='00:01.20'><span begin='1200ms' end='1.6s'>Vert</span> <span begin='1.65s' end='2s'>menthe</span>"+
        "<span m:role='x-bg'>fond</span></p><p begin='00:00:02.30'>Azur</p></div></body></tt>";
    static void Words()
    {
        var set=TimedText.Parse(Body,"test","local");
        Check(set.Lines.Length==2 && set.Lines[0].Text=="Vert menthe","TTML spacing and roles");
        Check(set.Lines[0].Words[1].Start==5 && set.Lines[1].Time==2.3,"offsets");
        Check(Math.Abs(set.WordProgress(0,0,1.4)-.5)<.001 && set.WordProgress(0,0,1.61)==1,"explicit end");
        Check(TimedText.Seconds("01:70.00")<0 && TimedText.Seconds("NaN")<0,"invalid time");
        foreach(var bad in new[]{"<!DOCTYPE tt><tt/>","<tt/>",new string('x',TimedText.Limit+1),
            "<tt>"+new string(' ',1)+string.Concat(System.Linq.Enumerable.Repeat("<a>",35))})
        {
            bool refused=false;
            try{TimedText.Parse(bad,"","");}
            catch(Exception e) when(e is InvalidDataException || e is System.Xml.XmlException){refused=true;}
            Check(refused,"invalid XML");
        }
        var simulated=LyricsSet.ParseLrc("[00:01.00]Une étoile filante\n[00:04.00]Azur");
        var demo=new LyricsSet{State=LyricsSet.Synced,Lines=simulated};
        Check(simulated[0].Estimated && simulated[0].Words.Length==3,"line-only fallback");
        Check(demo.VisualWord(0,1.25,false)==0 && demo.VisualWord(0,3.8,false)==2,"visual progression");
        Check(demo.VisualWord(0,1.25,true)==-1 && !set.Lines[0].Estimated,"real timing preserved");
        Settings.LyricFlow=false;
        Check(demo.VisualWord(0,1.25,false)==-1 && set.VisualWord(0,1.4,false)==0,"optional estimates");
        Settings.LyricFlow=true;
        Check(simulated[0].Words[2].End<=4 && simulated[1].Words[0].End<8,"bounded fallback");
    }

    static void Offline()
    {
        Settings.LyricsOnline=false;
        using var m=new Media();
        var track=new NowPlaying{AppId="Spotify",Artist="Test",Title="Mire",Duration=100};
        m.Now=track;
        using var ly=new Lyrics(m){Enabled=true};
        bool blocked=false;
        try{ly.LinkTrack(track,"https://open.spotify.com/track/AAAAAAAAAAAAAAAAAAAAAA");}
        catch(InvalidDataException){blocked=true;}
        Check(blocked,"offline link refused");
        Settings.LyricsOnline=true;
        blocked=false;
        try{ly.LinkTrack(track,"https://example.invalid/track/AAAAAAAAAAAAAAAAAAAAAA");}
        catch(InvalidDataException){blocked=true;}
        Check(blocked,"unrelated link refused");
        Settings.LyricsOnline=false;
        string file=Path.Combine(Settings.Dir,"test.ttml");
        File.WriteAllText(file,Body);
        ly.Import(track,file);
        ly.Start();
        Check(SpinWait.SpinUntil(()=>ly.Current?.State==LyricsSet.Synced,2000),"local lyrics");
        Check(ly.Current.Source=="TTML · local" && ly.Requests==0,"offline priority");
        ly.RemoveLocal(track);
        Check(SpinWait.SpinUntil(()=>ly.Current?.State==LyricsSet.NotFound,2000),"remove");
        Check(ly.Requests==0,"offline requests");
        using var engine=new Engine("Spotify","Steam Streaming Microphone"){Duck=true,SmartGain=true};
        using var perf=new Perf();
        using var panel=new Panel(engine,new Vr(),m,perf){Lyrics=ly};
        Settings.ReduceMotion=true;Settings.Lyrics=true;
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
        foreach(var page in new[]{3,8})
        {
            typeof(Panel).GetMethod("Navigate",flags).Invoke(panel,new object[]{page,0});
            if(page==8)typeof(Panel).GetField("lyricOptions",flags).SetValue(panel,true);
            do{panel.Update();}while(panel.Busy);
            panel.Image.Save(page==3?"out/Dynamics.png":"out/Sources.png",ImageFormat.Png);
        }
    }

    // Only synthetic responses on an ephemeral loopback port. A delayed response
    // must not hold up the local lyrics or replace them after the user imports.
    static void SlowReply()
    {
        var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        Lyrics.ApiBase="http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port;
        try
        {
            using var m=new Media();
            m.Now=new NowPlaying{Title="Fixture",Artist="Test",Duration=100};
            Settings.LyricsOnline=true;
            using var ly=new Lyrics(m){Enabled=true};
            ly.RemoveLocal(m.Now);
            ly.Start();
            Check(SpinWait.SpinUntil(listener.Pending,4000),"mock started");
            using var tcp=listener.AcceptTcpClient();
            using var stream=tcp.GetStream();
            stream.ReadTimeout=2000;
            stream.Read(new byte[4096],0,4096);
            var file=Path.Combine(Settings.Dir,"test.lrc");
            File.WriteAllText(file,"[00:01.20]Corail");
            ly.Import(m.Now,file);
            Check(SpinWait.SpinUntil(()=>ly.Current?.Source=="LRC · local",1000),"import during slow response");
            byte[] data=Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
            stream.Write(data,0,data.Length);
            Thread.Sleep(520);
            Check(ly.Requests==1 && ly.Current.Lines[0].Text=="Corail","no stale request");
            ly.Enabled=false;
            ly.RemoveLocal(m.Now);
        }
        finally{listener.Stop();}
    }

    [STAThread]
    static void Main(string[] args)
    {
        L.Set("fr");
        Settings.Dir=Path.GetFullPath("out/FeatureFixtures");
        Directory.CreateDirectory(Settings.Dir);
        SmartAudioTests.Run();
        Words();Offline();
        if(args.Length>0)SlowReply();
        Console.WriteLine(checks+" lyric and player checks passed.");
    }
}
