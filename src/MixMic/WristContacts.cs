using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace MixMic;

// Listen only while a v4 avatar is recognized. VRChat sends values on change,
// so the nine axes are a delta stream. Seed the untouched axes from OSCQuery.
internal sealed class WristContacts : IDisposable
{
    const int All=511;
    static readonly byte[] Prefix=Encoding.ASCII.GetBytes("/avatar/parameters/MMW_T");
    static readonly byte[] Position=Encoding.ASCII.GetBytes("_SenderLocalPosition");
    static readonly byte[] Bundle=Encoding.ASCII.GetBytes("#bundle\0");
    readonly object gate=new();
    readonly float[] values=new float[9];
    readonly float[] pending=new float[12];
    int received,missing;
    long stamp,packets;
    readonly Socket socket;
    volatile bool stopped;
    internal bool Listening=>socket!=null && !stopped;
    internal readonly int Port;

    internal WristContacts(int port=9001)
    {
        try
        {
            socket=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp);
            socket.ExclusiveAddressUse=true;
            socket.Bind(new IPEndPoint(IPAddress.Loopback,port));
            Port=((IPEndPoint)socket.LocalEndPoint).Port;
            new Thread(Read){IsBackground=true,Name="MixMic wrist contacts"}.Start();
        }
        catch(SocketException){Dispose();}
    }

    internal void Seed(float[] initial)
    {
        // Never treat an old HTTP snapshot as a live pose or overwrite newer UDP deltas.
        if(initial==null || initial.Length!=9)return;
        lock(gate)
        {
            for(int i=0;i<9;i++)
                if((received&(1<<i))==0 && initial[i]>=-1 && initial[i]<=1)
                {
                    values[i]=initial[i];
                    received|=1<<i;
                }
        }
    }

    internal long Snapshot(float[] dest)=>Snapshot(dest,out _);

    internal long Snapshot(float[] dest,out long coordinatePackets)
    {
        lock(gate)
        {
            coordinatePackets=packets;
            if(received!=All || missing!=0 || stamp<=0 || stopped)return -1;
            Array.Copy(values,dest,9);
            return stamp;
        }
    }

    static bool Match(byte[] data,int at,byte[] field)
    {
        for(int i=0;i<field.Length;i++)if(data[at+i]!=field[i])return false;
        return true;
    }
    static int Int32(byte[] b,int at)=>b[at]<<24|b[at+1]<<16|b[at+2]<<8|b[at+3];
    [StructLayout(LayoutKind.Explicit)]
    struct Word
    {
        [FieldOffset(0)]internal int Bits;
        [FieldOffset(0)]internal float Float;
    }
    bool Parse(byte[] b,int start,int length,int depth,ref int mask)
    {
        if(length<4 || (length&3)!=0 || depth>4)return false;
        int end=start+length;
        if(length>=8 && Match(b,start,Bundle))
        {
            if(length<16)return false;
            for(int i=start+16;i<end;)
            {
                int size=Int32(b,i);i+=4;
                if(size<=0 || size>end-i || !Parse(b,i,size,depth+1,ref mask))return false;
                i+=size;
            }
            return true;
        }
        // Discard all unrelated addresses without decoding or recording them.
        if(length<Prefix.Length+2 || !Match(b,start,Prefix))return true;
        int p=start+Prefix.Length;
        int point=b[p++]-'A';
        if(point<0 || point>2)return true;
        int slot=9+point;
        if(b[p]!=0)
        {
            if(end-p<Position.Length+2 || !Match(b,p,Position))return true;
            p+=Position.Length;
            int axis=b[p++]-'X';
            if(axis<0 || axis>2 || b[p]!=0)return true;
            slot=3*point+axis;
        }
        int type=start+((p-start+4)&~3);
        if(end-type!=8 || Int32(b,type)!=0x2c660000)return false;
        for(int i=p+1;i<type;i++)if(b[i]!=0)return false;
        float value=new Word{Bits=Int32(b,type+4)}.Float;
        if(!(value>=-1 && value<=1))return false;
        pending[slot]=value;
        mask|=1<<slot;
        return true;
    }

    private void Read()
    {
        var buffer=new byte[65535];
        try
        {
            while(!stopped)
            {
                int n=socket.Receive(buffer),mask=0;
                long arrival=Stopwatch.GetTimestamp();
                if(!Parse(buffer,0,n,0,ref mask) || mask==0)continue;
                lock(gate)
                {
                    for(int i=0;i<3;i++)
                    {
                        if((mask&(1<<(9+i)))==0)continue;
                        if(pending[9+i]>0)missing&=~(1<<i);
                        else missing|=1<<i;
                    }
                    for(int i=0;i<9;i++)if((mask&(1<<i))!=0)values[i]=pending[i];
                    received|=mask&All;
                    if((mask&All)!=0){stamp=arrival;packets++;}
                }
            }
        }
        catch(ObjectDisposedException){}
        catch(SocketException){}
        finally{Dispose();}
    }

    public void Dispose()
    {
        stopped=true;
        socket?.Dispose();
    }
}
