using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using MixMic.Fixtures;

namespace WristLab;

// No reference to MixMic at build time. Keep reflection confined to this adapter.
// Only load your own trusted builds. A CLR application domain is not a security sandbox.
internal sealed partial class WatchRuntime : IDisposable
{
    const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    const int MaxBytes = 48 * 1024 * 1024;
    readonly Assembly assembly;
    readonly Type settings, watchType;
    readonly object engine, media, lyrics, watch, audio, feed;
    readonly MethodInfo render, at, click, observe, push;
    readonly string scratch;
    readonly float[] samples = new float[2048];
    readonly float[][] bases = new float[6][];
    long nextSound;
    int trackIndex, gameId;
    double startPosition=82;
    long started;
    bool lost, low, full;
    public string Version { get; }
    public string PathName { get; }
    public Bitmap Image { get; }
    public bool Island => feed!=null;
    public bool Glance => Method(watchType,"SetExpanded",3)!=null;
    public bool Entrance => Method(watchType,"OnVisible",4)!=null;
    public bool Trackers => Has(watch,"Devices");
    public bool Faces => Has(settings,"Face");
    public bool Lights => Has(settings,"Light");
    public bool Black => Has(settings,"WristAmoled");
    public bool Tools => Method(watchType,"ClickTool",1)!=null;
    public bool Covers => Has(media,"Cover");
    public bool Words => lyrics!=null && Get(watch,"screen") is Enum page &&
        Enum.IsDefined(page.GetType(),"Words") && Method(watchType,"PreviewScreen",1)!=null;
    public bool Playing { get; private set; }=true;
    public bool Night { get; private set; }
    public bool Amoled { get; private set; }
    public bool Reduced { get; private set; }
    public string Hover { get; private set; }="";
    public string Song => (string)Get(Get(media,"Now"),"Title")??"Aucune lecture";
    public Bitmap Cover => Get(media,"Cover") as Bitmap;
    public string Artist => Live?(Get(lastSong,"Artist") as string??"Ouvre ton lecteur"):Artists[trackIndex];
    public bool CanSignal => Has(T("VrDeviceStatus"),"Signal");
    public string CurrentNotice => (Get(Get(feed,"Current"),"Kind")??"").ToString();
    public string Screen => (Get(watch,"screen")??"Player").ToString();
    public bool Capsule => Get(watch,"Capsule") is true;
    public bool Starting => Get(watch,"Starting") is true;
    public bool Lost => lost;
    public bool Low => low;
    public int Charge {get;private set;}
    public int Face { get; private set; }
    public int Visual { get; private set; }=1;
    public bool HasVisual => Has(settings,"Visual");
    public bool HasFrames => render.Name=="RenderFrame";
    public string Hint="";
    public static long Now=>Stopwatch.GetTimestamp();
    static readonly string[] Titles={"Après la pluie","Sillage","Soleil rouge"};
    static readonly string[] Artists={"Nami Bleu","Onde Lunaire","Mira Sol"};

    static byte[] ReadTarget(string file)
    {
        if(Directory.Exists(file))file=Path.Combine(file,"MixMic.exe");
        using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
        bool archive=Path.GetExtension(file).Equals(".zip",StringComparison.OrdinalIgnoreCase);
        if(!archive && !Path.GetFileName(file).Equals("MixMic.exe",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choisis un fichier MixMic.exe ou son archive ZIP.");
        if(!archive) return Bounded(stream,stream.Length);
        using var zip=new ZipArchive(stream,ZipArchiveMode.Read);
        var matches=zip.Entries.Where(x=>x.FullName.Replace('\\','/').Split('/').Last()
            .Equals("MixMic.exe",StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        if(matches.Length!=1)throw new InvalidDataException("L’archive doit contenir exactement un fichier MixMic.exe.");
        using var data=matches[0].Open();
        return Bounded(data,matches[0].Length);
    }
    static byte[] Bounded(Stream input,long size)
    {
        if(size<1 || size>MaxBytes)throw new InvalidDataException("Taille de l’exécutable inattendue (limite de 48 Mio).");
        using var reader=new BinaryReader(input);
        byte[] bytes=reader.ReadBytes((int)size);
        if(bytes.Length!=size || input.ReadByte()!=-1)throw new InvalidDataException("Fichier incomplet.");
        return bytes;
    }

    Type T(string name)=>assembly.GetType("MixMic."+name);
    static Type Of(object o)=>o as Type ?? o?.GetType();
    static readonly System.Collections.Concurrent.ConcurrentDictionary<(Type,string,int),MethodInfo> methods=new();
    static MethodInfo Method(Type t,string name,int count)=>t==null ? null : methods.GetOrAdd((t,name,count),
        key=>key.Item1.GetMethods(Flags).FirstOrDefault(m=>m.Name==key.Item2 && m.GetParameters().Length==key.Item3));
    internal Rectangle Dirty=>Get(watch,"DirtyPixels") is Rectangle r?r:new Rectangle(Point.Empty,Image.Size);
    static bool Has(object o,string name)=>Of(o)?.GetField(name,Flags)!=null || Of(o)?.GetProperty(name,Flags)!=null;
    static object Get(object o,string name)
    {
        var t=Of(o);
        return t?.GetField(name,Flags)?.GetValue(o) ?? t?.GetProperty(name,Flags)?.GetValue(o);
    }
    static bool Set(object o,string name,object value)
    {
        var type=Of(o);
        var field=type?.GetField(name,Flags);
        var prop=field==null ? type?.GetProperty(name,Flags) : null;
        if(field==null && prop?.CanWrite!=true)return false;
        Type t=field?.FieldType??prop.PropertyType;
        if(t.IsEnum && value is string key)
        {
            if(!Enum.IsDefined(t,key))return false;
            value=Enum.Parse(t,key);
        }
        else if(value!=null && !t.IsInstanceOfType(value))
            value=Convert.ChangeType(value,Nullable.GetUnderlyingType(t)??t);
        if(field!=null)field.SetValue(o,value);else prop.SetValue(o,value);
        return true;
    }
    static object Call(object o,string name,params object[] args)
        =>Method(Of(o),name,args.Length)?.Invoke(o is Type ? null : o,args);
    object New(string name,params object[] args)=>Activator.CreateInstance(
        T(name)??throw new NotSupportedException("Composant manquant dans cette version : "+name),
        Flags,null,args,null);
    public WatchRuntime(string target,bool live=false)
    {
        PathName=Path.GetFullPath(target);
        assembly=Assembly.Load(ReadTarget(PathName));
        watchType=T("WristView");
        if(watchType==null || !string.Equals(assembly.GetName().Name,"MixMic",StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("Cette version ne contient pas de moteur MixMic.WristView compatible.");
        Version=assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ??assembly.GetName().Version.ToString(3);
        settings=T("Settings");
        scratch=Path.Combine(Path.GetTempPath(),"MixMic-WristLab-"+Guid.NewGuid().ToString("N"));
        if(!Set(settings,"Dir",scratch) || !Equals(Get(settings,"Dir"),scratch))
            throw new NotSupportedException("Impossible d’isoler les réglages de cette version.");
        Call(T("L"),"Set","fr");
        Set(settings,"Wrist",1); Set(settings,"SmartGlance",true); Set(settings,"SmartIsland",true);
        Set(settings,"IslandColors",true); Set(settings,"IslandTrackers",true); Set(settings,"IslandSocket",false);
        Set(settings,"Lyrics",true); Set(settings,"BatteryAlertsEnabled",true);Set(settings,"BatteryAlert",15);
        Set(settings,"Theme","orchid"); Set(settings,"Face","Music");Set(settings,"Light","Day");
        Set(settings,"WristAmoled",false);Set(settings,"Visual","Wave");
        SyncPreferences(Now);
        // The watch uses this UI-owned snapshot. Live services have their
        // own reader objects and never start the microphone mixer or updater.
        engine=New("Engine","Spotify","Steam Streaming Microphone");
        Set(engine,"MicFound",true); Set(engine,"SourceFound",true); Set(engine,"Enabled",true);
        Set(engine,"Volume",.4f);Set(Get(engine,"Spotify"),"measured",.33f);
        media=New("Media");
        watch=New("WristView",engine,media);
        Image=Get(watch,"Image") as Bitmap ?? throw new NotSupportedException("Texture de montre absente.");
        render=Method(watchType,"RenderFrame",4)??Method(watchType,"Render",1)??Method(watchType,"Render",0);
        at=Method(watchType,"At",1);click=Method(watchType,"Click",1);
        if(render==null || at==null || click==null)throw new NotSupportedException("Cette version a changé son interface de rendu ou de saisie.");
        Set(watch,"SessionStart",Now);
        if(T("Lyrics")!=null && Has(watch,"Lyrics"))
        {
            lyrics=New("Lyrics",media);
            Set(watch,"Lyrics",lyrics);
        }
        observe=Method(watchType,"ObserveIsland",1);
        if(observe!=null && T("IslandFeed")!=null && Has(watch,"Inbox"))
        {
            feed=New("IslandFeed");
            Set(watch,"Inbox",feed);
        }
        audio=Get(engine,"WatchAudio");push=Method(Of(audio),"Push",2);
        for(int i=0;i<bases.Length;i++)
        {
            bases[i]=new float[1024];
            for(int j=0;j<1024;j++)bases[i][j]=(float)Math.Sin(j*2*Math.PI*(2<<i)/1024);
        }
        if(live)BeginLive();
        else {Track(0);Devices();}
        Observe();
        if(Glance)Call(watch,"SetExpanded",false,Now,true);
        Render(Now);
    }

    double Position(long tick)=>startPosition+(Playing?(tick-started)/(double)Stopwatch.Frequency:0);
    void Track(int offset)
    {
        trackIndex=(trackIndex+offset+Titles.Length)%Titles.Length;
        Playing=true;startPosition=82;started=Now;
        var song=New("NowPlaying");
        Set(song,"Title",Titles[trackIndex]);Set(song,"Artist",Artists[trackIndex]);Set(song,"AppId","Spotify");
        foreach(var k in new[]{"CanToggle","CanSeek","CanPrevious","CanNext","Playing"})Set(song,k,true);
        Set(song,"Duration",221d);Set(song,"Position",startPosition);Set(song,"At",DateTime.UtcNow);
        Set(media,"Now",song);
        if(lyrics!=null)
        {
            var set=Call(T("Program"),"ShotLyrics",song)??Call(T("Program"),"ShotLyrics");
            if(set!=null)Set(lyrics,"Current",set);
        }
        if(Covers)
        {
            using var cover=DemoSleeves.Sleeve((trackIndex+2)%3);
            ApplyCover(cover);
        }
        Observe();
    }
    void ApplyCover(Bitmap cover)
    {
        var copy=Call(T("Media"),"Rounded",cover) as Bitmap??new Bitmap(cover,new Size(160,160));
        SetArtwork(copy);
    }
    public void Artwork(string path)
    {
        if(Live)return;
        using var picture=new Bitmap(path);
        if((long)picture.Width*picture.Height>36000000)throw new InvalidDataException("Pochette trop grande.");
        ApplyCover(picture);Set(watch,"hasImage",false);
    }
    void Toggle()
    {
        long now=Now;
        startPosition=Position(now);started=now;
        Playing=!Playing;
        var old=Get(media,"Now");
        var song=Call(old,"Copy")??old;
        Set(song,"Position",startPosition);Set(song,"At",DateTime.UtcNow);Set(song,"Playing",Playing);
        Set(media,"Now",song);Observe();
    }
    void Devices()
    {
        var type=T("VrDeviceStatus");
        if(type==null || !Trackers)return;
        var devices=Array.CreateInstance(type,6);
        void Add(int i,string title,string slot,int charge)
        {
            var d=New("VrDeviceStatus",title,charge,i==4 && Charge!=0,i==0);
            Set(d,"Slot",slot);Set(d,"Tracker",i>=3);Set(d,"Index",(uint)i);
            Set(d,"Serial","lab-"+i);
            if(i>=3)Set(d,"MinutesLeft",charge<15?23:charge*3);
            if(i==3)Set(d,"Signal",lost?"Lost":"Normal");
            devices.SetValue(d,i);
        }
        Add(0,"Casque","Head",84);Add(1,"Manette gauche","LeftHand",66);Add(2,"Manette droite","RightHand",74);
        Add(3,"Tracker 1","Waist",73);Add(4,"Tracker 2","LeftFoot",full?100:low?12:64);Add(5,"Tracker 3","RightFoot",51);
        Set(watch,"Devices",devices);Observe();
    }
    void Observe()=>observe?.Invoke(watch,new object[]{Now});
    void Home()
    {
        Call(watch,"FinishEntrance");
        Call(watch,"PreviewScreen","player");
        if(!Live){Call(watch,"ClearNotice");Call(feed,"Clear");Observe();}
        else if(CurrentNotice!="")Call(watch,"ClearNotice");
        Call(watch,"SetExpanded",true,Now,true);
        Set(watch,"hasImage",false);
    }
    public void Action(string id)
    {
        Hint="";
        if(id=="live"){BeginLive();return;}
        if(id=="demo"){BeginDemo();return;}
        if(Live)
        {
            if(id=="low" || id=="charge" || id=="lost" || id=="message")return;
            if(id=="player"){SelectPlayer();return;}
            if(id=="discord"){ToggleDiscord();return;}
            if(id=="vrc"){ToggleGameLog();return;}
            if(id=="play" || id=="next" || id=="prev")
            {
                if(CanTransport(id))Call(player,id=="play"?"Toggle":id=="next"?"Next":"Previous");
                return;
            }
        }
        if((id=="low" || id=="charge" || id=="lost" || id=="message" || id=="invite" || id=="requestInvite" || id=="boop") &&
            (Screen!="Player" || Starting))Home();
        switch(id)
        {
            case "home": Home(); break;
            case "font":
                Set(settings,"ClockStyle",(FontIndex+1)%ClockNames.Length);
                Set(watch,"hasImage",false);
                break;
            case "capsule": Home();Call(watch,"SetExpanded",false,Now,false); break;
            case "wake": case "intro":
                Home();
                if(id=="wake" && Has(settings,"LiveGlance"))
                {
                    Call(watch,"OnVisible",0,true,Now,Reduced);
                    break;
                }
                Set(settings,"SmartGlance",false);
                try {Call(watch,"OnVisible",id=="intro"?++gameId:0,true,Now,Reduced);}
                finally { Set(settings,"SmartGlance",true); }
                break;
            case "words": case "batteries": case "volume": case "chrono": case "alerts":
                Home();Call(watch,"PreviewScreen",id);break;
            case "next": case "prev":Track(id=="next"?1:-1);break;
            case "play": Toggle();break;
            case "low": Charge=0;full=false;low=!low;Devices();break;
            case "charge":
                Charge=(Charge+1)%3;
                if(Charge==1)full=false;
                if(Charge==2){low=false;full=true;}
                Devices();break;
            case "lost": lost=!lost;Devices();break;
            case "message":
                var notice=Call(T("IslandNotice"),"Parse","{\"target\":\"xsoverlay\",\"command\":\"SendNotification\",\"jsonData\":{\"sourceApp\":\"Discord\",\"volume\":1,\"title\":\"Mira (Studio, #vr)\",\"content\":\"On se rejoint dans le lobby ?\",\"timeout\":5}}","Discord");
                if(notice!=null)Call(feed,"Post",notice,Now);break;
            case "boop":case "invite":case "requestInvite":
                if(!Live && CanVrChat)Call(feed,"VrChat","Mira",id);
                break;
            case "night":Night=!Night;Set(settings,"Light",Night?"Night":"Day");break;
            case "amoled":Amoled=!Amoled;Set(settings,"WristAmoled",Amoled);break;
            case "reduce":Reduced=!Reduced;Set(settings,"ReduceMotion",Reduced);break;
            case "face":
                Face=(Face+1)%4;Set(settings,"Face",new[]{"Music","Analog","Digital","Minimal"}[Face]);
                Home();break;
            case "visual":
                Visual=(Visual+1)%4;Set(settings,"Visual",new[]{"Off","Wave","Spectrum","Orbit"}[Visual]);break;
        }
        Set(watch,"hasImage",false);
    }
    public string Hit(PointF p)=>(string)at.Invoke(at.IsStatic?null:watch,new object[]{p})??"";
    public void Pointer(PointF? point,bool down)
    {
        Hover=point.HasValue?Hit(point.Value):"";
        Set(watch,"Hover",Hover);
        Set(watch,"CursorPoint",point.HasValue?(object)Point.Truncate(point.Value):null);
        if(!Live && down && point.HasValue)Call(watch,"Slide",point.Value.X);
    }
    public void Press(PointF point)
    {
        Pointer(point,false);
        string id=Hover;
        if(id=="")return;
        Set(watch,"Pressed",id);
        if(id=="island-play"){Action("play");return;}
        if(id=="next" || id=="prev" || id=="play"){Action(id);return;}
        if(Live && (id=="gain" || id=="quieter" || id=="louder" || id=="send-choice" ||
            id=="volume-up" || id=="volume-down" || id=="mic" || id=="send"))
        {Hint="Lecture seule en direct";return;}
        if(id=="fit" || id=="align"){Hint="Recalage physique disponible dans SteamVR.";return;}
        click.Invoke(watch,new object[]{id});
        if(id=="pulse")Hint="Impulsion simulée au poignet";
    }
    public void Release(){Set(watch,"Pressed","");Call(watch,"EndSlide");}
    void Sound(long tick)
    {
        if(push==null || tick<nextSound || !Playing || Reduced || Visual==0 || Get(audio,"Requested") is not true)return;
        nextSound=tick+Stopwatch.Frequency/32;
        Array.Clear(samples,0,samples.Length);
        for(int k=0;k<bases.Length;k++)
        {
            float gain=(float)(.052*(1+Math.Sin(tick/(double)Stopwatch.Frequency*(4.5+.55*k)+k)));
            for(int i=0;i<1024;i++)samples[2*i]=samples[2*i+1]=samples[2*i+1]+gain*bases[k][i];
        }
        push.Invoke(audio,new object[]{samples,samples.Length});
    }
    long nextObserve;
    public bool Render(long tick)
    {
        SyncPreferences(tick);
        if(Live)SyncLive(tick);
        if(observe!=null && tick>=nextObserve){nextObserve=tick+Stopwatch.Frequency/7;Observe();}
        double? seconds=Live ? (double?)null : Position(tick);
        if(!Live && seconds>=221){Track(1);seconds=startPosition;}
        var time=DateTime.Now;
        if(Night)time=time.Date.AddHours(23).AddMinutes(time.Minute).AddSeconds(time.Second);
        if(!Live)Sound(tick);
        object[] args=HasFrames ? new object[]{time,tick,Reduced,seconds} :
            render.GetParameters().Length==0 ? null : new object[]{time};
        return render.Invoke(watch,args) is not false;
    }

    public void Dispose()
    {
        StopLive();
        Call(watch,"ClearNotice");Call(feed,"Clear");
        (watch as IDisposable)?.Dispose();
        (lyrics as IDisposable)?.Dispose();
        (Get(media,"Cover") as Bitmap)?.Dispose();
        (media as IDisposable)?.Dispose();
        try { (engine as IDisposable)?.Dispose(); }
        // Early MixMic called Join even when Engine.Start had never run.
        catch(System.Threading.ThreadStateException) when(
            Get(engine,"supervisor") is System.Threading.Thread thread &&
            (thread.ThreadState & System.Threading.ThreadState.Unstarted)!=0) {}
        // Delete only the settings file created by this session.
        try
        {
            if(Directory.Exists(scratch))
            {
                File.Delete(Path.Combine(scratch,"settings.txt"));
                File.Delete(Path.Combine(scratch,"tracker-rates.txt"));
                File.Delete(Path.Combine(scratch,"tracker-rates.txt.tmp"));
                Directory.Delete(scratch,false);
            }
        }
        catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
