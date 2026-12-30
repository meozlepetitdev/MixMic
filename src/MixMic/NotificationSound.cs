using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Collections.Generic;

namespace MixMic;

internal static class NotificationSound
{
    internal const int Signal=15;
    internal static readonly string[] Keys={"notice","discord","boop","invite","call","low","charge","full","lost","back","world","network","unplug","join","leave","signal"};
    internal static readonly string[] Fr={"Notification","Message Discord","Boop VRChat","Invitation ou demande","Appel Discord","Batterie faible","En charge","Charge complète","Suivi perdu","Suivi rétabli","Nouveau monde","Déconnexion","Débranchement","Arrivée d’un ami","Départ d’un ami","Signal VR"};
    internal static readonly string[] En={"Notification","Discord message","VRChat boop","Invitation or request","Discord call","Low battery","Charging","Fully charged","Tracking lost","Tracking restored","New world","Disconnected","Unplugged","Friend joined","Friend left","Signal VR"};
    internal static string Name(int i)=>L.T(Fr[i],En[i]);
    internal static string Custom(int i)=>Path.Combine(Settings.Dir,"chimes",Keys[i]+".wav");
    internal static volatile string Status="";
    internal static string MixTarget=Engine.DefaultDevice, CableTarget=Engine.CableIn;
    internal static bool Allowed(string name)
    {
        if(string.IsNullOrWhiteSpace(name))return false;
        foreach(string part in new[]{MixTarget,CableTarget,"CABLE Input","Microphone","Virtual Cable","VoiceMeeter","MixMic","Virtual Audio","Stereo Mix","Mixage stéréo"})
            if(!string.IsNullOrWhiteSpace(part) && name.IndexOf(part,StringComparison.OrdinalIgnoreCase)>=0)return false;
        return true;
    }
    internal static List<(string Id,string Title)> Outputs()
    {
        var list=new List<(string,string)>{("",L.T("Sortie Windows","Windows output"))};
        foreach(var device in Wasapi.All(0))
        {
            try
            {
                string name=Wasapi.Name(device);
                if(!Allowed(name))continue;
                device.GetId(out string id);
                list.Add((id,name));
            }
            finally {Marshal.ReleaseComObject(device);}
        }
        return list;
    }

    // Only PCM16, mono or stereo, up to three seconds. Convert to WASAPI stereo float.
    static float[] Read(Stream file)
    {
        using var r=new BinaryReader(file);
        if(file.Length>640000 || r.ReadUInt32()!=0x46464952)throw new InvalidDataException();
        r.ReadUInt32();
        if(r.ReadUInt32()!=0x45564157)throw new InvalidDataException();
        int channels=0,rate=0;
        while(file.Position+8<=file.Length)
        {
            uint tag=r.ReadUInt32();
            int bytes=r.ReadInt32();
            if(bytes<0 || file.Position+bytes>file.Length)throw new InvalidDataException();
            long end=file.Position+bytes+(bytes&1);
            if(tag==0x20746d66)
            {
                if(bytes<16 || r.ReadInt16()!=1)throw new InvalidDataException();
                channels=r.ReadInt16();rate=r.ReadInt32();
                r.ReadInt32();r.ReadInt16();
                if(r.ReadInt16()!=16 || channels<1 || channels>2 || rate<8000 || rate>48000)throw new InvalidDataException();
            }
            if(tag==0x61746164 && channels>0)
            {
                int frames=bytes/(2*channels);
                if(frames<2 || frames>3*rate || bytes!=frames*channels*2)throw new InvalidDataException();
                var raw=new short[frames*channels];
                Buffer.BlockCopy(r.ReadBytes(bytes),0,raw,0,bytes);
                int count=(int)((long)frames*48000/rate);
                var result=new float[count*2];
                for(int i=0;i<count;i++)
                {
                    double p=i*(double)rate/48000;
                    int first=(int)p,last=Math.Min(first+1,frames-1);
                    for(int c=0;c<2;c++)
                    {
                        int a=raw[first*channels+c%channels],b=raw[last*channels+c%channels];
                        result[i*2+c]=(float)((a+(b-a)*(p-first))/32768);
                    }
                }
                return result;
            }
            file.Position=end;
        }
        throw new InvalidDataException();
    }

    internal static void Import(int index,string file)
    {
        using var input=File.OpenRead(file);
        if(input.Length>640000)throw new InvalidDataException();
        var data=new byte[(int)input.Length];
        using(var reader=new BinaryReader(input))data=reader.ReadBytes(data.Length);
        Read(new MemoryStream(data,false));
        string path=Custom(index);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path,data);
        Settings.CustomSounds|=1<<index;
        Status=L.T("Son importé","Sound imported");
    }

    static readonly object gate=new object();
    static bool busy;
    static int previewVersion;
    static (int Index,float Gain,int Preview)? waiting;
    internal static bool Enabled(int index)=>Settings.IslandSound && Settings.IslandGain>0 && (Settings.SilentSounds&(1<<index))==0;
    internal static void Play(int index,float level=1,bool preview=false)
    {
        if(index<0 || index>=Keys.Length || !preview && !Enabled(index) || level<=0)return;
        float gain=Settings.IslandGain*Math.Min(1,level);
        if(Settings.QuietNight && Settings.NightAt(DateTime.Now))gain*=.35f;
        if(gain<=0){if(preview)Status=L.T("Volume des alertes à zéro","Alert volume is zero");return;}
        lock(gate)
        {
            if(waiting?.Index==Signal || waiting?.Index==4 && !preview && index!=Signal)return;
            int version=preview?Interlocked.Increment(ref previewVersion):0;
            waiting=(index,gain,version);
            if(busy)return;
            busy=true;
            _=Task.Run(Run);
        }
    }

    static void Run()
    {
        while(true)
        {
            (int Index,float Gain,int Preview) sound;
            lock(gate)
            {
                if(!waiting.HasValue){busy=false;return;}
                sound=waiting.Value;waiting=null;
            }
            try
            {
                if(sound.Preview==0 && !Enabled(sound.Index))continue;
                float[] pcm=null;
                if((Settings.CustomSounds&(1<<sound.Index))!=0)
                    try {pcm=Read(File.OpenRead(Custom(sound.Index)));} catch(IOException){} catch(UnauthorizedAccessException){} catch(InvalidDataException){}
                pcm??=Read(typeof(NotificationSound).Assembly.GetManifestResourceStream("Chime."+Keys[sound.Index]+".wav"));
                for(int i=0;i<pcm.Length;i++)pcm[i]*=sound.Gain;
                Output(pcm,sound.Index,sound.Preview);
                if(sound.Preview!=0 && sound.Preview==Volatile.Read(ref previewVersion))
                    Status=Name(sound.Index)+"  ·  "+L.T("Aperçu","Preview");
            }
            catch(Exception){Status=L.T("Sortie indisponible ou réservée au mixage","Output unavailable or reserved for mixing");}
        }
    }

    // Never use Engine.Fill or the virtual microphone. No fallback from a missing headset.
    static void Output(float[] data,int index,int preview)
    {
        object enumerator=new MMDeviceEnumeratorCom();
        IMMDevice device=null;
        IAudioClient audio=null;
        IAudioRenderClient output=null;
        try
        {
            string id=Settings.SoundDevice;
            if(id=="")((IMMDeviceEnumerator)enumerator).GetDefaultAudioEndpoint(0,0,out device);
            else ((IMMDeviceEnumerator2)enumerator).GetDevice(id,out device);
            if(!Allowed(Wasapi.Name(device)))throw new InvalidOperationException();
            audio=Wasapi.Client(device);
            var format=WaveFormat.Float48kStereo();
            audio.Initialize(0,unchecked((int)0x88000000),800000,0,ref format,IntPtr.Zero);
            output=Wasapi.Service<IAudioRenderClient>(audio);
            audio.GetBufferSize(out var size);
            int offset=0;
            long deadline=Environment.TickCount;
            bool started=false;
            while(unchecked(Environment.TickCount-(int)deadline)<4200 && Settings.SoundDevice==id &&
                (preview==0 ? Enabled(index) : preview==Volatile.Read(ref previewVersion)))
            {
                audio.GetCurrentPadding(out var queued);
                if(queued==0 && offset==data.Length)break;
                int frames=Math.Min(size-queued,(data.Length-offset)/2);
                if(frames>0)
                {
                    output.GetBuffer(frames,out var buffer);
                    Marshal.Copy(data,offset,buffer,frames*2);
                    output.ReleaseBuffer(frames,0);offset+=frames*2;
                    if(!started){audio.Start();started=true;}
                }
                Thread.Sleep(10);
            }
            if(started)audio.Stop();
        }
        finally
        {
            if(output!=null)Marshal.ReleaseComObject(output);
            if(audio!=null)Marshal.ReleaseComObject(audio);
            if(device!=null)Marshal.ReleaseComObject(device);
            Marshal.ReleaseComObject(enumerator);
        }
    }
}
