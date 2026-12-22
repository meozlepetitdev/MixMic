using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MixMic;

namespace WristLab;

// Use the same port when previewing alone. Relinquish it as soon as MixMic starts.
internal sealed class PreviewReceiver : IDisposable
{
    readonly LocalNoticeSocket socket;
    readonly Action<string,string,long> receive;
    readonly Action clear;
    readonly object gate=new object();
    volatile NamedPipeClientStream mirror;
    volatile CancellationTokenSource active;
    internal bool Running=>mirror!=null || socket.Running;
    internal bool Failed=>mirror==null && socket.Failed;
    internal bool Shared=>mirror!=null;
    internal bool Enabled=>active!=null;
    internal int Connections=>socket.Connections;
    internal PreviewReceiver(int port,Action<string,string,long> receive,Action clear)
    {
        this.receive=receive;
        this.clear=clear;
        socket=new LocalNoticeSocket(port,true,receive,()=>{});
    }
    internal void Enable(bool value)
    {
        lock(gate)
        {
            if(value==Enabled)return;
            if(value)
            {
                var source=active=new CancellationTokenSource();
                socket.Enable(true);
                if(socket.Port==42071)_=Task.Run(()=>Follow(source));
            }
            else
            {
                var old=active;
                active=null;
                old.Cancel();
                mirror?.Dispose();mirror=null;
                socket.Enable(false);
                clear();
                if(socket.Port!=42071)old.Dispose();
            }
        }
    }
    async Task Follow(CancellationTokenSource source)
    {
        using(source)
        while(active==source)
        {
            try
            {
                using var channel=NoticeRelay.Connect();
                lock(gate)
                {
                    if(active!=source)return;
                    mirror=channel;
                    socket.Enable(false);
                }
                var buffer=new byte[96*1024];
                int used=0;
                while(active==source && used<buffer.Length)
                {
                    int read=await channel.ReadAsync(buffer,used,buffer.Length-used).ConfigureAwait(false);
                    if(read==0)break;
                    used+=read;
                    int start=0;
                    for(int i=0;i<used;i++)
                    {
                        if(buffer[i]!=10)continue;
                        string frame=Encoding.UTF8.GetString(buffer,start,i-start);
                        lock(gate)if(active==source)receive(frame,"Equicord",Stopwatch.GetTimestamp());
                        start=i+1;
                    }
                    used-=start;
                    if(start>0 && used>0)Buffer.BlockCopy(buffer,start,buffer,0,used);
                }
            }
            catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is TimeoutException ||
                e is InvalidOperationException || e is OperationCanceledException || e is ArgumentException ||
                e is System.Reflection.TargetInvocationException || e is System.Collections.Generic.KeyNotFoundException) {}
            lock(gate)
            {
                if(active!=source)return;
                mirror=null;
                socket.Enable(true);
            }
            try { await Task.Delay(1500,source.Token).ConfigureAwait(false); }
            catch(OperationCanceledException){return;}
        }
    }
    public void Dispose()=>Enable(false);
}
