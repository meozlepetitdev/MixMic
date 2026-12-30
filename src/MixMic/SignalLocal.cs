using System;
using System.Collections.Generic;
using System.Linq;

namespace MixMic;

// The list a user explicitly trusts is local to this PC. Room membership and
// alerts are kept in bounded memory only, never persisted or sent to the feed.
internal sealed class SignalLocal
{
    internal sealed class Entry
    {
        internal readonly string Id,Name;
        internal readonly DateTime When;
        internal Entry(string id,string name)
        {
            Id=id.ToLowerInvariant();
            name=string.IsNullOrWhiteSpace(name)?L.T("Joueur","Player"):name;
            Name=name.Length>48?name.Substring(0,char.IsHighSurrogate(name[47])?47:48):name;
            When=DateTime.UtcNow;
        }
        internal string Title=>Settings.Streamer ? IslandNotice.Mask(Name) : Name;
        internal string Identity=>Settings.Streamer?"":(" · …"+Id.Substring(34));
    }

    const int MaxRecent=32, MaxHistory=24;
    internal const int MaxTrusted=128;
    readonly object gate=new();
    readonly List<Entry> recent=new(), history=new();
    internal volatile int Revision;
    internal static string ParseProfile(string value)
    {
        if(string.IsNullOrWhiteSpace(value) || value.Length>120)return null;
        value=value.Trim().TrimEnd('/');
        foreach(var prefix in new[]{"https://vrchat.com/home/user/","https://www.vrchat.com/home/user/"})
            if(value.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)){value=value.Substring(prefix.Length);break;}
        return SignalList.IsId(value)?value.ToLowerInvariant():null;
    }
    internal static string Normalize(string saved)
    {
        if(string.IsNullOrEmpty(saved) || saved.Length>MaxTrusted*41)return "";
        return string.Join(",",saved.Split(',').Where(SignalList.IsId).Select(i=>i.ToLowerInvariant()).Distinct().Take(MaxTrusted));
    }
    internal static bool Trusted(string id)=>!string.IsNullOrEmpty(Settings.SignalTrusted) &&
        SignalList.IsId(id) && Settings.SignalTrusted.IndexOf(id,StringComparison.OrdinalIgnoreCase)>=0;
    internal static bool Trust(string id,bool value)
    {
        if(!SignalList.IsId(id))return false;
        id=id.ToLowerInvariant();
        var ids=Settings.SignalTrusted.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries).ToList();
        if(!value)ids.Remove(id);
        else if(!ids.Contains(id))
        {
            if(ids.Count>=MaxTrusted)return false;
            ids.Add(id);
        }
        Settings.SignalTrusted=string.Join(",",ids);
        return true;
    }
    internal static string ReportUrl(string id)=>SignalList.IsId(id)?SignalFeed.Origin+"/#report="+id.ToLowerInvariant():null;

    internal void Arrived(string id,string name)
    {
        if(!SignalList.IsId(id))return;
        lock(gate)
        {
            recent.RemoveAll(e=>e.Id.Equals(id,StringComparison.OrdinalIgnoreCase));
            recent.Insert(0,new Entry(id,name));
            if(recent.Count>MaxRecent)recent.RemoveAt(MaxRecent);
            Revision++;
        }
    }
    internal void Alerted(string id,string name)
    {
        if(!SignalList.IsId(id) || Trusted(id))return;
        lock(gate)
        {
            history.Insert(0,new Entry(id,name));
            if(history.Count>MaxHistory)history.RemoveAt(MaxHistory);
            Revision++;
        }
    }
    internal Entry[] Entries(int tab)
    {
        lock(gate)
        {
            if(tab==2)return history.ToArray();
            if(tab==3)return Settings.SignalTrusted.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries)
                .Select(id=>recent.Find(x=>x.Id==id)??history.Find(x=>x.Id==id)??new Entry(id,L.T("Profil de confiance","Trusted profile"))).ToArray();
            return recent.ToArray();
        }
    }
    internal bool CanReport(Entry e)
    {
        lock(gate)return Settings.SignalAlerts && e!=null && recent.Contains(e);
    }
    internal void Clear(bool roomOnly=false)
    {
        lock(gate)
        {
            if(!roomOnly)history.Clear();
            recent.Clear();
            Revision++;
        }
    }
    internal void ClearHistory(){lock(gate){history.Clear();Revision++;}}
}
