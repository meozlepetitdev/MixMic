using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace MixMic;

internal sealed class IslandServer : LocalNoticeSocket
{
    private NoticeRelay relay;
    private VrChatLog log;
    internal bool GameAttached=>log?.Attached==true;
    private readonly IslandFeed inbox;
    internal readonly SignalFeed Signals=new();
    internal readonly SignalHides Hides=new();
    internal readonly SignalLocal Local=new();
    bool trackingRoom;
    readonly object signalGate=new();
    // Keep only current, recent arrivals in memory while the initial signed list loads.
    readonly Dictionary<string,(string Name,long Joined,string Owner)> arrivals=new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> pending=new(StringComparer.OrdinalIgnoreCase);
    SignalList checkedList;
    long last,showAfter;
    internal Action<string,bool> Alert;
    internal void TestSignal()=>ShowSignal("Pixel",true);
    void ShowSignal(string name,bool demo)
    {
        if(Settings.Streamer)name=IslandNotice.Mask(name);
        Alert?.Invoke(name,demo);
        if(Settings.SmartIsland)
            inbox.Post(new IslandNotice{Key="vrc:signal-alert",Kind=IslandKind.Message,Source="VRChat",
                Title=name,Body=demo?L.T("Test · Signal VR","Test · Signal VR"):
                    L.T("Incident signalé · Vérifie l’avatar","Reported incident · Check avatar"),
                Warning=true,Glyph="vr",Tone=NotificationSound.Signal,Volume=0,Seconds=6},System.Diagnostics.Stopwatch.GetTimestamp());
        NotificationSound.Play(NotificationSound.Signal);
    }
    void Joined(string id,string name)
    {
        if(!Settings.SignalAlerts)return;
        lock(signalGate)
        {
            if(!Settings.SignalAlerts || id.Equals(log?.Account,StringComparison.OrdinalIgnoreCase))return;
            trackingRoom=true;
            Local.Arrived(id,name);
            if(SignalLocal.Trusted(id))return;
            long now=Stopwatch.GetTimestamp();
            arrivals[id]=(name.Length>48?name.Substring(0,48):name,now,log?.Account);
            if(Signals.Current!=null)
            {
                if(Signals.Match(id))QueueAlert(id,now);
            }
        }
    }
    void QueueAlert(string id,long now)
    {
        Hides.Remember(arrivals[id].Owner,id);
        if(pending.Add(id) && pending.Count==1)
            showAfter=Math.Max(now+Stopwatch.Frequency/2,last+7*Stopwatch.Frequency);
    }
    void Left(string id){lock(signalGate){arrivals.Remove(id);pending.Remove(id);}}
    void ResetRoom(){lock(signalGate){arrivals.Clear();pending.Clear();last=0;Local.Clear(roomOnly:true);}}
    void PumpSignals()
    {
        string title;
        lock(signalGate)
        {
            if(!Settings.SignalAlerts)
            {
                if(trackingRoom){ResetRoom();Local.Clear();trackingRoom=false;}
                return;
            }
            long now=Stopwatch.GetTimestamp();
            if(checkedList!=Signals.Current)
            {
                checkedList=Signals.Current;
                foreach(var id in new List<string>(arrivals.Keys))
                    if(now-arrivals[id].Joined<=60*Stopwatch.Frequency && Signals.Match(id))QueueAlert(id,now);
                    else if(now-arrivals[id].Joined>60*Stopwatch.Frequency || pending.Contains(id))Left(id);
            }
            if(arrivals.Count>0 && now>=pruneAfter)
            {
                pruneAfter=now+5*Stopwatch.Frequency;
                foreach(var id in new List<string>(arrivals.Keys))
                    if(now-arrivals[id].Joined>60*Stopwatch.Frequency)Left(id);
            }
            if(pending.Count==0 || now<showAfter)return;
            string first=null;
            int count=0;
            foreach(var id in pending)
            {
                if(Signals.Match(id)){first=arrivals[id].Name;Local.Alerted(id,first);count++;}
                arrivals.Remove(id);
            }
            pending.Clear();
            if(count==0)return;
            last=now;
            title=count==1?first:L.F("{0} profils signalés","{0} flagged profiles",count);
        }
        ShowSignal(title,false);
    }
    long pruneAfter;
    internal IslandServer(IslandFeed feed)
        :base(42071,false,(frame,client,now)=>feed.Post(IslandNotice.Parse(frame,client),now),feed.ClearMessages)
    {
        inbox=feed;
        Mirror=frame=>relay?.Forward(frame);
    }

    internal void UpdateSources()
    {
        bool socket=Settings.SmartIsland && Settings.IslandSocket;
        if(socket)relay??=new NoticeRelay();
        Enable(socket);
        if(!socket){relay?.Dispose();relay=null;}
        Signals.Update();
        Hides.Tick(Signals.Current,GameAttached,log?.Account);
        PumpSignals();
        if(Settings.SmartIsland && Settings.IslandVrChat || Settings.SignalAlerts)
            log??=new VrChatLog((name,type)=>{if(Settings.SmartIsland && Settings.IslandVrChat)inbox.VrChat(name,type);})
                {Joined=Joined,Left=Left,ResetRoom=ResetRoom};
        else if(log!=null){log.Dispose();log=null;inbox.ClearSource(true);}
    }
    public override void Dispose()
    {
        base.Dispose();
        relay?.Dispose();
        log?.Dispose();
        inbox.Clear();
    }
}
