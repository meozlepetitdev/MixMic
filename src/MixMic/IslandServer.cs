namespace MixMic;

internal sealed class IslandServer : LocalNoticeSocket
{
    private NoticeRelay relay;
    private VrChatLog log;
    internal bool GameAttached=>log?.Attached==true;
    private readonly IslandFeed inbox;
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
        if(Settings.SmartIsland && Settings.IslandVrChat)log??=new VrChatLog(inbox.VrChat);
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
