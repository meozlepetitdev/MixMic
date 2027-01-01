using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MixMic;

// Local device preferences only. Routing, transmission and mute are global.
internal sealed class MicProfiles
{
    const int MaxDevices=32;
    readonly Dictionary<string,Entry> entries=new Dictionary<string,Entry>(StringComparer.OrdinalIgnoreCase);
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    struct Entry
    {
        internal float Volume,Sensitivity;
        internal int Flags;
        internal void Apply(Engine e)
        {
            e.VoiceVolume=Volume;
            e.DuckSensitivity=Sensitivity;
            e.Denoise=(Flags&1)!=0;
            e.VoiceLevel=(Flags&2)!=0;
            e.VoiceClean=(Flags&4)!=0;
            e.SmartGate=(Flags&8)!=0;
        }
    }

    void Remember(Engine e)
    {
        if(!e.RememberMics)return;
        if(entries.Count>=MaxDevices && !entries.ContainsKey(e.MicId))
        {
            var enumerator=entries.GetEnumerator();
            if(enumerator.MoveNext())entries.Remove(enumerator.Current.Key);
        }
        entries[e.MicId]=new Entry {Volume=e.VoiceVolume,Sensitivity=e.DuckSensitivity,
            Flags=(e.Denoise?1:0)|(e.VoiceLevel?2:0)|(e.VoiceClean?4:0)|(e.SmartGate?8:0)};
    }

    internal void Select(Engine e,string id)
    {
        lock(entries)
        {
            if(id==e.MicId)return;
            Remember(e);
            if(e.RememberMics && entries.TryGetValue(id,out var profile))profile.Apply(e);
            e.MicId=id;
            e.Dirty=true;
        }
    }

    internal string Save(Engine e)
    {
        lock(entries)
        {
            Remember(e);
            var text=new StringBuilder();
            foreach(var pair in entries)
            {
                var p=pair.Value;
                text.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(pair.Key))).Append(',')
                    .Append(p.Volume.ToString("R",Inv)).Append(',').Append(p.Sensitivity.ToString("R",Inv))
                    .Append(',').Append(p.Flags).Append(';');
            }
            return text.ToString();
        }
    }

    static bool Unit(string s,out float value) =>
        float.TryParse(s,NumberStyles.Float,Inv,out value) && value>=0 && value<=1;

    internal void Load(string data)
    {
        lock(entries)
        {
            entries.Clear();
            if(string.IsNullOrEmpty(data) || data.Length>65536)return;
            foreach(string record in data.Split(';'))
            {
                if(entries.Count>=MaxDevices)break;
                string[] fields=record.Split(',');
                if(fields.Length!=4 || fields[0].Length>1900 || !Unit(fields[1],out float volume)
                    || !Unit(fields[2],out float sensitivity) || !int.TryParse(fields[3],out int bits)
                    || bits<0 || bits>15)continue;
                try
                {
                    string key=Encoding.UTF8.GetString(Convert.FromBase64String(fields[0]));
                    entries[key]=new Entry{Volume=volume,Sensitivity=sensitivity,Flags=bits};
                }
                catch(FormatException){}
            }
        }
    }
}
