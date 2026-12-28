using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MixMic;

// The avatar already receives the tracked hand through VRChat IK. Only send
// the local watch transform. Sending room coordinates would apply motion twice.
internal sealed class WristOsc : IDisposable
{
    internal const int PreviewPort = 39281;
    private readonly IPEndPoint vrchat,editor;
    private const string Keys="XYZAPRHLEWMNC";
    private readonly byte[][] packets = new byte[Keys.Length][];
    private int sentColor=-1,sentEnergy=-1,sentFlags=-1;
    private long nextLevel;
    private Socket socket;
    private bool dialOnly;
    private bool markers;
    private readonly byte[] markerPacket=Encoding.ASCII.GetBytes("/avatar/parameters/MMW_Stereo\0\0\0,F\0\0");
    internal bool Markers(bool enabled)
    {
        markerPacket[markerPacket.Length-3]=(byte)(enabled?'T':'F');
        try
        {
            socket??=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp){Blocking=false};
            socket.SendTo(markerPacket,vrchat);
            markers=enabled;
            return true;
        }
        catch(SocketException){return false;}
    }
    internal void Configure(int port,bool auto)
    {
        if(port<1024 || port>65535)port=9000;
        if(vrchat.Port==port && dialOnly==auto)return;
        Dispose();
        vrchat.Port=port;
        dialOnly=auto;
    }
    private readonly WristPlacement last = new();
    private int hand;
    private long next, refresh;

    internal WristOsc(int gamePort=9000,int editorPort=PreviewPort)
    {
        vrchat=new IPEndPoint(IPAddress.Loopback,gamePort);
        editor=new IPEndPoint(IPAddress.Loopback,editorPort);
        for(int i=0;i<packets.Length;i++)
        {
            var path=Encoding.ASCII.GetBytes("/avatar/parameters/MMW_"+Keys[i]);
            int tag=(path.Length+4)&~3;
            byte[] data=packets[i]=new byte[tag+(i<9?8:4)];
            path.CopyTo(data,0);
            data[tag]=(byte)',';
            data[tag+1]=(byte)'f';
        }
    }

    internal static float Channel(int i,WristPlacement p,int side)
    {
        // S * OpenVR * S, S=diag(1,1,-1). Pose.Placement composes Y, X, Z.
        float value=i switch
        {
            0=>p.X*5, 1=>p.Y*5, 2=>-p.Z*5,
            3=>-p.Yaw/180, 4=>-p.Pitch/180, 5=>p.Roll/180,
            _=>side==1?-1:side==2?1:0
        };
        return float.IsNaN(value) ? 0 : Math.Max(-1,Math.Min(1,value));
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
    private struct FloatBits
    {
        [System.Runtime.InteropServices.FieldOffset(0)] public float Value;
        [System.Runtime.InteropServices.FieldOffset(0)] public uint Bits;
    }

    private void Send(int axis,float value)
    {
        byte[] packet=packets[axis];
        uint bits=new FloatBits{Value=value}.Bits;
        int offset=packet.Length-4;
        for(int j=0;j<4;j++)packet[offset+j]=(byte)(bits>>(24-j*8));
        socket.SendTo(packet,vrchat);
        if(axis<7)socket.SendTo(packet,editor);
    }

    internal void Update(int side,WristPlacement pose,long now,int color=3,int level=0,int flags=0)
    {
        if((pose==null && !dialOnly) || side==0){Dispose();return;}
        if(now<next)return;
        bool force=now>=refresh || side!=hand;
        bool move=!dialOnly && (force || !last.SameTransform(pose));
        bool meter=force || (level!=sentEnergy && now>=nextLevel);
        if(!move && !meter && color==sentColor && flags==sentFlags)return;
        try
        {
            socket??=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp){Blocking=false};
            if(move)for(int i=0;i<7;i++)Send(i,Channel(i,pose,side));
            if(force || color!=sentColor)Send(7,(color-3)/3f);
            if(meter)
            {
                Send(8,(level-3)/3f);
                sentEnergy=level;
                nextLevel=now+Stopwatch.Frequency/10;
            }
            for(int i=0;i<4;i++)
            {
                int bit=1<<i;
                if(!force && ((flags^sentFlags)&bit)==0)continue;
                byte[] packet=packets[9+i];
                packet[packet.Length-3]=(byte)((flags&bit)!=0?'T':'F');
                socket.SendTo(packet,vrchat);
            }
            sentFlags=flags;sentColor=color;
            hand=side;
            if(move)
            {
                last.X=pose.X;last.Y=pose.Y;last.Z=pose.Z;
                last.Pitch=pose.Pitch;last.Yaw=pose.Yaw;last.Roll=pose.Roll;
            }
            next=now+Stopwatch.Frequency/30;
            if(force)refresh=now+Stopwatch.Frequency;
        }
        catch(SocketException)
        {
            // OSC is optional. A busy port must never stall the VR loop.
            socket?.Dispose();socket=null;
            hand=0;next=now+Stopwatch.Frequency;
        }
    }

    public void Dispose()
    {
        if(markers)Markers(false);
        if(socket==null)return;
        try {if(!dialOnly)Send(6,0);}
        catch(SocketException) {}
        socket.Dispose();socket=null;
        hand=0;next=refresh=0;
    }
}
