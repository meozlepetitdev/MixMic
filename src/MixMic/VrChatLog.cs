using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace MixMic;

// Read only new, complete receive events. Never forward a raw line, location or user ID.
internal sealed class VrChatLog : IDisposable
{
    static readonly Regex Received=new Regex(
        @"^\d{4}\.\d\d\.\d\d \d\d:\d\d:\d\d\s+(?:Debug|Log)\s+-\s+Received Notification: <Notification from username:(?<name>.{1,100}?), sender user id:\s*usr_[\w-]+ to usr_[\w-]+ of type:\s*(?<type>\w+), id:\s*(?<id>[\w-]{1,80}),",
        RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));
    readonly Action<string,string> post;
    internal Action<string,string> Joined;
    internal volatile string Account;
    static readonly Regex Login=new Regex(
        @"^\d{4}\.\d\d\.\d\d \d\d:\d\d:\d\d\s+(?:Debug|Log)\s+-\s+\[Authentication[^\]]*\]\s+(?:Preforming|Performing) post login checks for .+ \((usr_[a-fA-F0-9-]{36})\)$",
        RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));
    internal static string LoginAccount(string text)
    {
        var m=Login.Match(text.TrimEnd('\r'));
        if(!m.Success)return null;
        string id=m.Groups[1].Value;
        return Guid.TryParseExact(id.Substring(4),"D",out var guid) && guid!=Guid.Empty ? id.ToLowerInvariant():null;
    }
    internal static string ReadAccount(string path)
    {
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        // Keep only the unfinished line between reads. Decode login records only,
        // even in large logs. The last complete login wins after a switch.
        var bytes=new byte[16384];
        long remaining=Math.Min(1048576,stream.Length);
        int carry=0;
        bool skip=false;
        string found=null;
        while(remaining>0)
        {
            int n=stream.Read(bytes,carry,(int)Math.Min(remaining,bytes.Length-carry));
            if(n==0)break;
            remaining-=n;
            int end=carry+n, start=0;
            while(start<end)
            {
                int lf=Array.IndexOf(bytes,(byte)'\n',start,end-start);
                if(lf<0)break;
                if(!skip && lf-start<8192 && IsLogin(bytes,start,lf))
                    found=LoginAccount(Encoding.UTF8.GetString(bytes,start,lf-start))??found;
                skip=false;
                start=lf+1;
            }
            carry=end-start;
            if(carry>=8192)skip=true;
            if(skip)carry=0;
            else if(carry>0)Buffer.BlockCopy(bytes,start,bytes,0,carry);
        }
        if(carry>0 && stream.Position==stream.Length && IsLogin(bytes,0,carry))
            found=LoginAccount(Encoding.UTF8.GetString(bytes,0,carry))??found;
        return found;
    }
    static bool IsLogin(byte[] bytes,int start,int end)
    {
        int bracket=Array.IndexOf(bytes,(byte)'[',start,Math.Min(64,end-start));
        return bracket>=0 && bracket+2<end && bytes[bracket+1]=='A' && bytes[bracket+2]=='u';
    }
    internal Action<string> Left;
    internal Action ResetRoom;
    readonly HashSet<string> arrivals=new(StringComparer.OrdinalIgnoreCase);
    readonly object gate=new object();
    Timer timer;
    FileStream file;
    string path;
    int poll;
    bool initial=true,overflow;
    readonly DateTime enabledAt=DateTime.UtcNow;
    readonly byte[] block=new byte[16384];
    readonly MemoryStream line=new MemoryStream(512);
    readonly Queue<string> ids=new Queue<string>();
    static readonly Regex Behaviour=new Regex(
        @"^\d{4}\.\d\d\.\d\d \d\d:\d\d:\d\d\s+(?:Debug|Log|Warning|Error)\s+-\s+\[Behaviour\]\s+(?<event>Entering Room|OnPlayerJoined|OnPlayerLeft|OnConnectedToMaster|OnDisconnected|OnConnectionFail|OnFailedToConnect)(?::|\s|$)\s*(?<arg>.*)$",
        RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));
    readonly HashSet<string> friends=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> present=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    static readonly string FriendFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"MixMic","friends.txt");
    DateTime friendStamp,arrival,disconnect;
    bool wasRunning,disconnected;
    string lastRoom="";
    internal static void SaveFriends(HashSet<string> names)
    {
        if(names.Count==0)throw new InvalidDataException();
        Directory.CreateDirectory(Path.GetDirectoryName(FriendFile));
        string temp=FriendFile+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllLines(temp,names);
            if(new FileInfo(temp).Length>1048576)throw new InvalidDataException();
            if(File.Exists(FriendFile))File.Replace(temp,FriendFile,null);
            else File.Move(temp,FriendFile);
        }
        finally{File.Delete(temp);}
    }
    // Older builds stored the VRCX header and full CSV rows verbatim in friends.txt.
    // Re-read them locally without rewriting the user's only copy of the export.
    internal static HashSet<string> LoadFriends()
    {
        var file=new FileInfo(FriendFile);
        if(!file.Exists || file.Length==0 || file.Length>1048576)return new HashSet<string>();
        return FriendExport.Read(FriendFile);
    }

    void Refresh()
    {
        var stamp=File.GetLastWriteTimeUtc(FriendFile);
        if(stamp!=friendStamp)
        {
            try
            {
                var loaded=LoadFriends();
                friends.Clear();
                friends.UnionWith(loaded);
            }
            catch(Exception){ /* Keep processing VRChat events if the old export is damaged. */ }
            friendStamp=stamp;
        }
        var apps=System.Diagnostics.Process.GetProcessesByName("VRChat");
        foreach(var app in apps)app.Dispose();
        bool running=apps.Length!=0;
        if(wasRunning && !running)
        {
            Disconnect("offline");
            CloseFile();
        }
        if(!wasRunning && running)disconnected=false;
        wasRunning=running;
    }
    void Disconnect(string reason)
    {
        disconnect=default;
        lastRoom="";
        arrivals.Clear();
        ResetRoom?.Invoke();
        present.Clear();
        if(disconnected)return;
        disconnected=true;
        post("VRChat",reason);
    }
    internal volatile bool Attached;
    internal VrChatLog(Action<string,string> post):this(post,null)
    {
        timer=new Timer(Read,null,Timeout.Infinite,Timeout.Infinite);
        timer.Change(0,500);
    }

    // Parser-only constructor for deterministic replay without a running game.
    internal VrChatLog(Action<string,string> post,IEnumerable<string> knownFriends)
    {
        this.post=post;
        if(knownFriends!=null)friends.UnionWith(knownFriends);
    }

    void Read(object state)
    {
        if(!Monitor.TryEnter(gate))return;
        try
        {
            if(timer==null)return;
            if(poll++%6==0)
            {
                Refresh();
                if(!wasRunning){initial=true;return;}
                string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    @"AppData\LocalLow\VRChat\VRChat");
                string latest=null;
                if(Directory.Exists(dir))
                    foreach(string name in Directory.EnumerateFiles(dir,"output_log_*.txt"))
                        if(string.CompareOrdinal(name,latest)>0)latest=name;
                if(latest!=path || file==null && latest!=null)
                {
                    CloseFile();
                    if(latest!=null)
                    {
                        file=new FileStream(latest,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                        path=latest;
                        if(initial && File.GetCreationTimeUtc(latest)<enabledAt)
                        {
                            file.Seek(0,SeekOrigin.End);
                            Account=ReadAccount(latest);
                        }
                        Attached=true;
                    }
                }
                initial=false;
            }
            if(file==null)return;
            long length=file.Length;
            if(file.Position>length || length-file.Position>1024*1024)
            {
                file.Position=Math.Max(0,length-131072);
                overflow=file.Position!=0;
                line.SetLength(0);
            }
            for(int i=0;i<8 && file.Position<length;i++)
            {
                int count=file.Read(block,0,block.Length);
                if(count==0)break;
                for(int j=0;j<count;j++)
                {
                    byte value=block[j];
                    if(value==10)
                    {
                        if(!overflow && line.Length>36 && line.GetBuffer()[0]=='2')
                        {
                            var raw=line.GetBuffer();
                            int len=(int)line.Length;
                            // All supported entries begin with the timestamp and log level.
                            // Skip unrelated diagnostics before allocating a managed string.
                            int dash=Array.IndexOf(raw,(byte)'-',19,len-19);
                            if(dash>=0)
                            {
                                int p=dash+1;
                                while(p<len && (raw[p]==' ' || raw[p]=='\t'))p++;
                                if(p+1<len && (raw[p]=='R' || raw[p]=='[' && (raw[p+1]=='A' || raw[p+1]=='B')))
                                    Accept(Encoding.UTF8.GetString(raw,0,len),DateTime.UtcNow);
                            }
                        }
                        line.SetLength(0);
                        overflow=false;
                    }
                    else if(line.Length<8192)line.WriteByte(value);
                    else overflow=true;
                }
            }
            if(disconnect!=default && disconnect<=DateTime.UtcNow)
            {
                Disconnect("offline");
            }
        }
        catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is RegexMatchTimeoutException ||
            e is System.ComponentModel.Win32Exception || e is InvalidOperationException || e is System.Reflection.TargetInvocationException)
        { CloseFile();initial=true; }
        finally { Monitor.Exit(gate); }
    }

    internal void Accept(string text,DateTime now)
    {
        if(text.Contains("[Authentication"))
        {
            string account=LoginAccount(text);
            if(account!=null && Account!=account){Account=account;arrivals.Clear();ResetRoom?.Invoke();}
            return;
        }
        if(text.IndexOf("[Behaviour]",StringComparison.Ordinal)>=0)
        {
            var lineEvent=Behaviour.Match(text);
            if(!lineEvent.Success)return;
            string arg=lineEvent.Groups["arg"].Value.Trim();
            switch(lineEvent.Groups["event"].Value)
            {
                case "OnConnectedToMaster":disconnect=default;disconnected=false;break;
                case "Entering Room":
                    disconnect=default;disconnected=false;present.Clear();arrivals.Clear();ResetRoom?.Invoke();
                    arrival=now.AddSeconds(12);
                    if(arg!="" && arg!=lastRoom)post(arg.Length>80?arg.Substring(0,80):arg,"world");
                    lastRoom=arg;break;
                case "OnPlayerJoined":case "OnPlayerLeft":
                    int split=arg.LastIndexOf(" (usr_",StringComparison.Ordinal);
                    if(split<1 || !arg.EndsWith(")",StringComparison.Ordinal))break;
                    string name=arg.Substring(0,split),user=arg.Substring(split+2,arg.Length-split-3);
                    bool join=lineEvent.Groups["event"].Value=="OnPlayerJoined";
                    // Incidents are independent of friendship and the quiet period on room entry.
                    if(!join){if(arrivals.Remove(user))Left?.Invoke(user);}
                    else if(Joined!=null && !disconnected && disconnect==default && arrivals.Count<1024 &&
                        user.Length==40 && Guid.TryParseExact(user.Substring(4),"D",out _) && arrivals.Add(user))
                        Joined(user,name);
                    if(!friends.Contains(user) && !friends.Contains(name))break;
                    bool change=join?present.Add(user):present.Remove(user);
                    if(change && now>arrival && disconnect==default && !disconnected)post(name,join?"join":"leave");
                    break;
                case "OnDisconnected":
                    if(arg=="DisconnectByClientLogic"){disconnect=now.AddSeconds(12);break;}
                    Disconnect(arg.IndexOf("Timeout",StringComparison.OrdinalIgnoreCase)>=0 ||
                        arg.IndexOf("Transport",StringComparison.OrdinalIgnoreCase)>=0?"network":"error");
                    break;
                case "OnConnectionFail":case "OnFailedToConnect":Disconnect("error");break;
            }
            return;
        }
        var match=Received.Match(text);
        if(!match.Success || text.Contains("m seen:True"))return;
        string type=match.Groups["type"].Value,id=match.Groups["id"].Value;
        if(ids.Contains(id))return;
        if(ids.Count>=128)ids.Dequeue();
        ids.Enqueue(id);
        if(type=="boop" || type=="invite" || type=="requestInvite" || type=="friendRequest" ||
           type=="inviteResponse" || type=="requestInviteResponse")
            post(match.Groups["name"].Value.Trim(),type);
    }

    void CloseFile()
    {
        Attached=false;
        Account=null;
        file?.Dispose();file=null;path=null;line.SetLength(0);overflow=false;
    }
    public void Dispose()
    {
        lock(gate)
        {
            timer?.Dispose();timer=null;
            CloseFile();line.Dispose();
        }
    }
}
