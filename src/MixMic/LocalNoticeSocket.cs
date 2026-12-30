using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace MixMic;

// This endpoint only receives text. Equicord runs in Discord's renderer,
// so it supplies an Origin. Other desktop clients keep their no-Origin rule.
internal class LocalNoticeSocket : IDisposable
{
    internal const int MaxEquicord=256*1024;
    internal readonly int Port;
    private readonly bool equicordOnly;
    private readonly Action<string,string,long> receive;
    private readonly Action clear;
    internal int Connections=>Volatile.Read(ref clients);
    internal LocalNoticeSocket(int port,bool equicordOnly,Action<string,string,long> receive,Action clear)
    {
        Port=port;
        this.equicordOnly=equicordOnly;
        this.receive=receive;
        this.clear=clear;
    }

    private bool AllowOrigin(string client,string[] origins)
    {
        if(equicordOnly && client!="Equicord")return false;
        if(client=="MixMicPlayer")return false;
        if(origins==null)return true;
        if(origins.Length!=1 || client!="Equicord")return false;
        return origins[0]=="https://discord.com" || origins[0]=="https://ptb.discord.com" ||
            origins[0]=="https://canary.discord.com";
    }

    // Keep a small text payload and at most one bounded avatar. Never pass
    // Discord URLs, actions, audio paths or other XSOverlay fields to the wrist.
    internal static string Normalize(string data)
    {
        if(string.IsNullOrEmpty(data) || data.Length>MaxEquicord)return null;
        var json=new JavaScriptSerializer {MaxJsonLength=MaxEquicord,RecursionLimit=6};
        string Text(Dictionary<string,object> d,string key,int max)
        {
            if(!d.TryGetValue(key,out var v) || !(v is string text))return "";
            if(text.Length<=max)return text;
            int n=char.IsHighSurrogate(text[max-1]) ? max-1:max;
            return text.Substring(0,n);
        }
        double Number(Dictionary<string,object> d,string key,double fallback,double min,double max)
        {
            if(!d.TryGetValue(key,out var value))return fallback;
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
            if(!(json.DeserializeObject(data) is Dictionary<string,object> msg) ||
                Text(msg,"target",40)!="xsoverlay" || Text(msg,"command",40)!="SendNotification" ||
                (Text(msg,"sender",40)!="Vencord" && Text(msg,"sender",40)!="Equicord") ||
                !msg.TryGetValue("jsonData",out var inner))return null;
            if(inner is string serialized)inner=json.DeserializeObject(serialized);
            if(!(inner is Dictionary<string,object> fields))return null;
            if(fields.TryGetValue("type",out var kind) && !Equals(kind,1))return null;
            string title=Text(fields,"title",160),body=Text(fields,"content",480);
            if(string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(body))return null;
            string icon="";
            if(fields.TryGetValue("useBase64Icon",out var iconFlag) && iconFlag is bool useIcon && useIcon &&
                fields.TryGetValue("icon",out var rawIcon) && rawIcon is string encodedIcon &&
                encodedIcon.Length>0 && encodedIcon.Length<=64*1024)
                icon=encodedIcon;
            double seconds=Number(fields,"timeout",4,1,10);
            int height=(int)Math.Round(Number(fields,"height",100,100,250));
            double opacity=Number(fields,"opacity",1,0,1),volume=Number(fields,"volume",0,0,1);
            string audioPath=Text(fields,"audioPath",16);
            if(audioPath!="default" && audioPath!="warning" && audioPath!="error")audioPath="default";
            return json.Serialize(new {target="xsoverlay",command="SendNotification",jsonData=new {
                title,content=body,timeout=seconds,height,opacity,volume,audioPath,sourceApp="Discord",
                useBase64Icon=icon.Length>0,icon
            }});
        }
        catch(Exception e) when(e is ArgumentException || e is InvalidOperationException || e is FormatException || e is OverflowException)
        {return null;}
    }

    private readonly HashSet<WebSocket> sockets=new HashSet<WebSocket>();
    private volatile HttpListener listener;
    private int clients;
    private bool enabled;
    private long retryAt;
    internal Action<string> Mirror {get;set;}
    internal volatile bool Failed;
    internal bool Running=>listener!=null && !Failed;


    internal void Enable(bool value)
    {
        if(enabled==value && (!Failed || Stopwatch.GetTimestamp()<retryAt))return;
        retryAt=Stopwatch.GetTimestamp()+2*Stopwatch.Frequency;
        if(enabled && value)Stop();
        enabled=value;
        Failed=false;
        if(!value){Stop();return;}
        HttpListener host=null;
        try
        {
            host=new HttpListener();
            host.Prefixes.Add("http://127.0.0.1:"+Port+"/");
            host.Start();
            listener=host;
            _=Listen(host);
        }
        catch(Exception e) when(e is HttpListenerException || e is InvalidOperationException || e is NotSupportedException)
        {host?.Close();Failed=true;}
    }

    private async Task Listen(HttpListener host)
    {
        try
        {
            while(host==listener)
            {
                var ctx=await host.GetContextAsync().ConfigureAwait(false);
                var req=ctx.Request;
                string client=req.QueryString["client"];
                if(host!=listener || !req.IsWebSocketRequest || !IPAddress.IsLoopback(req.RemoteEndPoint.Address) ||
                    req.Url.AbsolutePath!="/" || !AllowOrigin(client,req.Headers.GetValues("Origin")) ||
                    string.IsNullOrWhiteSpace(client) || client.Length>32 ||
                    !System.Text.RegularExpressions.Regex.IsMatch(client,@"\A[\p{L}\p{N} ._-]+\z") ||
                    Volatile.Read(ref clients)>=4)
                {
                    ctx.Response.StatusCode=403;
                    ctx.Response.Close();
                    continue;
                }
                Interlocked.Increment(ref clients);
                _=Receive(ctx,host,client);
            }
        }
        catch(Exception) { if(host==listener) Failed=true; }
    }

    private async Task Receive(HttpListenerContext ctx,HttpListener host,string client)
    {
        WebSocket ws=null;
        try
        {
            ws=(await ctx.AcceptWebSocketAsync(null).ConfigureAwait(false)).WebSocket;
            lock(sockets)
            {
                if(host!=listener)return;
                sockets.Add(ws);
            }
            bool discord=client=="Equicord";
            var buffer=new byte[discord?MaxEquicord:8192];
            var utf8=new UTF8Encoding(false,true);
            long window=0;
            int received=0;
            while(host==listener && ws.State==WebSocketState.Open)
            {
                int count=0;
                WebSocketReceiveResult part;
                do
                {
                    if(count==buffer.Length)return;
                    part=await ws.ReceiveAsync(new ArraySegment<byte>(buffer,count,buffer.Length-count),
                        CancellationToken.None).ConfigureAwait(false);
                    if(part.MessageType==WebSocketMessageType.Close)
                    {
                        await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,"",CancellationToken.None).ConfigureAwait(false);
                        return;
                    }
                    if(part.MessageType!=WebSocketMessageType.Text || (part.Count==0 && !part.EndOfMessage))return;
                    count+=part.Count;
                }while(!part.EndOfMessage);
                long now=Stopwatch.GetTimestamp();
                if(now-window>=Stopwatch.Frequency){window=now;received=0;}
                if(++received>5)continue;
                string frame=utf8.GetString(buffer,0,count);
                if(discord)
                {
                    frame=Normalize(frame);
                    if(frame==null)continue;
                }
                lock(sockets)if(host==listener)
                {
                    if(discord)Mirror?.Invoke(frame);
                    receive(frame,client,now);
                }
            }
        }
        catch(Exception) { /* A malformed frame or a closed client only ends this connection. */ }
        finally
        {
            Interlocked.Decrement(ref clients);
            if(ws!=null)
            {
                lock(sockets)sockets.Remove(ws);
                ws.Dispose();
            }
        }
    }

    private void Stop()
    {
        var host=listener;
        listener=null;
        host?.Close();
        lock(sockets)
        {
            foreach(var ws in new List<WebSocket>(sockets))ws.Abort();
            sockets.Clear();
            clear();
        }
    }

    public virtual void Dispose()=>Enable(false);
}
