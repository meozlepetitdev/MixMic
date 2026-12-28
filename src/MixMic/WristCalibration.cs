using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;

namespace MixMic;

// UI thread only. The UDP receiver supplies an atomic snapshot and a packet
// counter. Neither receipt time nor solve time is a VRChat render timestamp.
internal sealed class WristCalibration
{
    internal static string Folder=>Path.Combine(Settings.Dir,"Calibration");
    private double? requested;
    internal WristCalibration(double? commandLine=null){requested=commandLine;}
    private double? delay;
    private int? smooth;
    internal readonly WristHybrid Hybrid=new();
    internal bool Automatic=>Sync && Settings.HybridWatch;
    internal void Auto(bool enabled)
    {
        Settings.HybridWatch=enabled;Bypass=false;
        if(!enabled)Hybrid.Close();
    }
    internal bool Sync {get;private set;}
    internal void SyncMode(bool enabled)
    {
        if(Sync==enabled)return;
        Sync=enabled;Bypass=false;delay=null;smooth=null;
    }
    internal int Smoothing=>smooth??Settings.WristSmoothing;
    internal void Smooth(int level){smooth=Math.Max(0,Math.Min(3,level));Bypass=false;}
    internal double Limit=>Sync?40:25;
    internal double Lead=>Sync?(delay??Settings.WristDelay100/100.0):(requested??Settings.PoseLeadHundredths/100.0);
    internal double Effective=>Bypass?0:Automatic?Hybrid.Delay:Lead;
    internal bool Bypass,Open,Target;
    internal readonly WristMount Mount=new();
    internal int State {get;private set;}
    internal bool Available=>State!=0;
    internal bool Unsaved=>Sync?(Math.Round(Lead*100)!=Settings.WristDelay100 || Smoothing!=Settings.WristSmoothing):
        Math.Round(Effective*100)!=Settings.PoseLeadHundredths;
    internal void Restore()
    {
        if(Sync){delay=null;smooth=null;Bypass=false;}
        else Set(Settings.PoseLeadHundredths/100.0);
    }
    internal void Set(double value)
    {
        if(double.IsNaN(value)||double.IsInfinity(value))return;
        if(Sync)delay=Math.Round(Math.Max(0,Math.Min(Limit,value)),2);
        else requested=Math.Round(Math.Max(0,Math.Min(25,value)),2);
        Bypass=false;
    }
    internal void Save(Engine engine)
    {
        if(Sync)
        {
            Settings.WristDelay100=(int)Math.Round(Lead*100);
            Settings.WristSmoothing=Smoothing;
            Bypass=false;
        }
        else Settings.PoseLeadHundredths=(int)Math.Round(Effective*100);
        Settings.Save(engine);
    }
    internal void Show(bool open){Open=open;Target=false;Mount.Cancel();}
    internal string Status=>State switch {
        0=>L.T("Avatar Prototype A non détecté","Prototype A avatar not detected"),
        1=>L.T("Port UDP 9001 indisponible","UDP port 9001 unavailable"),
        _ when !Tracked=>L.T("Suivi de la main indisponible","Hand tracking unavailable"),
        _ when !Solved=>L.T("Placement estimé","Estimated placement"),
        _ when Held=>L.T("Dernière pose conservée","Holding last pose"),
        _ when Predicted=>L.T("3 points · anticipation active","3 points · predicting"),
        _=>L.T("3 points · pose directe","3 points · direct pose")
    };
    internal readonly float[] Points=new float[9];
    internal bool Tracked,Solved,Predicted,Held;
    internal double PacketsHz=-1,PosesHz=-1,SolveMs=-1,AgeMs=-1,ValidPercent=-1;
    private long window,initialPackets,accepted,previous=-1,goodAt=-1,lastObservation,observations,lastPacket;
    private double solveSum;
    private int solves;
    private static double Ms(long ticks)=>ticks*(1000.0/Stopwatch.Frequency);
    internal void ResetSource()
    {
        NoTracking();
        State=0;
        window=initialPackets=lastObservation=0;
    }
    internal void NoTracking()
    {
        Mount.Interrupt();
        Tracked=Solved=Predicted=Held=false;
        AgeMs=SolveMs=PacketsHz=PosesHz=ValidPercent=-1;
        observations=accepted=window=0;
        solveSum=solves=0;
        goodAt=previous=-1;
    }
    internal void Tick(int state,long now)
    {
        State=state;
        if(state==0 && Open)Show(false);
        if(Tracked && Ms(now-lastObservation)>250)NoTracking();
        AgeMs=goodAt<0?-1:Math.Max(0,Ms(now-goodAt));
        if(Recording && (state<2 || Ms(now-recordStart)>=60000))Stop();
    }
    internal void Observe(float[] points,long count,long stamp,long good,long start,long end,bool solved,bool predicted)
    {
        Tracked=true;
        lastObservation=end;
        goodAt=good;
        AgeMs=good<0?-1:Ms(end-good);
        Solved=solved;
        Held=solved && (stamp!=good || good==previous);
        Predicted=solved && predicted;
        bool fresh=solved && good!=previous;
        if(fresh){Array.Copy(points,Points,9);previous=good;}
        if(window==0){window=end;initialPackets=count;}
        else if(count!=lastPacket)
        {
            // Count each changed snapshot once, even if it came from nine datagrams.
            observations++;
            if(fresh)accepted++;
        }
        lastPacket=count;
        double elapsed=Ms(end-window),cost=Ms(end-start);
        solveSum+=cost;
        solves++;
        if(elapsed>=1000)
        {
            PacketsHz=1000*(count-initialPackets)/elapsed;
            PosesHz=1000*accepted/elapsed;
            SolveMs=solveSum/solves;
            ValidPercent=observations==0?-1:100.0*accepted/observations;
            observations=accepted=0;initialPackets=count;window=end;solveSum=solves=0;
        }
        if(!Recording)return;
        ref Sample row=ref rows[size++];
        row.Time=Ms(end-recordStart);row.Packets=count;row.Lead=Sync?-Effective:Effective;
        row.Age=AgeMs;row.Solve=cost;row.Fresh=fresh;row.Solved=solved;row.Predicted=Predicted;
        if(solved)Array.Copy(Points,0,positions,(size-1)*9,9);
        if(size==rows.Length || row.Time>=60000)Stop();
    }

    private struct Sample
    {
        internal double Time,Lead,Age,Solve;
        internal long Packets;
        internal bool Fresh,Solved,Predicted;
    }
    private Sample[] rows;
    private float[] positions;
    private int size;
    private long recordStart;
    private Task writer;
    internal bool Recording=>rows!=null;
    internal bool Busy=>writer!=null && !writer.IsCompleted;
    internal volatile string Export;
    internal int Seconds=>Recording?(int)Ms(Stopwatch.GetTimestamp()-recordStart)/1000:0;
    internal void ToggleRecord()
    {
        if(Recording){Stop();return;}
        if(State<2 || Busy)return;
        rows=new Sample[9000];
        positions=new float[rows.Length*9];
        Export=null;size=0;recordStart=Stopwatch.GetTimestamp();
    }
    private void Stop()
    {
        if(!Recording)return;
        var data=rows;var xyz=positions;int n=size;
        rows=null;positions=null;
        if(n==0){Export=L.T("Aucune mesure","No samples");return;}
        string folder=Folder;
        string file="MixMic-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff",CultureInfo.InvariantCulture)+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".csv";
        string failure=L.T("Échec de l’export CSV","CSV export failed");
        writer=Task.Run(()=>
        {
            try
            {
                Directory.CreateDirectory(folder);
                using(var output=new StreamWriter(new FileStream(Path.Combine(folder,file),FileMode.CreateNew,FileAccess.Write)))
                {
                    var inv=CultureInfo.InvariantCulture;
                    output.WriteLine("elapsed_ms,osc_packets_total,lead_ms,age_since_rx_ms,solver_ms,new_pose,using_contacts,predicted,ax,ay,az,bx,by,bz,cx,cy,cz");
                    for(int i=0;i<n;i++)
                    {
                        var r=data[i];
                        output.Write(string.Format(inv,"{0:F3},{1},{2:F2},{3},{4:F5},{5},{6},{7}",
                            r.Time,r.Packets,r.Lead,r.Age<0?"":r.Age.ToString("F3",inv),r.Solve,
                            r.Fresh?1:0,r.Solved?1:0,r.Predicted?1:0));
                        for(int j=0;j<9;j++)
                        {
                            output.Write(',');
                            if(r.Solved)output.Write(xyz[9*i+j].ToString("R",inv));
                        }
                        output.WriteLine();
                    }
                }
                Export=file;
            }
            catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException)
            {Export=failure;}
        });
    }
    internal void Flush(){Stop();writer?.Wait();}
}
