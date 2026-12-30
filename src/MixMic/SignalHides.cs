using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MixMic;

// VRChat stores avatar visibility locally. Never write while the client is running.
// Reconcile only identities observed in a signed alert on an explicitly enabled account.
internal sealed class SignalHides
{
    const string Suffix="-show-hide-user.vrcset";
    static readonly string Game=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        @"AppData\LocalLow\VRChat\VRChat");
    static readonly string Folder=Path.Combine(Settings.Dir,"signal-local");
    readonly object gate=new();
    readonly Dictionary<string,HashSet<string>> queued=new();
    internal volatile string Profile="", Status="";
    long next;
    int busy;
    static bool Valid(string uid)=>SignalList.IsId(uid) && uid==uid.ToLowerInvariant();
    static string Target(string owner)=>Path.Combine(Game,"LocalPlayerModerations",owner+Suffix);
    static bool Running()
    {
        var processes=Process.GetProcessesByName("VRChat");
        foreach(var p in processes)p.Dispose();
        return processes.Length!=0;
    }
    string lastPath;
    internal string LastProfile()
    {
        if(!Directory.Exists(Game))return "";
        string log=null;
        foreach(string path in Directory.EnumerateFiles(Game,"output_log_*.txt"))
            if(string.CompareOrdinal(path,log)>0)log=path;
        if(log!=null && lastPath==log && Profile!="")return Profile;
        var owner=log==null?null:VrChatLog.ReadAccount(log);
        lastPath=log;
        return Valid(owner) && File.Exists(Target(owner))?owner:"";
    }
    internal void Remember(string owner,string uid)
    {
        if(!Settings.SignalAlerts || owner!=Settings.HideProfile || owner==uid || !Valid(owner) || !Valid(uid) || SignalLocal.Trusted(uid))return;
        lock(gate)
        {
            if(!queued.TryGetValue(owner,out var ids))queued.Add(owner,ids=new());
            if(ids.Count<512)ids.Add(uid);
        }
        Interlocked.Exchange(ref next,0);
    }
    static void Save(string path,string text,string backup=null)
    {
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllText(temp,text,new UTF8Encoding(false));
            if(File.Exists(path))File.Replace(temp,path,backup);
            else File.Move(temp,path);
        }
        finally{File.Delete(temp);}
    }

    // Ledger states: Q queued, M added by MixMic, S skipped to respect a manual choice.
    internal static int Reconcile(string target,string ledger,string owner,IEnumerable<string> arrivals,
        SignalList list,long now,bool enabled,Func<bool> running)
    {
        if(!Valid(owner))throw new InvalidDataException();
        var state=new Dictionary<string,char>();
        string old=File.Exists(ledger)?File.ReadAllText(ledger):"";
        foreach(string row in old.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries))
        {
            if(row.Length!=41 || !"QMS".Contains(row.Substring(0,1)) || !Valid(row.Substring(1)) ||
                row.Substring(1)==owner)throw new InvalidDataException();
            state.Add(row.Substring(1),row[0]);
        }
        if(enabled && list!=null)
            foreach(string id in arrivals)
                if(id!=owner && Valid(id) && !SignalLocal.Trusted(id) && list.Contains(id,now) && !state.ContainsKey(id))state[id]='Q';
        if(state.Count==0)return 0;
        string Encode()=>string.Concat(state.Select(p=>p.Value+p.Key+"\n"));
        string queued=Encode();
        if(old!=queued)Save(ledger,queued);
        if(running())return state.Values.Count(c=>c=='Q');
        if(enabled && list==null && !state.Keys.Any(SignalLocal.Trusted))return state.Values.Count(c=>c=='Q');
        var file=new FileInfo(target);
        if(!file.Exists || file.Length>8388608 || (file.Attributes&FileAttributes.ReparsePoint)!=0)
            throw new InvalidDataException();
        var original=File.ReadAllBytes(target);
        string raw=Encoding.ASCII.GetString(original);
        string newline=raw.Contains("\r\n")?"\r\n":"\n";
        var lines=raw.Split(new[]{newline},StringSplitOptions.None).ToList();
        if(lines.Last()=="")lines.RemoveAt(lines.Count-1);
        var visible=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var line in lines)
        {
            if(line.Length!=67 || !Valid(line.Substring(0,40)) || line.Substring(40,24)!=new string(' ',24) ||
                !(line.EndsWith("004") || line.EndsWith("005")))throw new InvalidDataException();
            visible.Add(line.Substring(0,40),line);
        }
        bool changed=false;
        foreach(string id in state.Keys.ToArray())
        {
            visible.TryGetValue(id,out var prior);
            string hide=id.PadRight(64)+"004";
            if(enabled && list==null && !SignalLocal.Trusted(id))continue;
            if(!enabled || SignalLocal.Trusted(id) || list?.Contains(id,now)!=true)
            {
                if(state[id]=='M' && prior==hide){lines.Remove(hide);changed=true;}
                state.Remove(id);
            }
            else if(state[id]=='Q')
            {
                if(prior!=null)state[id]='S';
                else {lines.Add(hide);state[id]='M';changed=true;}
            }
            else if(state[id]=='M' && prior!=hide)state[id]='S';
        }
        if(changed)
        {
            if(running() || !original.SequenceEqual(File.ReadAllBytes(target)))throw new IOException();
            Save(target,lines.Count==0?"":string.Join(newline,lines)+newline,ledger+".bak");
        }
        if(state.Count==0)File.Delete(ledger);
        else if(queued!=Encode())Save(ledger,Encode());
        return 0;
    }

    SignalList previousList;
    string previousOwner,previousLogin,previousTrusted;
    bool previousAttached,previousAlerts;
    // Called on the presentation thread. Do not allocate a task or a closure
    // until a setting, session, signed feed, arrival or deadline actually changes.
    internal void Tick(SignalList list,bool attached,string login)
    {
        long now=Stopwatch.GetTimestamp();
        bool alerts=Settings.SignalAlerts;
        string owner=alerts?Settings.HideProfile:"";
        if(!alerts){login=null;list=null;attached=false;}
        if(previousList==list && previousAttached==attached && previousLogin==login &&
           previousTrusted==Settings.SignalTrusted && previousOwner==owner && previousAlerts==alerts && now<Interlocked.Read(ref next))return;
        if(Interlocked.CompareExchange(ref busy,1,0)!=0)return;
        previousList=list;previousOwner=owner;previousAlerts=alerts;
        previousTrusted=Settings.SignalTrusted;
        previousLogin=login;previousAttached=attached;
        Interlocked.Exchange(ref next,long.MaxValue);
        Schedule(list,alerts,owner,attached,login);
    }
    void Schedule(SignalList list,bool alerts,string enabled,bool attached,string login)
    {
        _=Task.Run(()=>{
            int retry=0;
            try
            {
                string latest=!alerts?"":attached ?
                    (Valid(login) && File.Exists(Target(login))?login:""):LastProfile();
                Profile=latest;
                var owners=new HashSet<string>();
                lock(gate)owners.UnionWith(queued.Keys);
                if(Directory.Exists(Folder))
                    foreach(var path in Directory.EnumerateFiles(Folder,"*.queue"))
                    {
                        string id=Path.GetFileNameWithoutExtension(path);
                        if(Valid(id))owners.Add(id);
                    }
                int waiting=0;
                bool deferred=false;
                bool GameOpen()
                {
                    if(attached || Running()){deferred=true;return true;}
                    return false;
                }
                foreach(string owner in owners)
                {
                    string[] ids;
                    lock(gate)ids=queued.TryGetValue(owner,out var set)?set.ToArray():Array.Empty<string>();
                    Directory.CreateDirectory(Folder);
                    int n=Reconcile(Target(owner),Path.Combine(Folder,owner+".queue"),owner,ids,list,
                        DateTimeOffset.UtcNow.ToUnixTimeSeconds(),enabled==owner,GameOpen);
                    if(owner==enabled)waiting+=n;
                    lock(gate)if(queued.TryGetValue(owner,out var done))
                    {
                        done.ExceptWith(ids);
                        if(done.Count==0)queued.Remove(owner);
                    }
                }
                // While attached the log monitor will wake us on game exit.
                // Poll only for orphaned work or for expiry of a managed entry.
                if(!attached && owners.Count>0)
                    retry=deferred?6:60;
                if(alerts && attached && Valid(login) && latest=="")retry=30;
                Status=waiting>0 ? L.F("{0} en attente de fermeture","{0} pending game exit",waiting) :
                    enabled!="" && latest!=enabled ? L.T("Autre compte · en pause","Different account · paused") :
                    enabled!="" && list==null ? L.T("En attente du flux","Waiting for feed") : "";
            }
            catch(Exception){retry=30;Status=L.T("Préférences VRChat indisponibles","VRChat settings unavailable");}
            finally
            {
                if(retry>0)Interlocked.CompareExchange(ref next,Stopwatch.GetTimestamp()+Stopwatch.Frequency*retry,long.MaxValue);
                Volatile.Write(ref busy,0);
            }
        });
    }
}
