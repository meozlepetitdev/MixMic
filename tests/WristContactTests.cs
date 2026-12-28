using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace MixMic;

// No VR runtime required. Real loopback datagrams, synthetic contact positions.
internal static class WristContactTests
{
    const string Prefix="/avatar/parameters/MMW_T";
    const float Width=.043f;
    const int Warmup=25, Count=240;
    static int checks;
    static readonly WristProfile Watch=new(){Hand=1,Marker="test",Width=Width};
    static readonly float[] Grip=Pose.RotX(-75,.12f,1.35f,-.40f);
    static long Now()=>Stopwatch.GetTimestamp();
    static double Ms(long ticks)=>ticks*1000.0/Stopwatch.Frequency;
    static void Check(bool success,string detail)
    {
        checks++;
        if(!success)throw new Exception(detail);
    }

    static byte[] Message(string address,float value)
    {
        var path=Encoding.ASCII.GetBytes(address);
        int size=(path.Length+4)&~3;
        var data=new byte[size+8];
        path.CopyTo(data,0);
        data[size]=(byte)',';
        data[size+1]=(byte)'f';
        byte[] raw=BitConverter.GetBytes(value);
        if(BitConverter.IsLittleEndian)Array.Reverse(raw);
        raw.CopyTo(data,size+4);
        return data;
    }
    static byte[] Axis(int i,float value)=>
        Message(Prefix+"ABC"[i/3]+"_SenderLocalPosition"+"XYZ"[i%3],value);
    static byte[] Bundle(params byte[][] children)
    {
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream);
        writer.Write(Encoding.ASCII.GetBytes("#bundle\0"));
        writer.Write(IPAddress.HostToNetworkOrder(1L));
        foreach(var child in children)
        {
            writer.Write(IPAddress.HostToNetworkOrder(child.Length));
            writer.Write(child);
        }
        return stream.ToArray();
    }
    static float[] PoseAt(int sign,bool delta=false)
    {
        // In the single-axis trial B rotates ±12° around AC. Only B.z
        // changes. Otherwise the entire fixture additionally translates.
        float shift=delta?0:.006f*sign;
        float x=-.032f+shift,y=.004f-shift,z=-.035f+shift;
        double angle=sign*Math.PI/15;
        return new[]{x,y,z, x+Width*(float)Math.Cos(angle),y,z+Width*(float)Math.Sin(angle), x,y+Width,z};
    }
    static byte[][] Frames(float[] pose,int mode)
    {
        if(mode==2)return new[]{Axis(5,pose[5])};
        var packet=new byte[9][];
        for(int i=0;i<9;i++)packet[i]=Axis(i,pose[i]);
        return mode==0?new[]{Bundle(packet)}:packet;
    }
    static bool Same(float[] a,float[] b)
    {
        for(int i=0;i<9;i++)if(a[i]!=b[i])return false;
        return true;
    }

    sealed class Link : IDisposable
    {
        internal readonly WristContacts Rx=new(0);
        readonly Socket tx=new(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp);
        internal readonly float[] Snapshot=new float[9];
        internal Link()
        {
            Check(Rx.Listening && Rx.Port>0,"ephemeral loopback socket");
            tx.Connect(new IPEndPoint(IPAddress.Loopback,Rx.Port));
        }
        internal void Send(byte[] packet)=>tx.Send(packet);
        internal long Read()=>Rx.Snapshot(Snapshot);
        internal long Await(float[] expected,long previous=-1)
        {
            long start=Now();
            do
            {
                long at=Read();
                if(at>previous && Same(expected,Snapshot))return at;
                Thread.Sleep(1);
            }while(Ms(Now()-start)<1200);
            throw new Exception("No matching complete OSC snapshot.");
        }
        public void Dispose()
        {
            tx.Dispose();
            Rx.Dispose();
        }
    }

    static void Protocol()
    {
        float[] p=PoseAt(1);
        using(var partial=new Link())
        {
            partial.Rx.Seed(null);
            partial.Rx.Seed(new float[8]);
            for(int i=0;i<8;i++)partial.Send(Axis(i,p[i]));
            Thread.Sleep(30);
            Check(partial.Read()<0,"eight axes are incomplete");
            partial.Send(Axis(8,p[8]));
            long stamp=partial.Await(p);
            Check(partial.Rx.Snapshot(partial.Snapshot,out long packets)==stamp && packets==9,"count coordinate packets");
            partial.Rx.Seed(PoseAt(-1));
            Check(partial.Read()==stamp && Same(partial.Snapshot,p),"seed cannot overwrite live UDP");
            partial.Rx.Dispose();
            Check(!partial.Rx.Listening && partial.Read()<0,"disabled receiver");
        }
        using(var seed=new Link())
        {
            var init=(float[])p.Clone();
            init[4]=float.NaN;
            seed.Rx.Seed(init);
            Check(seed.Read()<0,"HTTP seed alone cannot establish a live pose");
            seed.Send(Axis(0,p[0]));
            Thread.Sleep(30);
            Check(seed.Read()<0,"invalid OSCQuery field cannot complete the frame");
            seed.Send(Axis(4,p[4]));
            Check(seed.Await(p)>0,"deltas complete valid seed");
        }
        using var link=new Link();
        link.Rx.Seed(p);
        Check(link.Read()<0,"valid seed still needs UDP");
        link.Send(Axis(3,p[3]));
        var prev=link.Await(p);
        p[1]+=.00001f;
        link.Send(Bundle(Message("/unrelated",1),Bundle(Bundle(Axis(1,p[1])))));
        prev=link.Await(p,prev);
        Check(link.Snapshot[1]==p[1],"nested bundle");
        Check(link.Rx.Snapshot(link.Snapshot,out long total)==prev && total==2,"bundle counts once");

        // Finish each invalid frame with a valid update on another axis.
        // On ordered loopback delivery a leaked bad field remains observable.
        void Reject(byte[] packet,string name)
        {
            link.Send(packet);
            p[8]+=.00001f;
            link.Send(Axis(8,p[8]));
            long start=Now(),at;
            do
            {
                at=link.Read();
                if(at>prev && link.Snapshot[8]==p[8])break;
                Thread.Sleep(1);
            }while(Ms(Now()-start)<1200);
            Check(at>prev && Same(link.Snapshot,p),"rejection failed for "+name);
            prev=at;
        }
        foreach(float bad in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity,1.01f,-1.01f})
            Reject(Bundle(Axis(2,.5f),Axis(3,bad)),"invalid float in bundle");
        var wrongType=Axis(1,.4f);
        wrongType[wrongType.Length-7]=(byte)'i';
        Reject(wrongType,"integer type");
        Reject(Bundle(Axis(1,.4f),wrongType),"bundle atomicity");
        Reject(Message(Prefix+"D_SenderLocalPositionX",.5f),"unsupported point");
        Reject(Message(Prefix+"B_SenderLocalPositionQ",.5f),"unsupported axis");
        Reject(Message(Prefix+"A_SenderLocalPositionXX",.5f),"suffix");
        var padding=Axis(2,.4f);
        padding[padding.Length-9]=1;
        Reject(padding,"nonzero OSC string padding");
        var broken=Bundle(Axis(2,.4f));
        broken[16]=0x7f;
        Reject(broken,"excessive OSC element length");
        broken[16]=0xff;
        Reject(broken,"negative OSC element length");
        Reject(Bundle(Axis(0,.3f),new byte[0]),"zero-sized OSC element");
        Reject(Bundle(Bundle(Bundle(Bundle(Bundle(Axis(0,.3f)))))),"nested too deeply");
        byte[] valid=Axis(2,.4f);
        foreach(int n in new[]{1,4,8,24,28,44,48,52,55})
        {
            var truncated=new byte[n];
            Array.Copy(valid,truncated,n);
            Reject(truncated,"truncated OSC packet");
        }
        var solver=new WristTriad();
        var result=new float[12];
        link.Send(Frames(p,0)[0]);
        prev=link.Await(p,prev);
        Check(solver.Solve(Watch,Grip,link.Snapshot,prev,Now(),result),"valid complete bundle");
        link.Send(Message(Prefix+"A",0));
        long stop=Now();
        while(link.Read()>0 && Ms(Now()-stop)<1200)Thread.Sleep(1);
        Check(link.Read()<0,"lost contact must invalidate snapshot");
        Thread.Sleep(WristTriad.HoldMilliseconds+20);
        Check(!solver.Solve(Watch,Grip,link.Snapshot,link.Read(),Now(),result),"bounded hold after signal loss");
        link.Send(Bundle(Message(Prefix+"A",.7f),Frames(p,0)[0]));
        prev=link.Await(p,prev);
        Check(solver.Solve(Watch,Grip,link.Snapshot,prev,Now(),result),"contact recovered");
        Thread.Sleep(WristTriad.HoldMilliseconds+20);
        Check(!solver.Solve(Watch,Grip,link.Snapshot,link.Read(),Now(),result),"silent UDP stream times out");
    }

    static string Benchmark(string label,int mode)
    {
        using var link=new Link();
        var solver=new WristTriad();
        var result=new float[12];
        var targets=new[]{PoseAt(-1,mode==2),PoseAt(1,mode==2)};
        var packets=new[]{Frames(targets[0],mode),Frames(targets[1],mode)};
        var durations=new double[Count];
        link.Rx.Seed(targets[1]);
        for(int i=0;i<Warmup+Count;i++)
        {
            // Paced measurements, one outstanding trial at a time. No
            // construction or allocation of OSC packets in the timed interval.
            Thread.Sleep(10);
            var batch=packets[i&1];
            var target=targets[i&1];
            long start=Now();
            foreach(var packet in batch)link.Send(packet);
            long at;
            while((at=link.Read())<start || !Same(link.Snapshot,target))
            {
                if(Ms(Now()-start)>1200)throw new Exception("UDP latency test timed out");
                Thread.SpinWait(32);
                if(Ms(Now()-start)>1)Thread.Yield();
            }
            bool ok=solver.Solve(Watch,Grip,link.Snapshot,at,Now(),result);
            long end=Now();
            Check(ok && solver.LastGoodAt==at && Pose.IsRigid(result),"solve must accept this exact receipt");
            if(i>=Warmup)durations[i-Warmup]=Ms(end-start);
        }
        Array.Sort(durations);
        double median=(durations[Count/2-1]+durations[Count/2])*.5;
        double p95=durations[(int)Math.Ceiling(.95*Count)-1];
        return $"| {label} | {Count} | {median:F4} | {p95:F4} | {durations[Count-1]:F4} |";
    }

    public static void Main(string[] args)
    {
        CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("fr-FR");
        Protocol();
        string[] rows={
            Benchmark("Neuf axes dans un seul paquet OSC",0),
            Benchmark("Neuf datagrammes OSC successifs",1),
            Benchmark("Un axe modifié après initialisation",2)
        };
        var report=new StringBuilder();
        report.AppendLine("# MixMic · Prototype A · Latence UDP locale").AppendLine();
        report.AppendLine("Mesure sur ce PC en millisecondes, de juste avant le premier envoi UDP au retour du calcul de pose. Les coordonnées sont synthétiques. Le récepteur OSC et le solveur sont ceux de MixMic.").AppendLine();
        report.AppendLine("| Envoi sur 127.0.0.1 | Essais | Médiane (ms) | P95 (ms) | Max. (ms) |");
        report.AppendLine("|---|---:|---:|---:|---:|");
        foreach(var row in rows){report.AppendLine(row);Console.WriteLine(row);}
        report.AppendLine().AppendLine($"Chaque série utilise un port éphémère, {Warmup} essais d’échauffement exclus des statistiques et une pause demandée de 10 ms entre essais. Le chronomètre Stopwatch mesure le temps écoulé, ordonnancement des threads compris. Le P95 correspond au rang arrondi au supérieur.").AppendLine();
        report.AppendLine("Le banc attend activement le dernier axe attendu avant de lancer le calcul. En jeu, les axes séparés ne portent pas de numéro de trame commun. Une lecture intermédiaire peut donc mélanger deux poses.").AppendLine();
        report.AppendLine("Ces chiffres excluent la mesure des contacts dans VRChat, la préparation des messages, la cadence du rendu et l’affichage du casque. Ils ne mesurent pas la latence du geste au pixel.").AppendLine();
        report.AppendLine("Pour reproduire la mesure depuis le dépôt, exécuter `./tools/test-wrist-contacts.ps1`.");
        File.WriteAllText(args[0],report.ToString(),new UTF8Encoding(false));
        Console.WriteLine($"OSC loopback: {checks} checks passed.");
    }
}
