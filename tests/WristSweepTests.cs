using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace MixMic;

// Offline reference model. Truth and the Unity observations use double precision.
// The only float conversion before the real solver is the simulated wire format.
internal static class WristSweepTests
{
    const double Rad=Math.PI/180, StepMs=1000.0/90;
    const int Frames=2700, Seed=3917;
    const double Aspect=(double)WristView.H/WristView.W;
    static double glass,worldWidth;
    static string marker;
    static readonly StringBuilder report=new();
    static readonly StringBuilder csv=new();
    static void Line(string text="")=>report.AppendLine(text);
    static void Require(bool ok,string msg){if(!ok)throw new Exception(msg);}
    static long Tick(double seconds)=>(long)Math.Round(seconds*Stopwatch.Frequency);

    readonly struct V
    {
        internal readonly double x,y,z;
        internal V(double x,double y,double z){this.x=x;this.y=y;this.z=z;}
        public static V operator +(V a,V b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static V operator -(V a,V b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static V operator *(V a,double k)=>new(a.x*k,a.y*k,a.z*k);
        internal double Norm=>Math.Sqrt(x*x+y*y+z*z);
        internal V Unit=>this*(1/Norm);
    }

    readonly struct Frame
    {
        internal readonly V x,y,z,o;
        internal Frame(V x,V y,V z,V o){this.x=x;this.y=y;this.z=z;this.o=o;}
        static V Column(float[] m,int i)=>new(m[i],m[i+4],m[i+8]);
        internal Frame(float[] m):this(Column(m,0),Column(m,1),Column(m,2),Column(m,3)){}
        internal V Turn(V v)=>x*v.x+y*v.y+z*v.z;
        internal Frame Compose(Frame f)=>new(Turn(f.x),Turn(f.y),Turn(f.z),o+Turn(f.o));
        internal Frame At(V origin)=>new(x,y,z,origin);
        internal static Frame Euler(double yaw,double pitch,double roll,V origin=default)
        {
            double a=Math.Cos(yaw),b=Math.Sin(yaw),c=Math.Cos(pitch),d=Math.Sin(pitch),
                e=Math.Cos(roll),f=Math.Sin(roll);
            return new(new V(a*e+b*d*f,c*f,-b*e+a*d*f),new V(-a*f+b*d*e,c*e,b*f+a*d*e),
                new V(b*c,-d,a*c),origin);
        }
        internal void Grip(int side,float[] grip)
        {
            // Invert the nominal handgrip convention independently of WristAuto.
            void Set(int i,V v){grip[i]=(float)v.x;grip[i+4]=(float)v.y;grip[i+8]=(float)v.z;}
            Set(0,z*side);Set(1,y*(-1));Set(2,x*side);
            Set(3,o-x*(side*.049)-z*.012);
        }
        internal void Sample(float[] points,Random rng=null,double noiseMm=0)
        {
            // The hand and screen bases are reflected across Z from OpenVR to Unity.
            double k=glass/worldWidth;
            double Noise()=>noiseMm==0?0:(rng.NextDouble()*2-1)*noiseMm*.001;
            void Write(int i,V p)
            {
                points[i]=(float)(k*p.x+Noise());points[i+1]=(float)(k*p.y+Noise());
                points[i+2]=(float)(-k*p.z+Noise());
            }
            Write(0,o);Write(3,o+x*worldWidth);Write(6,o+y*worldWidth);
        }
    }

    static WristProfile Profile(int side)
    {
        var p=WristProfile.Parse(marker,1);
        Require(p!=null,"Invalid Auto v4 profile");
        if(p.Hand!=(side<0?1:2))
        {
            p.Hand=3-p.Hand;
            foreach(int i in new[]{1,2,3,4,8})p.Offset[i]*=-1;
        }
        return p;
    }

    sealed class Metric
    {
        readonly List<double> samples=new();
        bool sorted;
        internal int Count=>samples.Count;
        internal void Add(double value)
        {
            Require(!double.IsNaN(value) && !double.IsInfinity(value),"Nonfinite metric");
            sorted=false;samples.Add(value);
        }
        internal double At(double fraction)
        {
            if(!sorted){samples.Sort();sorted=true;}
            return samples[(int)Math.Ceiling(samples.Count*fraction)-1];
        }
        internal string Summary(string format="F3")=>Count==0?"—":
            At(.5).ToString(format)+" / "+At(.95).ToString(format)+" / "+At(1).ToString(format);
    }

    sealed class Stats
    {
        internal readonly Metric Centre=new(),Angle=new(),Pixels=new(),Age=new();
        internal int Missing,Within;
        internal int Count=>Pixels.Count+Missing;
        // Distances at four corners bound the displacement everywhere on a rigid rectangle.
        internal void Add(Frame truth,float[] solved,double estimateWidth,double ageMs)
        {
            var actual=new Frame(solved);
            V centre=actual.o-truth.o;
            V dx=actual.x*(estimateWidth*.5)-truth.x*(worldWidth*.5);
            V dy=actual.y*(estimateWidth*.5*Aspect)-truth.y*(worldWidth*.5*Aspect);
            double worst=Math.Max(Math.Max((centre+dx+dy).Norm,(centre+dx-dy).Norm),
                Math.Max((centre-dx+dy).Norm,(centre-dx-dy).Norm));
            double pixels=worst*WristView.W/worldWidth;
            // Frobenius difference between rotations, stable close to zero.
            double u=(actual.x.Unit-truth.x.Unit).Norm,v=(actual.y.Unit-truth.y.Unit).Norm,
                w=(actual.z.Unit-truth.z.Unit).Norm;
            Centre.Add(centre.Norm*1000);
            Angle.Add(2*Math.Asin(Math.Min(1,Math.Sqrt((u*u+v*v+w*w)/8)))/Rad);
            Pixels.Add(pixels);Age.Add(ageMs);
            if(pixels<=1)Within++;
        }
        internal string Row(string label)=>$"| {label} | {Centre.Summary()} | {Angle.Summary()} | {Pixels.Summary()} | {100.0*Within/Count:F2} % | {Missing} |";
        internal void Export(string label,int side,string bin)
        {
            csv.Append($"{label};{(side<0?"G":"D")};{bin};{Count};{Missing};{Within}");
            foreach(var m in new[]{Centre,Angle,Pixels,Age})
                foreach(double p in new[]{.5,.95,1.0})csv.Append(";"+(m.Count==0?"":m.At(p).ToString("F6")));
            csv.AppendLine();
        }
    }

    static readonly double[] edges={0,15,30,45,60,75,89,91,105,120,135,150,165,180};
    static Stats[] Bins()=>Array.ConvertAll(edges,_=>new Stats());
    static int Bin(Frame frame)
    {
        double theta=Math.Acos(Math.Min(1,Math.Max(-1,frame.z.z)))/Rad;
        int i=0;
        while(i<edges.Length-2 && theta>=edges[i+1]-1e-9)i++;
        return i;
    }
    static string Range(int i)=>$"{edges[i]}–{edges[i+1]}°";
    static void ExportBins(string label,int side,Stats[] bins)
    {
        for(int i=0;i<edges.Length-1;i++)
            if(bins[i].Count>0)bins[i].Export(label,side,Range(i));
    }

    static void Sweep()
    {
        var points=new float[9];var output=new float[12];
        var all=new Stats();
        var grouped=Bins();
        foreach(int side in new[]{-1,1})
        {
            var bins=Bins();
            var p=Profile(side);
            Frame offset=new(p.Offset);
            for(int y=0;y<360;y+=5)
            for(int x=-90;x<=90;x+=5)
            for(int z=0;z<360;z+=5)
            {
                var pose=Frame.Euler(y*Rad,x*Rad,z*Rad).Compose(offset);
                pose.Sample(points);
                Require(WristTriad.TrySolve(points,p.Width,output),"Rejected ideal contact triangle");
                int i=Bin(pose);
                bins[i].Add(pose,output,p.Width,0);grouped[i].Add(pose,output,p.Width,0);
                all.Add(pose,output,p.Width,0);
            }
            ExportBins("Géométrie",side,bins);
        }
        Require(all.Count==383616,"Incomplete angular sweep");
        Line("## Inclinaisons sans bruit ni retard");
        Line();
        Line("Le balayage appelle TrySolve sur les deux mains. Le lacet et le roulis vont de 0 à 355°, le tangage de −90 à +90°, par pas de 5°. Les pôles répètent des orientations. Les lignes répartissent ces poses selon l’angle entre la normale du verre et l’axe +Z. La tranche 89–91° couvre la vue rasante.");
        Line();
        Line("| Inclinaison | Poses | Centre max (mm) | Angle max (°) | Pire coin max (px) |");
        Line("|---|---:|---:|---:|---:|");
        for(int i=0;i<edges.Length-1;i++)
        {
            var b=grouped[i];
            Require(b.Count>0,"Empty angular bin");
            Line($"| {Range(i)} | {b.Count} | {b.Centre.At(1):F6} | {b.Angle.At(1):F6} | {b.Pixels.At(1):F5} |");
        }
        Line($"| **Toutes** | **{all.Count}** | {all.Centre.At(1):F6} | {all.Angle.At(1):F6} | **{all.Pixels.At(1):F5}** |");
        Line();
        Console.WriteLine($"Ideal geometry {all.Count} poses, maximum corner {all.Pixels.At(1):F5} px.");
    }

    // Independent hand trajectory and forearm motion relative to that hand.
    // All acquisition and presentation timestamps below are synthetic.
    static Frame Hand(double t,int side)=>Frame.Euler(side*Math.PI*t/5,Math.PI*.5*Math.Sin(Math.PI*t/5),
        side*.95*t,new V(.12*side+.07*Math.Sin(t),1.3+.06*Math.Cos(1.7*t),-.44+.1*Math.Sin(1.2*t)));
    static Frame Forearm(double t,int side,double speed,Frame offset)
    {
        double a=t*speed*2*Math.PI;
        return Frame.Euler(side*30*Rad*Math.Sin(a),12*Rad*Math.Sin(1.5*a),
            side*20*Rad*Math.Sin(.5*a)).Compose(offset);
    }

    sealed class Sample
    {
        internal double Captured,Oldest,Arrival;
        internal readonly float[] Points=new float[9];
    }
    static void Simulate(string label,double delay=0,double speed=.4,double jitter=0,double noise=0,
        double loss=0,bool burst=false,bool bias=false,bool mixed=false,bool phased=false,bool collapse=false,double lead=0)
    {
        var stats=new Stats();
        int outOfOrder=0,lost=0,rejected=0;
        foreach(int side in new[]{-1,1})
        {
            var profile=Profile(side);
            Frame offset=new(profile.Offset);
            var arrival=new Random(Seed+side);
            var errors=new Random(Seed+100+side);
            var packets=new List<Sample>();
            // Pre-roll ensures that even the slowest pipeline has warmed up.
            for(int i=-45;i<Frames;i++)
            {
                double t=i/90.0-(phased?delay*.001:0);
                bool drop=arrival.NextDouble()<loss || (burst && i>=0 && i%450>=270 && i%450<285);
                double ms=Math.Max(0,delay+(2*arrival.NextDouble()-1)*jitter);
                if(drop){if(i>=0)lost++;continue;}
                var sample=new Sample{Captured=t,Oldest=t,Arrival=t+ms*.001};
                Forearm(t,side,speed,offset).Sample(sample.Points,errors,noise);
                if(mixed && i%3==0)
                {
                    // A late C, e.g. if the OSC receiver assembles a partial update.
                    var older=new float[9];
                    sample.Oldest=t-1.0/90;
                    Forearm(sample.Oldest,side,speed,offset).Sample(older);
                    Array.Copy(older,6,sample.Points,6,3);
                }
                if(collapse && i%3==0)Array.Copy(sample.Points,0,sample.Points,6,3);
                packets.Add(sample);
            }
            packets.Sort((a,b)=>a.Arrival.CompareTo(b.Arrival));
            int j=0;
            var triad=new WristTriad{LeadMs=lead};
            var output=new float[12];var grip=new float[12];
            var bins=Bins();
            Frame error=bias ? Frame.Euler(side*3*Rad,0,0,new V(side*.005,0,0)) : Frame.Euler(0,0,0);
            Sample latest=null;
            double acceptedCapture=double.NaN;
            for(int i=-30;i<Frames;i++)
            {
                double now=i/90.0;
                while(j<packets.Count && packets[j].Arrival<=now+1e-10)
                {
                    if(i>=0 && latest!=null && packets[j].Captured<latest.Captured)outOfOrder++;
                    latest=packets[j++];
                }
                Frame hand=Hand(now,side);
                var target=hand.Compose(Forearm(now,side,speed,offset));
                hand.Compose(error).Grip(side,grip);
                long received=latest==null?-1:Tick(1+latest.Arrival);
                long prior=triad.LastGoodAt;
                bool valid=triad.Solve(profile,grip,latest?.Points,received,Tick(1+now),output);
                if(triad.LastGoodAt>prior)acceptedCapture=latest.Oldest;
                else if(received>prior && i>=0)rejected++;
                if(i<0)continue;
                Stats bin=bins[Bin(target)];
                if(!valid){stats.Missing++;bin.Missing++;continue;}
                double age=(now-acceptedCapture)*1000;
                stats.Add(target,output,profile.Width,age);bin.Add(target,output,profile.Width,age);
            }
            ExportBins(label,side,bins);
            for(int i=0;i<edges.Length-1;i++)
                Require(bins[i].Count>0,"Incomplete angular range in "+label);
        }
        Require(stats.Count==2*Frames && stats.Pixels.Count>0,"Incomplete trajectory "+label);
        if(delay==0 && !bias && noise==0 && !mixed && !burst && !collapse && loss==0 && Math.Abs(worldWidth-Profile(-1).Width)<1e-9)
            Require(stats.Pixels.At(1)<.01 && stats.Missing==0,"Nominal end-to-end reconstruction");
        if(burst)Require(stats.Missing>0,"Expected loss of tracking after contact outage");
        if(collapse)Require(rejected==2*Frames/3,"Expected rejection of every collapsed sample");
        Line(stats.Row(label));
        delays.AppendLine($"| {label} | {delay:F2} ± {jitter:F1} | {stats.Age.Summary("F2")} | {lost} | {outOfOrder} | {rejected} |");
        Console.WriteLine($"{label}: p95 {stats.Pixels.At(.95):F3} px, {100.0*stats.Within/stats.Count:F1}% <=1 px, p95 age {stats.Age.At(.95):F1} ms");
    }
    static readonly StringBuilder delays=new();

    static void Benchmark()
    {
        var triad=new WristTriad();
        var profile=Profile(-1);
        var points=new float[9];var output=new float[12];var grip=new float[12];
        Hand(1,-1).Grip(-1,grip);
        new Frame(profile.Offset).Sample(points);
        var times=new Metric();
        for(int i=1;i<=32000;i++)
        {
            long now=Tick(i/90.0),start=Stopwatch.GetTimestamp();
            bool ok=triad.Solve(profile,grip,points,now,now,output);
            long end=Stopwatch.GetTimestamp();
            Require(ok,"CPU benchmark lost tracking");
            if(i>2000)times.Add(1e6*(end-start)/Stopwatch.Frequency);
        }
        Line("## Durée de calcul mesurée sur ce PC");
        Line();
        Line($"Un appel à WristTriad.Solve avec un nouvel horodatage et les mêmes neuf nombres prend **{times.Summary()} µs** (médiane / P95 / maximum). Mesure Stopwatch sur 30 000 appels après 2 000 appels de chauffe, résolution {1e6/Stopwatch.Frequency:F3} µs. Les interruptions du système peuvent gonfler le maximum.");
        Line();
        Line("Cette durée exclut les contacts calculés par VRChat, la file OSC, les fils de rendu et le casque. La latence réelle de bout en bout reste à mesurer en VR.");
    }

    static void Main(string[] args)
    {
        CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("fr-FR");
        marker=args[1];
        Require(marker.StartsWith("MMW4_",StringComparison.Ordinal),"Expected a v4 marker");
        WristProfile p=Profile(-1);
        double mm=double.Parse(args[2],CultureInfo.InvariantCulture);
        double recorded=Convert.ToInt32(marker.Substring(35,4),16)/100.0;
        if(mm==0)mm=recorded;
        Require(mm>=20 && mm<=220,"Glass width out of bounds");
        glass=mm*.001;
        worldWidth=p.Width*mm/recorded;
        Line("# Prototype A · Calage de la montre par trois points");
        Line();
        Line("Ce banc de test hors casque appelle le solveur de production avec trois contacts synthétiques. Le résultat ne mesure ni les os de l’avatar en jeu, ni les délais réels de son client VRChat.");
        Line();
        Line($"Verre du modèle de {mm:F3} mm, profil v4 de {recorded:F2} mm, largeur de référence en espace SteamVR de {1000*worldWidth:F3} mm. Un pixel logique du cadran {WristView.W} × {WristView.H} vaut {1000*worldWidth/WristView.W:F4} mm à cette échelle. Le côté opposé est une réflexion du profil.");
        Line();
        Line("Le calcul mesure le déplacement 3D du centre, l’angle entre les rotations et le déplacement du coin le plus éloigné sur le rectangle théorique. Les pixels expriment une distance 3D divisée par le pas du cadran, indépendante des optiques. Ce ne sont pas des pixels projetés sur le casque. Les positions avec le dos du boîtier visible testent uniquement la géométrie.");
        Line();
        csv.AppendLine("scenario;main;inclinaison;poses;indisponibles;sous_1_px;mm_med;mm_p95;mm_max;deg_med;deg_p95;deg_max;px_med;px_p95;px_max;age_ms_med;age_ms_p95;age_ms_max");
        Sweep();
        Line("## Mouvements et perturbations simulées");
        Line();
        Line($"Chaque ligne regroupe {Frames*2} images sur deux mains à 90 Hz, soit 30 s par main. Les triplets donnent la **médiane / P95 / maximum** parmi les poses disponibles. Le pourcentage indique la part de toutes les images, absences incluses, dont chacun des quatre coins reste à un pixel ou moins.");
        Line();
        Line("| Scénario | Centre (mm) | Angle (°) | Pire coin (px) | ≤ 1 px | Absences |");
        Line("|---|---|---|---|---:|---:|");
        Simulate("Sans perturbation");
        Simulate("Main rigide · 2 images",2*StepMs,speed:0);
        Simulate("Flexion · 0,5 ms",.5,phased:true);
        Simulate("Flexion · 1 ms",1,phased:true);
        Simulate("Flexion · 2 ms",2,phased:true);
        Simulate("Flexion · 1 image",StepMs);
        Simulate("Flexion · 2 images",2*StepMs);
        Simulate("Flexion · 4 images",4*StepMs);
        Simulate("Rapide · 2 images",2*StepMs,speed:1.2);
        Simulate("Bruit ±0,05 mm",noise:.05);
        Simulate("Bruit ±0,25 mm",noise:.25);
        Simulate("Biais de main 5 mm et 3°",bias:true);
        Simulate("C retardé seul",mixed:true);
        Simulate("C confondu avec A",collapse:true);
        Simulate("Gigue et pertes",18,jitter:9,noise:.05,loss:.05);
        Simulate("Coupures de 15 images",18,jitter:9,noise:.05,loss:.05,burst:true);
        Simulate("Flexion · 1 image · anticipation 11,11 ms",StepMs,lead:StepMs);
        Simulate("Flexion · 2 images · anticipation 22,22 ms",2*StepMs,lead:2*StepMs);
        Simulate("Rapide · 2 images · anticipation 22,22 ms",2*StepMs,speed:1.2,lead:2*StepMs);
        Simulate("Gigue et pertes · anticipation 18 ms",18,jitter:9,noise:.05,loss:.05,lead:18);
        Simulate("Flexion · 1 image · anticipation trop forte 22,22 ms",StepMs,lead:2*StepMs);
        Line();
        Line("L’anticipation extrapole les deux dernières poses valides dans le repère de la main. Les lignes compensées supposent un délai connu, sauf le dernier essai volontairement mal réglé. L’option reste désactivée par défaut. Elle se teste avec `--pose-lead-ms=11.11` au lancement du prototype, entre 0 et 25 ms.");
        Line();
        Line("La main tourne sur les trois axes, avec des retournements. L’avant-bras bouge dans le repère de la main selon trois sinusoïdes d’amplitude 30°, 12° et 20°, à 0,4, 0,6 et 0,2 Hz. La variante rapide triple ces fréquences. La variante rigide conserve une pose relative constante. Hors scénario de biais, la prise simulée correspond exactement au modèle de la manette.");
        Line();
        Line("## Retards injectés et âge des données");
        Line();
        Line("| Scénario | Délai injecté ± gigue (ms) | Âge depuis capture (ms) | Pertes | Hors ordre | Refus¹ |");
        Line("|---|---:|---|---:|---:|---:|");
        Line(delays.ToString());
        Line($"Les capteurs émettent une nouvelle mesure complète par image à 90 Hz. Pour les cas à 0,5, 1 et 2 ms, la capture précède le rendu du délai exact injecté. Pour les autres, la capture a lieu au même instant que le rendu, avant transport. La simulation retient la dernière arrivée à chaque rendu, sans horodatage de capture côté solveur. L’âge se mesure depuis la plus ancienne coordonnée utilisée. Il inclut l’attente du rendu et la réutilisation d’une pose relative. Au-delà de {WristTriad.HoldMilliseconds} ms sans mesure valide reçue, le test relève une absence. Une pose de repli éventuelle de l’application est exclue.");
        Line();
        Line($"Le bruit est uniforme et indépendant par coordonnée dans le repère de l’avatar. La gigue est uniforme, les pertes aléatoires de 5 % concernent des mesures complètes. Les coupures ajoutent 15 images perdues toutes les 5 s. Dans le cas C retardé, un échantillon sur trois mélange C de l’image précédente avec A et B courants. Dans le cas C confondu avec A, un échantillon sur trois est dégénéré et doit être refusé. Graines {Seed} ± 1 et {Seed+100} ± 1.");
        Line();
        Line("¹ Nombre d’images où une mesure plus récente que la dernière acceptée est refusée. Les mesures dont la livraison tombe après la fin du test ne sont pas comptées comme perdues.");
        Line();
        Benchmark();
        Line();
        Line("## Reproduction");
        Line();
        Line($"` .\\tools\\test-wrist-sweep.ps1 -Profile {marker} -GlassMm {mm.ToString("R",CultureInfo.InvariantCulture)} `");
        Line();
        Line("Le fichier precision.csv détaille les erreurs par main, scénario et tranche d’inclinaison. Les cellules vides indiquent une absence de mesure exploitable.");
        File.WriteAllText(Path.Combine(args[0],"precision.md"),report.ToString(),new UTF8Encoding(true));
        File.WriteAllText(Path.Combine(args[0],"precision.csv"),csv.ToString(),new UTF8Encoding(true));
    }
}
