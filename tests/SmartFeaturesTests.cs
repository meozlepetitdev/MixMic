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
        const string yaml="version: '1.0'\nlines:\n  - text: 'Vert vert'\n    words:\n      - text: Vert\n        start_ms: 1000\n      - start_ms: 3000\n        text: vert\n    start_ms: 1000\n    end_ms: 4700\n  - start_ms: 5000\n    text: Suite";
        var real=Lyrics.ReadLyricsFile(yaml,"fixture");
        Check(real!=null && real.Lines.Length==2 && !real.Lines[0].Estimated,"native lyricsfile");
        Check(real.VisualWord(0,2.95,false)==0 && real.VisualWord(0,3,false)==1,"word starts");
        Check(real.Lines[0].Words[1].Start==5 && real.Lines[0].Words[1].End==4.7,"word range");
        Check(real.Lines[1].Words.Length==0,"no simulated words");
        Check(Lyrics.ReadLyricsFile(yaml.Replace("3000","500"),"bad")==null,"reject reversed timestamps");
        var song=new NowPlaying{Title="Fixture",Artist="Mint",Duration=90};
        const string hit="{\"title\":\"Fixture\",\"artist\":\"Mint\",\"duration\":90,\"isrc\":\"FRABC2600001\"}";
        string search="{\"hits\":["+hit.Replace("90","125")+","+hit+"]}";
        Check(Lyrics.RedMatch(song,search)=="FRABC2600001","lrc.red duration");
        Check(Lyrics.RedMatch(song,search.Replace("Mint","Other"))==null,"lrc.red artist");
        Check(Lyrics.RedMatch(song,search.Replace("FRABC2600001","../other"))==null,"lrc.red invalid ISRC");
        Check(Lyrics.RedMatch(song,search.Replace("Fixture","Fixture - Live"))==null,"lrc.red alternate version");
        var set=TimedText.Parse(Body,"test","local");
        var duet=TimedText.Parse("<tt xmlns:m='urn:test'><body><div m:agent='a'><p begin='4s' end='5s'>Bleu</p><p m:agent='b' begin='9s'>Vert</p><p begin='18s'>Ocre</p></div></body></tt>","fixture","local");
        Check(!duet.Lines[0].SecondVoice && duet.Lines[1].SecondVoice && !duet.Lines[2].SecondVoice,"duet agent inheritance");
        Check(duet.Interlude(-1,2)==.5f && duet.Interlude(0,7)==.5f,"known instrumental gaps");
        Check(duet.Interlude(1,13)<0 && duet.Interlude(0,4.9)<0,"do not assume unknown note ends");
        Settings.LyricOffsetMs=-250;
        Check(LyricsSet.CaptionTime(3)==2.75,"caption delay");
        Settings.LyricOffsetMs=250;
        Check(LyricsSet.CaptionTime(3)==3.25,"caption advance");
        Settings.LyricOffsetMs=0;
        Lyrics.CacheText("fixture","yaml\n"+yaml);
        Check(Lyrics.Cached("fixture")?.Lines[0].Words[1].Time==3,"persistent word cache");
        Lyrics.CacheText("fixture","ttml\n"+Body);
        Check(Lyrics.Cached("fixture")?.Source=="lrc.red","cache replacement");
        Lyrics.CacheText("fixture","ttml\n<bad>");
        Check(Lyrics.Cached("fixture")==null,"reject invalid cache");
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
        Settings.LyricFlow=true;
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
    static void Reply(TcpListener server,string prefix,string body)
    {
        Check(SpinWait.SpinUntil(server.Pending,4000),"expected "+prefix);
        using var client=server.AcceptTcpClient();
        using var stream=client.GetStream();
        stream.ReadTimeout=2000;
        using var reader=new StreamReader(stream);
        Check(reader.ReadLine().StartsWith("GET "+prefix),"route "+prefix);
        while(!string.IsNullOrEmpty(reader.ReadLine())){}
        byte[] response=Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nConnection: close\r\nContent-Length: "+Encoding.UTF8.GetByteCount(body)+"\r\n\r\n"+body);
        stream.Write(response,0,response.Length);
    }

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
            foreach(bool valid in new[]{true,false})
            {
                using var red=new Lyrics(m){Enabled=true,RedBase=Lyrics.ApiBase+"/"};
                red.RemoveLocal(m.Now);
                red.Start();
                Reply(listener,"/api/",@"{""syncedLyrics"":""[00:01.20]Corail""}");
                Reply(listener,"/search.json?q=Fixture%20Test",@"{""hits"":[{""title"":""Fixture"",""artist"":""Test"",""duration"":100,""isrc"":""FRABC2600001""}]}");
                Reply(listener,"/s/FRABC2600001.ttml",valid?Body:"<bad>");
                Check(SpinWait.SpinUntil(()=>red.Current?.State==LyricsSet.Synced,4000),"online sync");
                Check(red.Current.Source==(valid?"lrc.red":"LRCLIB"),"provider priority and fallback");
            }
            using var ly=new Lyrics(m){Enabled=true,RedBase=null};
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
