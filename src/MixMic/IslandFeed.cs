using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;

namespace MixMic;

internal enum IslandKind { Status, Song, Message, Power, Restored, Battery, Lost }

internal sealed class IslandNotice
{
    internal IslandKind Kind;
    internal string Key, Source, Title, Body, Glyph;
    internal Bitmap Avatar;
    internal string AudioPath;
    internal int Height;
    internal float Opacity=1, Volume;
    internal long NotBefore;
    internal long Posted;
    internal int Count=1;
    internal long Burst;
    internal bool Mixed, Chimed;
    // Keep alerts, calls, connection state and the watch test independent.
    // Invitations have their own priority and cannot be buried by chat.
    internal bool CanGroup=>Kind==IslandKind.Message && !Warning && !Call &&
        Key!="demo" && Tone!=11 && Tone!=10 && Key?.StartsWith("vrc:offline:",StringComparison.Ordinal)!=true;
    internal bool GroupsWith(IslandNotice other,long now)
    {
        if(!CanGroup || other?.CanGroup!=true || (Tone==3)!=(other.Tone==3))return false;
        bool sameThread=Tone==1 && other.Tone==1 && Source=="Discord" && other.Source==Source && Title==other.Title;
        // The socket stamps a message before decoding its optional portrait.
        // A simultaneous local VRChat event may reach the lock first.
        return Math.Abs(now-other.Posted)<(sameThread?6:3)*Stopwatch.Frequency;
    }
    internal bool Warning, Call, Predictive;
    internal int Tone=-1;
    internal string MaskedTitle,MaskedBody;
    internal bool Social=>Kind==IslandKind.Message && (Source=="Discord" || Source=="VRChat");
    internal static string Mask(string name)
    {
        if(string.IsNullOrEmpty(name))return "•••";
        int[] places=StringInfo.ParseCombiningCharacters(name);
        if(places.Length<3)return "•••";
        return name.Substring(0,places[places.Length>6?2:1])+"•••"+(places.Length>=5?name.Substring(places[places.Length-1]):"");
    }
    internal void PrepareMask()
    {
        if(!Social)return;
        string user=(Title??"").Split(new[]{" ("},StringSplitOptions.None)[0].Trim();
        MaskedTitle=Call && user=="Discord"?user:Mask(user);
        string text=Body??"";
        if(user.Length>0)text=System.Text.RegularExpressions.Regex.Replace(text,
            System.Text.RegularExpressions.Regex.Escape(user),_=>MaskedTitle,System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        MaskedBody=System.Text.RegularExpressions.Regex.Replace(text,@"@[\p{L}\p{N}_.-]+",m=>"@"+Mask(m.Value.Substring(1)));
    }
    internal bool Control => Kind==IslandKind.Song || Key=="transport" || Key=="mic" || Key=="send";
    internal BodySlot Slot;
    internal string DeviceId;
    internal int Battery, Minutes;
    internal double Seconds;
    internal long Expires;

    internal IslandNotice Resume(double remaining)
    {
        var copy=(IslandNotice)MemberwiseClone();
        copy.Seconds=remaining;
        copy.Volume=0;
        // The closing animation still owns its bitmap until ClearNotice.
        copy.Avatar=Avatar==null?null:(Bitmap)Avatar.Clone();
        return copy;
    }

    internal void DisposeAvatar()
    {
        var image=Avatar;
        Avatar=null;
        image?.Dispose();
    }

    private static Bitmap DecodeAvatar(IDictionary<string,object> fields)
    {
        try
        {
            if(!fields.TryGetValue("useBase64Icon",out var flag) || !(flag is bool enabled) || !enabled ||
                !fields.TryGetValue("icon",out var value) || !(value is string encoded) ||
                encoded.Length==0 || encoded.Length>64*1024)return null;
            byte[] data=Convert.FromBase64String(encoded);
            if(data.Length<24 || data.Length>48*1024)return null;
            if((BitConverter.ToUInt32(data,0)==0x46464952 && BitConverter.ToUInt32(data,8)==0x50424557) ||
                (data[0]==255 && data[1]==216 && data[2]==255))return DecodeWithWindows(data);
            if(data[0]!=137 || data[1]!=80 || data[2]!=78 ||
                data[3]!=71 || data[4]!=13 || data[5]!=10 || data[6]!=26 || data[7]!=10 ||
                data[16]!=0 || data[17]!=0 || data[18]!=0 || data[19]<1 || data[19]>128 ||
                data[20]!=0 || data[21]!=0 || data[22]!=0 || data[23]<1 || data[23]>128)return null;
            using var stream=new MemoryStream(data,false);
            using var decoded=Image.FromStream(stream,false,true);
            if(decoded.RawFormat.Guid!=ImageFormat.Png.Guid || decoded.Width<1 || decoded.Height<1 ||
                decoded.Width>128 || decoded.Height>128 || (long)decoded.Width*decoded.Height>16384)return null;
            var avatar=new Bitmap(64,64,PixelFormat.Format32bppPArgb);
            try
            {
                using var graphics=Graphics.FromImage(avatar);
                graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(decoded,new Rectangle(0,0,64,64));
                return avatar;
            }
            catch
            {
                avatar.Dispose();
                throw;
            }
        }
        catch(Exception) { return null; } // A missing codec must not discard the message.
    }

    // Load the optional Windows codec path only when the plugin supplies raw WebP/JPEG.
    private static Bitmap DecodeWithWindows(byte[] bytes)
    {
        using var stream=new MemoryStream(bytes,false);
        var decoder=System.Windows.Media.Imaging.BitmapDecoder.Create(stream,
            System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreColorProfile,
            System.Windows.Media.Imaging.BitmapCacheOption.None);
        var frame=decoder.Frames[0];
        int w=frame.PixelWidth,h=frame.PixelHeight;
        if(w<1 || w>128 || h<1 || h>128)return null;
        var source=new System.Windows.Media.Imaging.FormatConvertedBitmap(frame,System.Windows.Media.PixelFormats.Pbgra32,null,0);
        var image=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
        try
        {
            var data=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,image.PixelFormat);
            try { source.CopyPixels(System.Windows.Int32Rect.Empty,data.Scan0,data.Stride*h,data.Stride); }
            finally { image.UnlockBits(data); }
            return image;
        }
        catch { image.Dispose();throw; }
    }

    // XSOverlay text and an optional bounded avatar only. No shell actions,
    // audio paths, haptics, URLs or call controls are interpreted.
    internal static IslandNotice Parse(string frame, string client)
    {
        if(string.IsNullOrEmpty(frame) || frame.Length>96*1024)return null;
        var json=new JavaScriptSerializer {MaxJsonLength=96*1024,RecursionLimit=6};
        string Plain(IDictionary<string,object> fields,string key,int max)
        {
            if(!fields.TryGetValue(key,out var v) || !(v is string s))return "";
            var clean=new System.Text.StringBuilder();
            // Only strip the formatting used by XSOverlay. Preserve "<3" and comparisons.
            s=System.Text.RegularExpressions.Regex.Replace(s,@"</?(?:b|i|u|color(?:=#[\da-fA-F]{3,8})?)>","");
            foreach(char c in s)
            {
                if(char.IsWhiteSpace(c))
                {
                    if(clean.Length>0 && clean[clean.Length-1]!=' ')clean.Append(' ');
                }
                else if(!char.IsControl(c) && (c=='\u200d' || char.GetUnicodeCategory(c)!=UnicodeCategory.Format))clean.Append(c);
                if(clean.Length>=max)break;
            }
            if(clean.Length>0 && char.IsHighSurrogate(clean[clean.Length-1]))clean.Length--;
            return clean.ToString().Trim();
        }
        double Number(IDictionary<string,object> fields,string key,double fallback,double min,double max)
        {
            if(!fields.TryGetValue(key,out var value))return fallback;
            try
            {
                double number=Convert.ToDouble(value,CultureInfo.InvariantCulture);
                return double.IsNaN(number)||double.IsInfinity(number)?fallback:Math.Max(min,Math.Min(max,number));
            }
            catch(Exception e) when(e is FormatException || e is InvalidCastException || e is OverflowException)
            { return fallback; }
        }
        try
        {
            if(!(json.DeserializeObject(frame) is IDictionary<string,object> envelope) ||
                !envelope.TryGetValue("command",out var command) || command as string!="SendNotification" ||
                !envelope.TryGetValue("target",out var target) || (target as string!="xsoverlay" && target as string!="mixmic") ||
                !envelope.TryGetValue("jsonData",out var payload))return null;
            if(payload is string encoded)payload=json.DeserializeObject(encoded);
            if(!(payload is IDictionary<string,object> fields))return null;
            string title=Plain(fields,"title",72),source=Plain(fields,"sourceApp",30);
            if(source=="")source=client;
            int height=(int)Math.Round(Number(fields,"height",100,100,250));
            int bodyLimit=2*height-100;
            string body=Plain(fields,"content",bodyLimit);
            if(title==""){title=body;body="";}
            if(title=="")return null;
            double seconds=Number(fields,"timeout",4,1,10);
            float opacity=(float)Number(fields,"opacity",1,0,1),volume=(float)Number(fields,"volume",0,0,1);
            string audioPath=Plain(fields,"audioPath",16);
            if(audioPath!="default" && audioPath!="warning" && audioPath!="error")audioPath="default";
            string icon=Plain(fields,"icon",12);
            bool call=source=="Discord" && body=="Incoming call" && title.EndsWith("is calling you...",StringComparison.Ordinal);
            if(call)
            {
                title=title.Substring(0,title.Length-"is calling you...".Length).Trim();
                if(title=="" || title=="undefined")title="Discord";
                body=L.T("Appel entrant","Incoming call");
            }
            return new IslandNotice { Kind=IslandKind.Message,Key="app:"+source+":"+title+"\n"+body,Source=source,Title=title,Call=call,
                Body=body,Seconds=seconds,Height=height,Opacity=opacity,Volume=volume,AudioPath=audioPath,
                Tone=source=="Discord"?call?4:1:-1,
                Warning=icon=="warning"||icon=="error",Avatar=DecodeAvatar(fields) };
        }
        catch(Exception e) when(e is ArgumentException || e is InvalidOperationException || e is FormatException || e is OverflowException)
        {return null;}
    }
}

// One consumer on the watch thread, bounded writes from local WebSocket clients.
// Pending lifetime is separate from the on-screen duration, so a hidden wrist
// doesn't burn through fresh notifications or replay hours of old ones.
internal sealed class IslandFeed
{
    private readonly List<IslandNotice> queue=new List<IslandNotice>(8);
    private readonly Action<int,float> play;
    private readonly long[] nextHardwareChime=new long[NotificationSound.Keys.Length];
    internal IslandFeed():this((tone,volume)=>NotificationSound.Play(tone,volume)){}
    internal IslandFeed(Action<int,float> play){this.play=play;}
    private readonly HashSet<string> low=new HashSet<string>();
    private readonly HashSet<string> predicted=new HashSet<string>();
    private VrDeviceStatus[] previous;
    private NowPlaying song, observedTrack;
    private int limit=-1;
    private bool usedTrackers;
    internal IslandNotice Current {get; private set;}
    internal long Until {get; private set;}
    internal int Waiting { get { lock(queue)return queue.Count; } }
    internal bool ControlsPending {get; private set;}
    internal int Pulse;
    internal volatile bool BusyInVr;
    private volatile bool pendingPower;
    internal bool MuteHardware {get;set;}
    private readonly Dictionary<string,long> recent=new Dictionary<string,long>();
    private long nextPrune;
    private long nextBurst,lastRefresh;
    internal void Expire(long now)
    {
        if(now<nextPrune)return;
        nextPrune=now+Stopwatch.Frequency;
        lock(queue)
        {
            Prune(now);
            if(recent.Count>0)
            {
                var expired=new List<string>();
                foreach(var entry in recent)if(now-entry.Value>8*Stopwatch.Frequency)expired.Add(entry.Key);
                foreach(string key in expired)recent.Remove(key);
            }
        }
    }

    internal void DropControls()
    {
        lock(queue)
        {
            queue.RemoveAll(item=>item.Control);
            if(Current?.Control==true)Until=0;
            ControlsPending=false;
        }
    }

    internal void VrChat(string name,string type)=>PostVrChat(name,type,true);
    internal void PostVrChat(string name,string type,bool sound)
    {
        string body=type switch {
            "boop"=>"Boop !",
            "invite"=>L.T("Invitation reçue","Invitation received"),
            "requestInvite"=>L.T("Veut te rejoindre","Wants to join"),
            "friendRequest"=>L.T("Demande d’ami","Friend request"),
            "inviteResponse"=>L.T("Réponse à l’invitation","Invite response"),
            "requestInviteResponse"=>L.T("Réponse à ta demande","Request response"),
            "join"=>L.T("A rejoint l’instance","Joined the instance"),
            "leave"=>L.T("A quitté l’instance","Left the instance"),
            "world"=>L.T("Nouveau monde","New world"),
            "offline"=>L.T("VRChat déconnecté","Disconnected from VRChat"),
            "network"=>L.T("Connexion perdue","Connection lost"),
            "error"=>L.T("Échec de connexion","Connection failed"),
            _=>null };
        if(body==null)return;
        int tone=type switch {"boop"=>2,"world"=>10,"network" or "error"=>11,"join"=>13,"leave" or "offline"=>14,_=>3};
        Post(new IslandNotice{Key="vrc:"+type+":"+name,Source="VRChat",Kind=IslandKind.Message,Title=name,
            Body=body,Glyph=type=="boop"?"vibrate":"vr",Seconds=4,Volume=sound?1f:0f,Tone=tone,Warning=tone==11},Stopwatch.GetTimestamp());
    }

    internal void Post(IslandNotice item,long now)
    {
        if(item==null)return;
        item.Posted=now;
        item.PrepareMask();
        if(item.Kind>=IslandKind.Power || item.Key=="version" || item.Key=="demo")
        {
            item.Tone=item.Kind switch {IslandKind.Power=>item.Glyph=="charge"?6:item.Glyph=="check"?7:12,
                IslandKind.Battery=>5,IslandKind.Restored=>9,IslandKind.Lost=>8,_=>0};
            item.Volume=1;
        }
        item.Expires=now+Stopwatch.Frequency*(item.Kind==IslandKind.Status ? 6 : item.Kind==IslandKind.Song ? 9 : item.Kind==IslandKind.Message ? 20 : 60);
        lock(queue)
        {
            if(Sleeping && Quiet(item)){item.DisposeAvatar();return;}
            if(item.Kind==IslandKind.Message)
            {
                if(recent.TryGetValue(item.Key,out long since) && now-since<Stopwatch.Frequency*(item.Call?8:1))
                {item.DisposeAvatar();return;}
                if(recent.Count>=32)recent.Clear();
                recent[item.Key]=now;
            }
            if(item.Control)ControlsPending=true;
            bool group=Settings.GroupMessages && item.CanGroup;
            IslandNotice prior=group && Until>now && item.GroupsWith(Current,now)?Current:null;
            for(int i=queue.Count-1;i>=0;i--)
            {
                var previous=queue[i];
                if(previous.Expires<=now)
                {previous.DisposeAvatar();queue.RemoveAt(i);}
                else if(group && item.GroupsWith(previous,now) && (prior==null || previous.Posted>=prior.Posted))
                    prior=previous;
                else if(previous.Key==item.Key)
                {previous.DisposeAvatar();queue.RemoveAt(i);}
            }
            if(prior!=null)
            {
                item.Posted=Math.Max(prior.Posted,item.Posted);
                item.Burst=prior.Burst;
                item.Count=prior.Count+1;
                item.Mixed=prior.Mixed || item.Title!=prior.Title || item.Source!=prior.Source || item.Tone!=prior.Tone;
                item.Chimed=prior.Chimed;
                if(prior!=Current){queue.Remove(prior);prior.DisposeAvatar();}
            }
            else if(item.CanGroup)item.Burst=++nextBurst;
            int index=0;
            while(index<queue.Count && Priority(queue[index])>=Priority(item))index++;
            if(index>=8){item.DisposeAvatar();return;}
            if(queue.Count==8){queue[7].DisposeAvatar();queue.RemoveAt(7);}
            queue.Insert(index,item);
            if(item.Kind==IslandKind.Power)pendingPower=true;
            else if(!item.Chimed)item.Chimed=Sound(item,now);
        }
    }

    // Swap only on the rendering thread. Workers never touch the displayed bitmap.
    internal IslandNotice RefreshGroup(long now)
    {
        bool music=Current?.Kind==IslandKind.Song;
        if(!music && Current?.CanGroup!=true)return null;
        lock(queue)
        {
            if(Current==null || Until<=now)return null;
            // Coalesce rapid arrivals before repaginating text. A last update
            // close to expiry must still get its full reading time.
            if(!music && now-lastRefresh<Stopwatch.Frequency/3 && Until-now>Stopwatch.Frequency/3)return null;
            for(int i=0;i<queue.Count;i++)
            {
                var next=queue[i];
                if(next.Expires<=now || next.NotBefore>now)continue;
                if(music ? next.Kind!=IslandKind.Song : next.Burst==0 || next.Burst!=Current.Burst)continue;
                queue.RemoveAt(i);
                Current.DisposeAvatar();
                Current=next;
                lastRefresh=now;
                Until=now+(long)(next.Seconds*Stopwatch.Frequency);
                return next;
            }
            return null;
        }
    }

    internal volatile bool Sleeping;
    internal bool Quiet(IslandNotice item)=>(Sleeping || Settings.SmartDnd && BusyInVr) &&
        item.Kind<IslandKind.Battery && !item.Warning && !item.Call && item.Tone!=11;

    bool Sound(IslandNotice item,long now)
    {
        if(Quiet(item))return false;
        if(item.Tone>=0 && item.Volume>0 && !(MuteHardware && item.Kind>=IslandKind.Power) && NotificationSound.Enabled(item.Tone))
        {
            if(item.Kind>=IslandKind.Power)
            {
                // A rack of trackers may connect on the same frame. Keep the
                // individual touch targets but chime once per event type.
                if(now<nextHardwareChime[item.Tone])return false;
                nextHardwareChime[item.Tone]=now+2*Stopwatch.Frequency;
            }
            play(item.Tone,item.Volume);
            // Percentage alerts already have a separate SteamVR haptic path.
            if(Settings.SoundPulse && (item.Kind!=IslandKind.Battery || item.Predictive))
                System.Threading.Interlocked.Exchange(ref Pulse,1);
            return true;
        }
        return false;
    }

    private void Cancel(string key)
    {
        lock(queue)
        {
            for(int i=queue.Count-1;i>=0;i--)if(queue[i].Key==key)
            {queue[i].DisposeAvatar();queue.RemoveAt(i);}
            if(Current?.Key==key)Until=0;
        }
    }

    internal void Clear()
    {
        lock(queue)
        {
            foreach(var item in queue)item.DisposeAvatar();
            queue.Clear();
            recent.Clear();
            Array.Clear(nextHardwareChime,0,nextHardwareChime.Length);
            ControlsPending=false;
            pendingPower=false;
            Current?.DisposeAvatar();
            Current=null; Until=0;
        }
        System.Threading.Interlocked.Exchange(ref Pulse,0);
        previous=null; song=observedTrack=null; low.Clear(); predicted.Clear();
    }

    internal void ClearMessages()=>ClearSource(false);
    internal void ClearSource(bool vrChat)
    {
        bool Match(IslandNotice n)=>n?.Kind==IslandKind.Message && (n.Key?.StartsWith("vrc:",StringComparison.Ordinal)==true)==vrChat;
        lock(queue)
        {
            for(int i=queue.Count-1;i>=0;i--)
                if(Match(queue[i])){queue[i].DisposeAvatar();queue.RemoveAt(i);}
            if(Match(Current))Until=0;
            recent.Clear();
        }
    }

    internal void Observe(NowPlaying track,VrDeviceStatus[] devices,long now,bool announce=true)
    {
        Expire(now);
        if(!announce && ControlsPending)DropControls();
        if(!ReferenceEquals(track,observedTrack))
        {
            var old=observedTrack;
            observedTrack=track;
            bool changed=song!=null && track!=null && (song.Title!=track.Title || song.Artist!=track.Artist || song.Album!=track.Album);
            bool visibleSong=announce && !changed && track!=null && Current?.Kind==IslandKind.Song &&
                Current.Title==track.Title && Until>now;
            if(track==null || (!track.Playing && !visibleSong))Cancel("music");
            if(track==null || changed)Cancel("transport");
            if(announce && track!=null && track.Playing && changed && !string.IsNullOrWhiteSpace(track.Title))
            {
                // Post replaces queued tracks. Keep a visible player open so
                // the renderer can exchange metadata without folding the bezel.
                Post(new IslandNotice {Kind=IslandKind.Song,Key="music",Title=track.Title,Body=track.Artist,
                    Source=WristView.SourceCaption(track),Seconds=3},now);
            }
            else if(visibleSong && old!=null && old.Playing!=track.Playing)
            {
                // Leave the same touch target available for immediate resume.
                Until=Math.Max(Until,now+2*Stopwatch.Frequency);
                Cancel("transport");
            }
            else if(announce && old!=null && track!=null && !changed && old.Playing!=track.Playing)
                Status("transport",WristView.SourceCaption(track),track.Playing?L.T("Lecture reprise","Resumed"):L.T("En pause","Paused"),
                    track.Title,track.Playing?"play":"pause",now,.25);
            if(track==null || track.Playing)song=track;
        }
        int threshold=Settings.BatteryAlertsEnabled?Settings.BatteryAlert:0;
        if(usedTrackers==Settings.IslandTrackers && (!usedTrackers || (previous==devices && threshold==limit)))
        {
            if(usedTrackers)PlayStablePower(now);
            return;
        }
        limit=threshold;
        usedTrackers=Settings.IslandTrackers;
        if(!usedTrackers)
        {
            low.Clear(); predicted.Clear();
            lock(queue)
                for(int i=queue.Count-1;i>=0;i--)
                    if(queue[i].Kind>=IslandKind.Power){queue[i].DisposeAvatar();queue.RemoveAt(i);}
            if(Current!=null && Current.Kind>=IslandKind.Power)Until=0;
            previous=null;
            return;
        }
        foreach(var d in devices)
        {
            string id=Id(d);
            BodySlot slot=d.Tracker?TrackerMap.Resolve(d):d.Slot;
            var prior=previous==null?null:Array.Find(previous,x=>Id(x)==id);
            if(prior!=null && prior.Signal!=d.Signal)
            {
                Cancel("signal:"+id);
                var notice=DeviceEvent(d,slot,d.Signal==TrackerState.Normal ? IslandKind.Restored : IslandKind.Lost,"signal:");
                notice.Body=d.Signal==TrackerState.Disconnected ? L.T("Déconnecté","Disconnected") :
                    d.Signal==TrackerState.Normal ? L.T("Suivi rétabli","Tracking restored") : L.T("Suivi perdu","Tracking lost");
                Post(notice,now);
            }
            else if(prior==null && previous!=null && d.Signal==TrackerState.Normal)
            {
                Cancel("signal:"+id);
                var notice=DeviceEvent(d,slot,IslandKind.Restored,"signal:");
                notice.Body=L.T("Connecté","Connected");
                Post(notice,now);
            }
            if(d.Signal!=TrackerState.Normal || d.Battery<0)Cancel("power:"+id);
            else if(prior!=null && prior.Signal==TrackerState.Normal && d.Battery>=0 && prior.Battery>=0)
            {
                bool full=prior.Battery<100 && d.Battery==100 && (d.Charging || prior.Charging);
                if(full || d.Charging!=prior.Charging)
                {
                    Cancel("power:"+id);
                    var item=DeviceEvent(d,slot,IslandKind.Power,"power:");
                    item.Body=full?L.T("Charge complète","Fully charged"):
                        d.Charging?L.T("En charge","Charging"):L.T("Débranché","Unplugged");
                    item.Glyph=full?"check":d.Charging?"charge":"battery";
                    item.NotBefore=now+Stopwatch.Frequency/2;
                    Post(item,now);
                }
            }
            bool justLow=false;
            if(limit==0 || d.Charging || d.Battery<0 || d.Battery>limit+2 || d.Signal!=TrackerState.Normal)
            {
                Cancel("low:"+id);
                if(d.Charging || d.Battery>limit+2 || limit==0)low.Remove(id);
            }
            else if(d.Battery<=limit && low.Add(id))
            {
                justLow=true;
                Post(DeviceEvent(d,slot,IslandKind.Battery,"low:"),now);
            }
            // A long-running device can cross 20 min well after the percentage
            // alert. Merge simultaneous crossings and keep the hard threshold.
            if(limit==0 || d.Charging || d.Signal!=TrackerState.Normal || d.Battery<=0 ||
                d.MinutesLeft<=0 || d.MinutesLeft>20)
            {
                Cancel("eta:"+id);
                if(limit==0 || d.Charging || d.MinutesLeft>=30)predicted.Remove(id);
            }
            else if(justLow)
            {
                Cancel("eta:"+id);
                predicted.Add(id);
            }
            else if(predicted.Add(id))
            {
                var item=DeviceEvent(d,slot,IslandKind.Battery,"eta:");
                item.Predictive=true;
                Post(item,now);
            }
            if(prior!=null && (prior.Battery!=d.Battery || prior.MinutesLeft!=d.MinutesLeft ||
                prior.MinutesToFull!=d.MinutesToFull))
            {
                void Update(IslandNotice n)
                {
                    if(n==null || (n.Kind!=IslandKind.Battery && n.Kind!=IslandKind.Power) || n.DeviceId!=id)return;
                    n.Battery=d.Battery;
                    n.Minutes=d.Charging?d.MinutesToFull:d.MinutesLeft;
                }
                Update(Current);
                lock(queue)foreach(var n in queue)Update(n);
            }
        }
        if(previous!=null)
            foreach(var d in previous)
                if(!Array.Exists(devices,x=>Id(x)==Id(d)))
                {
                    string id=Id(d);
                    low.Remove(id);predicted.Remove(id);Cancel("eta:"+id);Cancel("signal:"+id);Cancel("low:"+id);Cancel("power:"+id);
                    if(d.Signal!=TrackerState.Disconnected)
                    {
                        var gone=DeviceEvent(d,d.Tracker?TrackerMap.Resolve(d):d.Slot,IslandKind.Lost,"signal:");
                        gone.Body=L.T("Déconnecté","Disconnected");
                        Post(gone,now);
                    }
                }
        previous=devices;
        PlayStablePower(now);
    }

    // Let brief cable changes cancel each other before making a sound.
    void PlayStablePower(long now)
    {
        if(!pendingPower)return;
        lock(queue)
        {
            pendingPower=false;
            foreach(var item in queue)
                if(item.Kind==IslandKind.Power && item.Expires>now && item.Volume>0)
                {
                    if(item.NotBefore>now){pendingPower=true;continue;}
                    Sound(item,now);
                    item.Volume=0;
                }
        }
    }

    private static IslandNotice DeviceEvent(VrDeviceStatus d,BodySlot slot,IslandKind kind,string key)
    {
        string id=Id(d);
        return new IslandNotice {Kind=kind,Key=key+id,Slot=slot,
            Source=d.Tracker?"TRACKER":d.IsHeadset?L.T("CASQUE","HEADSET"):L.T("MANETTE","CONTROLLER"),
            Title=!d.Tracker?d.Name:slot switch {
                BodySlot.None=>d.Name, BodySlot.LeftFoot=>L.T("Pied gauche","Left foot"),
                BodySlot.RightFoot=>L.T("Pied droit","Right foot"), _=>WristView.SlotLabel(slot) },
            DeviceId=id,Battery=d.Battery,Minutes=d.Charging?d.MinutesToFull:d.MinutesLeft,
            Glyph=d.Tracker?null:d.IsHeadset?"vr":"battery",
            Seconds=kind==IslandKind.Restored?2:kind==IslandKind.Power?3:4};
    }

    internal void Status(string key,string source,string title,string body,string glyph,long now,double delay=0)
    {
        Cancel(key);
        Post(new IslandNotice{Kind=IslandKind.Status,Key=key,Source=source,Title=title,Body=body,Glyph=glyph,
            Seconds=2,NotBefore=now+(long)(delay*Stopwatch.Frequency)},now);
    }

    internal static string Id(VrDeviceStatus d)=>!string.IsNullOrEmpty(d.Serial)?d.Serial:
        d.IsHeadset?"headset":d.Tracker?"tracker#"+d.Index:"controller#"+d.Index;

    private static int Priority(IslandNotice n)=>n.Tone==NotificationSound.Signal?8:n.Tone==11?7:n.Call ? (int)IslandKind.Battery : n.Tone==3?4:(int)n.Kind;

    internal bool ShouldClose(long now)
    {
        if(Current==null || now>=Until)return true;
        lock(queue)
        {
            Prune(now);
            if(queue.Count==0 || Priority(queue[0])<(int)IslandKind.Battery ||
                Priority(queue[0])<=Priority(Current) || queue[0].NotBefore>now)return false;
            // Return the unread part to the same bounded queue before the
            // renderer releases the current image. Never extend its lifetime.
            if(queue.Count<8 && Until-now>=Stopwatch.Frequency && Current.Expires>now &&
                (Current.Kind==IslandKind.Song || Current.Key=="timer" ||
                 Current.Kind==IslandKind.Message && !Current.Call) &&
                !queue.Exists(n=>n.Key==Current.Key || n.Burst!=0 && n.Burst==Current.Burst))
            {
                var resume=Current.Resume((Until-now)/(double)Stopwatch.Frequency);
                int index=0;
                while(index<queue.Count && Priority(queue[index])>Priority(resume))index++;
                queue.Insert(index,resume);
            }
            Until=0;
            return true;
        }
    }

    private void Prune(long now)
    {
        for(int i=queue.Count-1;i>=0;i--)if(queue[i].Expires<=now)
        {queue[i].DisposeAvatar();queue.RemoveAt(i);}
    }

    internal IslandNotice Take(long now,bool sameSurface=false)
    {
        lock(queue)
        {
            Prune(now);
            if(Sleeping)for(int j=queue.Count-1;j>=0;j--)
                if(Quiet(queue[j])){queue[j].DisposeAvatar();queue.RemoveAt(j);}
            int i=0;
            while(i<queue.Count && queue[i].NotBefore>now)i++;
            if(i==queue.Count)return null;
            if(sameSurface)
            {
                // A direct hand-off preserves the size and touch target. Live
                // playback and timer surfaces have independent controls.
                if(Current==null || !(Current.Kind==IslandKind.Message && queue[i].Kind==IslandKind.Message ||
                                      Current.Kind>=IslandKind.Power && queue[i].Kind>=IslandKind.Power))return null;
                Current.DisposeAvatar();
            }
            Current=queue[i];
            lastRefresh=now;
            if(Current.Kind==IslandKind.Power && Current.Volume>0)Sound(Current,now);
            queue.RemoveAt(i);
            Until=now+(long)(Current.Seconds*Stopwatch.Frequency);
            return Current;
        }
    }

    internal void Extend(long now)
    {
        lock(queue)if(Current!=null)Until=now+5*Stopwatch.Frequency;
    }

    internal void Dismiss(bool entireBurst=false)
    {
        lock(queue)
        {
            // A tap also acknowledges the pending replacement, which may be
            // waiting for the next text refresh. Preserve unrelated alerts.
            if(entireBurst && Current!=null && Current.Burst!=0)
                for(int i=queue.Count-1;i>=0;i--)
                    if(queue[i].Burst==Current.Burst){queue[i].DisposeAvatar();queue.RemoveAt(i);}
            Current=null;
            Until=0;
        }
    }
}
