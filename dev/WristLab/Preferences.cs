using System;
using System.Diagnostics;
using System.IO;
using System.Globalization;

namespace WristLab;

internal sealed partial class WatchRuntime
{
    static readonly string[] ClockNames={"Roboto Flex","Google Sans","Sans Round","Roboto Cond."};
    public bool CanFont=>Has(settings,"ClockStyle");
    int FontIndex=>Get(settings,"ClockStyle") is int i && i>=0 && i<ClockNames.Length?i:0;
    public string ClockName=>CanFont?ClockNames[FontIndex]:"Police";
#if !LAB_TEST
    static readonly string Preferences=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"MixMic","settings.txt");
    long nextPrefs;
    DateTime prefsStamp;
    int savedFont=-1;
#endif
    volatile bool privatePreview=false;
    volatile bool gameSoundShared=false;
    public float Brightness {get; private set;}=1;

    // Keep Settings.Dir isolated. Never load a full profile into a preview build.
    void SyncPreferences(long tick)
    {
#if LAB_TEST
        Set(settings,"IslandSound",false);
#else
        if(tick<nextPrefs)return;
        nextPrefs=tick+Stopwatch.Frequency;
        try
        {
            var profile=new FileInfo(Preferences);
            if(!profile.Exists || profile.LastWriteTimeUtc==prefsStamp || profile.Length==0 || profile.Length>512*1024)return;
            foreach(string line in File.ReadAllLines(Preferences))
            {
                int split=line.IndexOf('=');
                if(split<1)continue;
                string value=line.Substring(split+1);
                switch(line.Substring(0,split))
                {
                    case "liveGlance":
                        Set(settings,"LiveGlance",value=="1");
                        break;
                    case "streamer":
                        privatePreview=value=="1";
                        Set(settings,"Streamer",privatePreview);
                        break;
                    case "clockStyle":
                        if(int.TryParse(value,out int style) && style>=0 && style<ClockNames.Length && savedFont!=style)
                            Set(settings,"ClockStyle",savedFont=style);
                        break;
                    case "islandSound":Set(settings,"IslandSound",value=="1");break;
                    case "groupMessages":Set(settings,"GroupMessages",value=="1");break;
                    case "wristBrightness":
                        if(float.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out float light) && light>=.2f && light<=1)
                            Brightness=light;
                        break;
                    case "islandVrChat":gameSoundShared=value=="1";break;
                    case "quietNight":Set(settings,"QuietNight",value=="1");break;
                    case "soundDevice":Set(settings,"SoundDevice",value);break;
                    case "islandGain":
                        if(float.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out float gain) && gain>=0 && gain<=1)
                            Set(settings,"IslandGain",gain);
                        break;
                    case "silentSounds":
                        if(int.TryParse(value,out int muted) && muted>=0 && muted<=32767)Set(settings,"SilentSounds",muted);
                        break;
                }
            }
            prefsStamp=profile.LastWriteTimeUtc;
            Set(watch,"hasImage",false);
        }
        catch(IOException) {}
        catch(UnauthorizedAccessException) {}
#endif
    }
}
