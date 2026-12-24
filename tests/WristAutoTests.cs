using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using V = (double X, double Y, double Z);

namespace MixMic;

internal static class WristAutoTests
{
    const int Hz=90, Frames=8*Hz;
    const double Dt=1.0/Hz, Rad=Math.PI/180;
    static int checks;
    static void Check(bool ok,string name)
    {
        checks++;
        if(!ok)throw new Exception(name);
    }

    // Independent forward-kinematics reference. No elbow guess is read from WristAuto.
    static V Add(V a,V b)=>(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
    static V Scale(V a,double s)=>(a.X*s,a.Y*s,a.Z*s);
    static V Sub(V a,V b)=>Add(a,Scale(b,-1));
    static double Dot(V a,V b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    static double Length(V a)=>Math.Sqrt(Dot(a,a));
    static V Unit(V a)=>Scale(a,1/Length(a));
    static V Cross(V a,V b)=>(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    static V Column(float[] m,int i)=>(m[i],m[i+4],m[i+8]);
    static V Turn(V v,V axis,double degrees)
    {
        double c=Math.Cos(degrees*Rad),s=Math.Sin(degrees*Rad);
        return Add(Add(Scale(v,c),Scale(Cross(axis,v),s)),Scale(axis,Dot(axis,v)*(1-c)));
    }
    static float[] Frame(V origin,V x,V dorsal)
    {
        x=Unit(x);
        var y=Unit(Cross(dorsal,x));
        var z=Cross(x,y);
        return new[]{(float)x.X,(float)y.X,(float)z.X,(float)origin.X,
                     (float)x.Y,(float)y.Y,(float)z.Y,(float)origin.Y,
                     (float)x.Z,(float)y.Z,(float)z.Z,(float)origin.Z};
    }
    static double Angle(float[] a,float[] b)
    {
        double trace=0;
        for(int i=0;i<3;i++)trace+=Dot(Unit(Column(a,i)),Unit(Column(b,i)));
        return Math.Acos(Math.Min(1,Math.Max(-1,(trace-1)*.5)))/Rad;
    }
    static double Mm(float[] a,float[] b)=>1000*Length(Sub(Column(a,3),Column(b,3)));

    static WristProfile Profile(int hand)=>new WristProfile {
        Hand=hand, Upper=.30f, Lower=.26f, Shoulder=.18f, Eye=1.65f, Width=.068f,
        Offset=Pose.RotX(0,hand==1?-.05f:.05f,0,.035f)
    };
    // Generate a tracked grip from the synthetic wrist with the nominal
    // controller convention. Only the biased-grip scenario perturbs this pivot.
    static float[] Grip(int hand,float[] wrist)
    {
        int side=hand==1?-1:1;
        var x=Scale(Column(wrist,2),side);
        var z=Scale(Column(wrist,0),side);
        var origin=Sub(Column(wrist,3),Add(Scale(z,.049),Scale(Column(wrist,2),.012)));
        return Frame(origin,x,z);
    }

    static string Marker(int hand,int x=0,int w=32767,int width=68,int eye=1650)
    {
        var raw=new[]{hand==1?-50:50,0,-35,x,0,0,w,width,300,260,180,eye};
        return (hand==1?"MMW2_L_":"MMW2_R_")+string.Concat(raw.Select(n=>((short)n).ToString("X4")));
    }
    sealed class Sample
    {
        public float[] Head,Wrist,Target,Rigid;
        public V Shoulder,Elbow,Joint;
    }

    // Mirrored left/right arms. Head motion is independent of elbow motion.
    static Sample Motion(int hand,double second,int scenario)
    {
        int side=hand==1?-1:1;
        double t=second*Math.PI*(scenario==5?1.5:.5);
        var eye=(X:0d,Y:1.65,Z:0d);
        bool mismatch=scenario==4;
        V shoulder=Add(eye,(side*(mismatch?.20:.18),-.20,.065));
        V upper=Unit((side*(.35+.10*Math.Sin(t)), -.59+.22*Math.Cos(t),-.72+.14*Math.Sin(2*t)));
        V elbow=Add(shoulder,Scale(upper,mismatch?.33:.30));
        V arm=Unit((-side*(.81+.13*Math.Sin(t)),.46+.33*Math.Sin(t+.5),-.40+.24*Math.Cos(t)));
        V joint=Add(elbow,Scale(arm,mismatch?.234:.26));
        V x=Scale(arm,-side);
        V z=Turn(Unit(Sub(eye,joint)),x,12*Math.Sin(t+.2));
        var trueFrame=Frame(joint,x,z);
        var target=Pose.Mul(trueFrame,Profile(hand).Offset);
        var head=Frame(eye,Turn((1,0,0),(0,1,0),side*8*Math.Sin(t-.2)),(0,.60,.8));
        double bend=scenario==0?0:scenario==2?44:18;
        double drift=scenario==0?0:scenario==2?13:8;
        V dorsal=Column(trueFrame,2), y=Column(trueFrame,1);
        double flex=side*bend*Math.Sin(t-.4);
        V finger=Turn(x,y,flex);
        V back=Turn(dorsal,y,flex);
        finger=Turn(finger,back,side*drift*Math.Cos(t*2+.7));
        V measured=joint;
        if(scenario==3)
        {
            // Fixed translation in the hand frame and an unknown grip rotation.
            measured=Add(joint,Scale(finger,-side*.012));
            back=Turn(back,finger,side*7);
        }
        var wrist=Frame(measured,finger,back);
        return new Sample { Head=head, Wrist=wrist, Target=target, Rigid=Pose.Mul(wrist,Profile(hand).Offset),
            Shoulder=shoulder,Elbow=elbow,Joint=joint };
    }

    sealed class Series
    {
        public readonly List<double> Distance=new(), Rotation=new();
        public void Add(float[] estimate,float[] target)
        {
            Check(Pose.IsRigid(estimate),"Non-rigid estimator output");
            Distance.Add(Mm(estimate,target)); Rotation.Add(Angle(estimate,target));
        }
        static double P(List<double> series,double percentile)
        {
            var sorted=series.OrderBy(v=>v).ToArray();
            return sorted[(int)Math.Ceiling(sorted.Length*percentile)-1];
        }
        public string Row(string label)=>$"| {label} | {P(Distance,.50):F2} | {P(Distance,.95):F2} | {Distance.Max():F2} | {P(Rotation,.50):F2} | {P(Rotation,.95):F2} | {Rotation.Max():F2} |";
    }

    static void Checks()
    {
        var a=Pose.RotX(0,0,0,0);
        var b=Pose.RotX(90,.003f,.004f,0);
        Check(Math.Abs(Mm(a,b)-5)<.001 && Math.Abs(Angle(a,b)-90)<.001,"Distance/angle sanity check");
        foreach(var invalid in new[]{null,"",Marker(1)+"0",Marker(2).Replace("R_","Z_"),Marker(1).Substring(0,54)+"g",
                Marker(1,w:0),Marker(1,x:32767),Marker(1,width:19),Marker(1,width:221),Marker(2,eye:5001)})
            Check(WristProfile.Parse(invalid,1)==null,"Invalid profile accepted "+invalid);
        foreach(var scale in new[]{0,float.NaN,float.PositiveInfinity,26})
            Check(WristProfile.Parse(Marker(1),scale)==null,"Invalid scale accepted");
        var rotated=WristProfile.Parse(Marker(1,x:23170,w:23170),1);
        Check(rotated!=null && Angle(rotated.Offset,Pose.RotX(-90,0,0,0))<.01,"Unity quaternion handedness");
        foreach(int hand in new[]{1,2})
        {
            var solver=new WristAuto();
            var profile=Profile(hand);
            foreach(var scale in new[]{1f,-1.65f})
            {
                var parsed=WristProfile.Parse(Marker(hand),scale);
                Check(parsed!=null && parsed.Hand==hand && Math.Abs(parsed.Width-.068)<.00001
                    && Math.Abs(parsed.Upper-.30)<.00001 && Math.Abs(parsed.Lower-.26)<.00001
                    && Math.Abs(parsed.Shoulder-.18)<.00001 && Math.Abs(parsed.Eye-1.65)<.00001
                    && Mm(parsed.Offset,profile.Offset)<.001 && Angle(parsed.Offset,profile.Offset)<.01,"Baked profile");
            }
            var p=Motion(hand,0,0);
            var dst=new float[12];
            Check(!solver.Solve(profile,p.Head,null,Dt,dst),"Missing controller");
            Check(!solver.SolveWrist(profile,p.Head,null,Dt,dst),"Missing wrist");
            Check(!solver.SolveWrist(profile,null,p.Wrist,Dt,dst),"Missing head");
            Check(!solver.SolveWrist(profile,p.Head,new float[12],Dt,dst),"Non-rigid wrist");
            Check(solver.SolveWrist(profile,p.Head,p.Wrist,Dt,dst) && Pose.IsRigid(dst),"Recovery");
            Check(Mm(p.Rigid,p.Target)<.001 && Angle(p.Rigid,p.Target)<.01,"Unbent rigid control");
            for(int i=0;i<Hz;i++)
                Check(solver.SolveWrist(profile,p.Head,p.Wrist,Dt,dst),"Steady sample");
            var settled=(float[])dst.Clone();
            for(int i=0;i<Hz;i++)
                Check(solver.SolveWrist(profile,p.Head,p.Wrist,Dt,dst),"Steady repeat");
            Check(Mm(settled,dst)<.1 && Angle(settled,dst)<.1,"Static drift after settling");
        }
    }

    static string Limits()
    {
        // Rotate the elbow around the shoulder-to-wrist axis. Both arm lengths and
        // all observed headset/hand values stay unchanged. Elbow swivel is hidden.
        var s=Motion(1,0,0);
        V axis=Unit(Sub(s.Joint,s.Shoulder));
        V elbow=Add(s.Shoulder,Turn(Sub(s.Elbow,s.Shoulder),axis,22));
        Check(Math.Abs(Length(Sub(s.Shoulder,elbow))-.30)<.00001,"Shoulder length");
        Check(Math.Abs(Length(Sub(s.Joint,elbow))-.26)<.00001,"Forearm length");
        var alternative=Pose.Mul(Frame(s.Joint,Sub(s.Joint,elbow),Column(s.Wrist,2)),Profile(1).Offset);
        return $"Deux positions du coude à 22° l’une de l’autre autour de l’axe épaule-poignet donnent ici les mêmes signaux de tête et de main et conservent les deux longueurs du bras. Les centres des cadrans réels divergent pourtant de {Mm(s.Target,alternative):F2} mm et leurs orientations de {Angle(s.Target,alternative):F2}°. Sans autre observation, on ne peut pas garantir une superposition parfaite.";
    }

    static int Main(string[] args)
    {
        CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("fr-FR");
        Checks();
        var trim=new WristTrim();
        var adjusted=new float[12];
        var correction=WristPlacement.Neutral;
        foreach(int side in new[]{-1,1})
        {
            correction.X=.037f*side;correction.Y=-.009f;correction.Z=.014f;
            correction.Roll=17*side;correction.Pitch=-24;correction.Yaw=15;
            float[] expected=Pose.Placement(correction);
            for(int i=0;i<360;i++)
            {
                var dial=Pose.Placement(new WristPlacement{X=.12f*side,Y=.08f,Z=-.19f,
                    Pitch=i-180,Roll=side*(i/2f),Yaw=(i*3)%360-180});
                trim.Apply(dial,correction,adjusted);
                var local=Pose.Mul(Pose.Inverse(dial),adjusted);
                Check(Mm(local,expected)<.001 && Angle(local,expected)<.001,"trim follows dial through rotation");
            }
        }
        var reset=new float[12];
        trim.Apply(adjusted,WristPlacement.Neutral,reset);
        Check(Mm(reset,adjusted)<.001 && Angle(reset,adjusted)<.001,"trim resets to unmodified dial");
        var report=new StringBuilder();
        report.AppendLine("# MixMic Auto · Précision estimée de la montre sur l’avant-bras").AppendLine();
        report.AppendLine("Simulation synthétique hors casque. Le test appelle le solveur de production WristAuto.Solve avec une poignée synthétique et compare à chaque étape sa sortie à celle de SolveWrist fourni directement en pose de main. Les trajectoires sont calculées indépendamment en faisant pivoter le bras et l’avant-bras, puis la main. Aucun mouvement humain n’a été enregistré.").AppendLine();
        report.AppendLine("## Écart entre l’écran estimé et le cadran de référence").AppendLine();
        report.AppendLine("Le centre est mesuré en millimètres et l’orientation en degrés dans l’espace SteamVR. P95 est la valeur sous laquelle se trouvent au moins 95 % des observations de chaque colonne. La référence rigide suit la main avec le même décalage.").AppendLine();
        report.AppendLine("| Scénario | Médiane mm | P95 mm | Max mm | Médiane ° | P95 ° | Max ° |");
        report.AppendLine("|---|---:|---:|---:|---:|---:|---:|");
        string[] names={"Main dans l’axe de l’avant-bras","Flexion modérée","Flexion forte","Prise décalée","Morphologie décalée","Geste rapide"};
        for(int scenario=0;scenario<names.Length;scenario++)
        {
            var auto=new Series();var rigid=new Series();
            foreach(int hand in new[]{1,2})
            {
                var solver=new WristAuto();var reference=new WristAuto();var profile=WristProfile.Parse(Marker(hand),1);
                var estimate=new float[12];var expected=new float[12];
                for(int f=0;f<Frames;f++)
                {
                    var p=Motion(hand,f*Dt,scenario);
                    Check(Pose.IsRigid(p.Head) && Pose.IsRigid(p.Wrist) && Pose.IsRigid(p.Target),"Reference frame");
                    Check(solver.Solve(profile,p.Head,Grip(hand,p.Wrist),Dt,estimate),"Rejected grip "+f);
                    Check(reference.SolveWrist(profile,p.Head,p.Wrist,Dt,expected),"Rejected frame "+f);
                    Check(Mm(estimate,expected)<.01 && Angle(estimate,expected)<.01,"Grip frame conversion "+f);
                    auto.Add(estimate,p.Target);rigid.Add(p.Rigid,p.Target);
                }
            }
            report.AppendLine(auto.Row(names[scenario]+" · Auto"));
            report.AppendLine(rigid.Row(names[scenario]+" · rigide"));
            Console.WriteLine(auto.Row(names[scenario]));
        }
        report.AppendLine().AppendLine("## Méthode et limites").AppendLine();
        report.AppendLine($"- {names.Length*2*Frames:N0} poses, deux poignets en miroir à {Hz} Hz, 8 s par côté et par scénario, sans perte de trame. Les répétitions ne constituent pas des observations humaines indépendantes.");
        report.AppendLine("- Yeux à 1,65 m, épaules à 180 mm de l’axe médian, 200 mm sous les yeux et 65 mm en arrière. Bras supérieur de 300 mm, avant-bras de 260 mm. Le centre du cadran est à 50 mm du poignet vers le coude et 35 mm au-dessus du bras.");
        report.AppendLine("- Main dans l’axe puis flexions de ±18° et ±44° combinées à une déviation latérale de ±8° et ±13°. Les trois variantes suivantes reprennent la flexion modérée.");
        report.AppendLine("- Prise décalée de 12 mm et 7°. Morphologie décalée avec 20 mm de plus par demi-épaule, bras supérieur 10 % plus long et avant-bras 10 % plus court que le profil. Le geste rapide triple la cadence de 0,25 à 0,75 cycle par seconde.");
        report.AppendLine("- Le calcul exclut les différences entre le rig virtuel et l’IK de VRChat, le délai de rendu, le comportement réel du pilote de manette et les erreurs de suivi. L’essai de prise décalée illustre une incertitude sur le repère du poignet, sans mesurer le biais réel d’une Quest.").AppendLine();
        report.AppendLine(Limits()).AppendLine();
        report.AppendLine("Reproduction sous Windows depuis les sources avec `./tools/test-wrist-auto.ps1`.");
        File.WriteAllText(args[0],report.ToString(),new UTF8Encoding(false));
        Console.WriteLine($"Wrist auto: {checks} checks passed.");
        return 0;
    }
}
