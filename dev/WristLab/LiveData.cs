using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using System.Web.Script.Serialization;
using MixMic;

namespace WristLab;

internal sealed partial class WatchRuntime
{
    object player, lastSong, lastCover, liveLyrics;
    PreviewReceiver discord;
    VrChatLog gameLog;
    public bool CanVrChat=>Method(Of(feed),"PostVrChat",3)!=null;
    public bool VrChatOn=>gameLog!=null;
    public string GameStatus=>gameLog==null?"Désactivé":gameLog.Attached?"En écoute":"En attente";
    SteamSensors steam;
    SpotifyMeter meter;
    long nextMedia, nextSensors;
    int notifications;
    volatile string fallback;
    long fallbackEnd;
    public bool Live => player!=null;
    public bool PreferSpotify {get;private set;}=true;
    public bool OnlineLyrics => liveLyrics!=null;
    public bool HasSession => Live && lastSong!=null;
    public bool Listening => discord?.Running==true;
    public int NotificationCount=>Volatile.Read(ref notifications);
    public bool DiscordConnected=>Listening && discord.Connections>0;
    public string DiscordStatus=>discord?.Shared==true?"Via MixMic":discord?.Failed==true?"Port occupé":!Listening?"Désactivé":
        DiscordConnected?"Connecté":"En écoute";
    public string VrStatus=>steam?.Status??"Indisponible";
    public string SessionLabel=>!Live?"Démo":Get(player,"Error") is string err && err!=""?"Erreur Windows":
        lastSong==null?"En attente":IsSpotify?"Spotify":"Windows";
    public string Fallback => Now<Interlocked.Read(ref fallbackEnd)?(privatePreview?"Discord · Message":fallback??""):"";
    public bool IsSpotify=>(Get(lastSong,"AppId") as string)?.IndexOf("Spotify",StringComparison.OrdinalIgnoreCase)>=0;
    public bool CanTransport(string action)=>!Live || Get(lastSong,action=="prev"?"CanPrevious":action=="next"?"CanNext":"CanToggle") is true;
    public bool HasLyrics=>Get(liveLyrics,"Current") is object current && Get(current,"State") is int state && state==1;
    public string MeterStatus=>meter?.Status??"Indisponible";
    internal bool WindowsError=>Get(player,"Error") is string error && error.Length>0;

    static void ClearAudio(object engine)
    {
        Set(engine,"MicFound",false);
        Set(engine,"SourceFound",false);
        Set(engine,"Enabled",false);
        Set(engine,"VoiceMuted",false);
        var spotify=Get(engine,"Spotify");
        Set(spotify,"pending",-1f);Set(spotify,"measured",-1f);Set(spotify,"Muted",false);
    }
    void EmptyDevices()
    {
        if(Trackers && T("VrDeviceStatus") is Type t)Set(watch,"Devices",Array.CreateInstance(t,0));
    }
    void SetArtwork(Bitmap copy)
    {
        if(Method(Of(media),"SetCover",1)!=null)Call(media,"SetCover",(object)copy);
        else
        {
            var old=Get(media,"Cover") as Bitmap;
            if(!Set(media,"Cover",copy))copy?.Dispose();
            old?.Dispose();
        }
    }
    public void BeginLive(int port=42071)
    {
        if(Live)return;
        Release();
        nextMedia=nextSensors=0;
        Charge=0;full=low=lost=Playing=false;
        lastCover=lastSong=null;
        Set(media,"Now",null);SetArtwork(null);
        EmptyDevices();ClearAudio(engine);
        // Wait for the first real snapshot. An empty placeholder would cause
        // one spurious reconnect notification per controller and tracker.
        Set(settings,"IslandTrackers",false);
        Set(settings,"Lyrics",false);
        Set(watch,"Lyrics",null);Set(watch,"spotifySelected",true);
        Home();
        player=New("Media");
        Set(player,"App",PreferSpotify?"Spotify":"");
        Call(player,"Start");
        if(Trackers && Method(T("Vr"),"UpdateDevices",0)!=null)steam=new SteamSensors(this);
        if(push!=null || Get(engine,"Spotify")!=null)meter=new SpotifyMeter(this);
        discord=new PreviewReceiver(port,ReceiveDiscord,ClearDiscord);
        discord.Enable(true);
        Set(watch,"hasImage",false);
    }
    public void BeginDemo()
    {
        if(!Live)return;
        Release();StopLive();
        Set(feed,"MuteHardware",false);
        Set(settings,"IslandTrackers",true);
        EmptyDevices();
        Set(settings,"Lyrics",true);Set(watch,"Lyrics",lyrics);
        Set(engine,"MicFound",true);Set(engine,"SourceFound",true);Set(engine,"Enabled",true);
        Set(engine,"Volume",.4f);
        Set(Get(engine,"Spotify"),"measured",.33f);Set(watch,"spotifySelected",false);
        Track(0);Devices();Home();
    }
    void StopLive()
    {
        if(!Live)return;
        gameLog?.Dispose();gameLog=null;
        discord?.Dispose();discord=null;
        steam?.Dispose();steam=null;
        meter?.Dispose();meter=null;
        ToggleLyrics(false);
        var old=player;
        player=null;
        (old as IDisposable)?.Dispose();
        lastSong=lastCover=null;
        Set(media,"Now",null);SetArtwork(null);
        ClearAudio(engine);
    }
    public void ToggleLyrics(bool on)
    {
        if(!Live || lyrics==null || on==OnlineLyrics)return;
        if(on)
        {
            liveLyrics=New("Lyrics",player);
            Set(liveLyrics,"Enabled",true);Set(watch,"Lyrics",liveLyrics);
            Call(liveLyrics,"Start");
        }
        else
        {
            Set(watch,"Lyrics",null);
            Set(liveLyrics,"Enabled",false);
            (liveLyrics as IDisposable)?.Dispose();
            liveLyrics=null;
        }
        Set(settings,"Lyrics",on);Set(watch,"hasImage",false);
    }
    void ReceiveDiscord(string frame,string client,long tick)
    {
        if(Island)
        {
            var notice=Call(T("IslandNotice"),"Parse",frame,client);
            if(notice==null)return;
            if(discord?.Shared==true)Set(notice,"Volume",0f);
            Call(feed,"Post",notice,tick);
        }
        else
        {
            // No overlay is painted into old watches. Only the side panel
            // reports an incoming message in versions without an inbox.
            var json=new JavaScriptSerializer {MaxJsonLength=LocalNoticeSocket.MaxEquicord,RecursionLimit=6};
            var envelope=(Dictionary<string,object>)json.DeserializeObject(frame);
            var fields=(Dictionary<string,object>)envelope["jsonData"];
            fallback=privatePreview?"Discord · Message":fields["title"]+"   ·   "+fields["content"];
            Interlocked.Exchange(ref fallbackEnd,tick+5*Stopwatch.Frequency);
        }
        Interlocked.Increment(ref notifications);
    }
    void ClearDiscord()
    {
        fallback=null;
        Interlocked.Exchange(ref fallbackEnd,0);
        Interlocked.Exchange(ref notifications,0);
        Call(feed,"ClearMessages");
    }
    public void ToggleDiscord()
    {
        if(discord==null)return;
        discord.Enable(!discord.Enabled);
        if(!Listening && CurrentNotice=="Message" && Get(Get(feed,"Current"),"Source") as string=="Discord")Call(watch,"ClearNotice");
    }
    internal void ToggleGameLog()
    {
        if(!Live || !CanVrChat)return;
        if(gameLog==null)gameLog=new VrChatLog((name,type)=>Call(feed,"PostVrChat",name,type,!gameSoundShared || discord?.Shared!=true));
        else
        {
            gameLog.Dispose();gameLog=null;
            Call(feed,"ClearSource",true);
        }
    }
    public void SelectPlayer()
    {
        if(!Live)return;
        PreferSpotify=!PreferSpotify;
        Set(player,"App",PreferSpotify?"Spotify":"");
    }
    void SyncLive(long tick)
    {
        if(tick>=nextMedia)
        {
            Set(feed,"MuteHardware",discord?.Shared==true);
            nextMedia=tick+Stopwatch.Frequency/12;
            var current=Get(player,"Now");
            if(!ReferenceEquals(current,lastSong))
            {
                lastSong=current;
                Set(media,"Now",current);
                Set(engine,"SourceFound",current!=null);
                Playing=Get(current,"Playing") is true;
                Observe();
            }
            var cover=current==null?null:Get(player,"Cover") as Bitmap;
            if(!ReferenceEquals(cover,lastCover))
            {
                // UI owns a snapshot. Media's worker can retire the source on
                // the next track without invalidating the lab's current frame.
                lock(Get(player,"coverLock")??player)
                {
                    if(cover==null || ReferenceEquals(cover,Get(player,"Cover")))
                    {
                        try
                        {
                            var copy=cover==null?null:new Bitmap(cover);
                            // The live media worker already extracted the palette.
                            if(Has(media,"CoverPalette"))
                            {
                                var previous=Get(media,"Cover") as Bitmap;
                                Set(media,"Cover",copy);
                                Set(media,"CoverPalette",Get(player,"CoverPalette"));
                                previous?.Dispose();
                            }
                            else SetArtwork(copy);
                            lastCover=cover;
                        }
                        catch(ArgumentException) { /* Legacy reader swapped thumbnails. Retry next tick. */ }
                    }
                }
            }
        }
        if(tick>=nextSensors)
        {
            nextSensors=tick+Stopwatch.Frequency/5;
            if(steam?.Devices is Array devices && !ReferenceEquals(devices,Get(watch,"Devices")))
            {
                if(devices.Length>0)Set(settings,"IslandTrackers",true);
                Set(watch,"Devices",devices);Observe();
            }
            if(meter!=null)
            {
                meter.Wanted=push!=null && Playing && IsSpotify && Visual!=0 && !Reduced && Get(audio,"Requested") is true;
                var spotify=Get(engine,"Spotify");
                Set(spotify,"measured",meter.Volume);
                Set(spotify,"Muted",meter.Muted);
            }
            if(fallback!=null && tick>=Interlocked.Read(ref fallbackEnd))fallback=null;
        }
    }

    // Only the Spotify process can feed the visualizer. The separate scanner
    // has no UI write requests, and Engine.Start is never called.
    sealed class SpotifyMeter : IDisposable
    {
        readonly WatchRuntime host;
        readonly Thread thread;
        readonly ManualResetEvent stop=new ManualResetEvent(false);
        public volatile bool Wanted,Muted;
        public volatile float Volume=-1;
        public volatile string Status="En attente";
        public SpotifyMeter(WatchRuntime runtime)
        {
            host=runtime;
            thread=new Thread(Run){IsBackground=true,Name="Wrist Lab audio"};
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }
        object Open(int pid)
        {
            var process=Method(host.T("Wasapi"),"ProcessClient",1);
            if(process==null || host.push==null || host.T("Capture")==null)return null;
            var factory=Expression.Lambda(typeof(Func<>).MakeGenericType(process.ReturnType),
                Expression.Call(process,Expression.Constant(pid))).Compile();
            var write=(Action<float[],int>)Delegate.CreateDelegate(typeof(Action<float[],int>),host.audio,host.push);
            return host.New("Capture",factory,true,write);
        }
        void Run()
        {
            object scan=null,capture=null;
            int lastPid=0;
            long nextScan=0,retry=0;
            try
            {
                var app=host.T("AppProcess");
                if(Get(host.engine,"Spotify")!=null && Method(host.T("Engine"),"ListSources",1)!=null)
                    scan=host.New("Engine","Spotify","");
                while(!stop.WaitOne(0))
                {
                    long tick=Now;
                    if(tick>=nextScan)
                    {
                        nextScan=tick+3*Stopwatch.Frequency;
                        int pid=Call(app,"RootPid","Spotify") as int? ?? 0;
                        if(lastPid!=pid)
                        {
                            (capture as IDisposable)?.Dispose();capture=null;
                            lastPid=pid;retry=0;
                        }
                        if(scan!=null)
                        {
                            Call(scan,"ListSources","Spotify");
                            var volume=Get(scan,"Spotify");
                            Volume=Get(volume,"Gain") as float? ?? -1f;
                            Muted=Get(volume,"Muted") is true;
                        }
                    }
                    if(capture!=null && (!Wanted || Get(capture,"Failed") is true))
                    {
                        (capture as IDisposable)?.Dispose();capture=null;
                        if(Wanted)retry=tick+5*Stopwatch.Frequency;
                    }
                    if(Wanted && lastPid>0 && capture==null && tick>=retry)capture=Open(lastPid);
                    Status=capture!=null?"Signal Spotify":Wanted?"Signal indisponible":"En attente";
                    if(stop.WaitOne(320))break;
                }
            }
            catch(Exception){Status="Indisponible";Volume=-1;}
            finally
            {
                (capture as IDisposable)?.Dispose();
                try {(scan as IDisposable)?.Dispose();} catch(ThreadStateException){}
            }
        }
        public void Dispose()
        {
            stop.Set();
            if(thread.Join(1800))stop.Dispose();
        }
    }
}
