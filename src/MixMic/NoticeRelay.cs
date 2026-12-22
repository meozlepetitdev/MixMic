using System;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Text;

namespace MixMic;

// MixMic owns the WebSocket while running. The developer preview can subscribe
// to sanitized Equicord frames on the same Windows account. No history or commands.
internal sealed class NoticeRelay : IDisposable
{
    static string Name { get { using var identity=WindowsIdentity.GetCurrent();return "MixMic.Island.v1."+identity.User.Value; } }
    readonly object gate=new object();
    NamedPipeServerStream pipe;
    bool stopped,writing;
    readonly System.Collections.Generic.Queue<byte[]> pending=new System.Collections.Generic.Queue<byte[]>();

    internal NoticeRelay()=>_=Task.Run(Serve);
    async Task Serve()
    {
        while(true)
        {
            try
            {
                using var owner=WindowsIdentity.GetCurrent();
                var acl=new PipeSecurity();
                acl.SetAccessRuleProtection(true,false);
                acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid,null),
                    PipeAccessRights.FullControl,AccessControlType.Deny));
                acl.AddAccessRule(new PipeAccessRule(owner.User,PipeAccessRights.FullControl,AccessControlType.Allow));
                using var next=new NamedPipeServerStream(Name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,4096,65536,acl);
                lock(gate){if(stopped)return;pipe=next;}
                await next.WaitForConnectionAsync().ConfigureAwait(false);
                // No input expected. A read signals a disconnect or a bad peer.
                await next.ReadAsync(new byte[1],0,1).ConfigureAwait(false);
            }
            catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException || e is OperationCanceledException) {}
            lock(gate){pipe=null;pending.Clear();writing=false;if(stopped)return;}
            await Task.Delay(500).ConfigureAwait(false);
        }
    }
    internal void Forward(string frame)
    {
        lock(gate)
        {
            if(stopped || pipe?.IsConnected!=true)return;
            if(pending.Count==8)pending.Dequeue();
            pending.Enqueue(Encoding.UTF8.GetBytes(frame+"\n"));
            if(writing)return;
            writing=true;
            _=Send(pipe);
        }
    }
    async Task Send(NamedPipeServerStream current)
    {
        try
        {
            while(true)
            {
                byte[] bytes;
                lock(gate)
                {
                    if(stopped || current!=pipe)return;
                    if(pending.Count==0){writing=false;return;}
                    bytes=pending.Dequeue();
                }
                await current.WriteAsync(bytes,0,bytes.Length).ConfigureAwait(false);
            }
        }
        catch(Exception e) when(e is IOException || e is InvalidOperationException || e is OperationCanceledException)
        { current.Dispose(); }
    }
    internal static NamedPipeClientStream Connect()
    {
        var client=new NamedPipeClientStream(".",Name,PipeDirection.InOut,PipeOptions.Asynchronous,TokenImpersonationLevel.Identification);
        try { client.Connect(80);return client; }
        catch { client.Dispose();throw; }
    }
    public void Dispose()
    {
        lock(gate){stopped=true;pipe?.Dispose();pending.Clear();}
    }
}
