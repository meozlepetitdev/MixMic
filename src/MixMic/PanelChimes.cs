using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MixMic;

internal sealed partial class Panel
{
    // Keep the stable event IDs used by existing WAV imports and mute masks.
    static readonly int[][] Families={new[]{8,11,9},new[]{6,7,12,5},new[]{0,1,4},new[]{2,3},new[]{13,14,10,NotificationSound.Signal}};
    static readonly string[] FamilyFr={"Connexion","Énergie","Messages","Invitations","Présence"};
    static readonly string[] FamilyEn={"Connection","Power","Messages","Invites","Presence"};
    int family, tone=Families[0][0];
    string friendResult;
    int friendCount;
    List<(string Id,string Title)> soundOutputs;
    private void OpenSounds()
    {
        try {soundOutputs=NotificationSound.Outputs();}
        catch {soundOutputs=new List<(string,string)>{("",L.T("Sortie Windows","Windows output"))};}
        if (soundOutputs.Count == 0) soundOutputs.Add(("", L.T("Sortie Windows","Windows output")));
        SettingsPage(8);
    }

    private void ImportFriends(string path)
    {
        try
        {
            var names=path==null?FriendExport.Parse(Clipboard.GetText()):FriendExport.Read(path);
            VrChatLog.SaveFriends(names);
            friendCount=names.Count;
            friendResult=L.T($"Liste mise à jour · {names.Count} contacts · Arrivées et départs",
                             $"List updated · {names.Count} contacts · Joins and leaves");
        }
        catch(Exception)
        {
            friendResult=path==null?L.T("Copie l’export CSV ou JSON complet de VRCX. Liste inchangée.",
                "Copy the full CSV or JSON export from VRCX. List unchanged."):
                L.T("Import impossible · CSV, JSON ou TXT, 4 Mo max. Liste inchangée.",
                    "Import failed · CSV, JSON or TXT, 4 MB max. List unchanged.");
        }
    }

    private void SelectFile(bool friends)
    {
        using var pick=new OpenFileDialog{
            Filter=friends?"VRCX + TXT (*.csv;*.json;*.txt)|*.csv;*.json;*.txt":"WAV PCM (*.wav)|*.wav",
            Title=friends?L.T("Export VRCX ou liste TXT","VRCX export or TXT list"):
                L.T("WAV PCM 16 bits · 3 s maximum","16-bit PCM WAV · up to 3 s"),
            RestoreDirectory=true,CheckFileExists=true};
        if(pick.ShowDialog()!=DialogResult.OK)return;
        if(friends){ImportFriends(pick.FileName);return;}
        try {NotificationSound.Import(tone,pick.FileName);}
        catch(Exception)
        {
            NotificationSound.Status=L.T("WAV PCM 16 bits · 8 à 48 kHz · 3 s maximum","16-bit PCM WAV · 8–48 kHz · 3 s max");
        }
    }

    private void DrawSounds()
    {
        SettingsToggleRow("chime-master",new RectangleF(979,124,269,53),0,1,L.T("Sons activés","Watch sounds"),"",
            Settings.IslandSound,()=>Settings.IslandSound=!Settings.IslandSound);
        Card(new RectangleF(32,192,534,426),Theme.SurfaceLow,36);
        Slider("sound-volume",new RectangleF(58,218,480,64),L.T("Volume des alertes","Alert volume"),Settings.IslandGain,v=>Settings.IslandGain=v,step:.01f);
        Text(L.T("Sortie audio","Audio output"),new RectangleF(58,290,465,32),19,Theme.Muted,true);
        int selected=soundOutputs.FindIndex(d=>d.Id==Settings.SoundDevice);
        string label=selected<0?L.T("Sortie déconnectée","Output disconnected"):soundOutputs[selected].Title;
        Button("sound-out",new RectangleF(54,328,488,55),label,
            ()=>Settings.SoundDevice=soundOutputs[(selected+1)%soundOutputs.Count].Id,restRadius:27,glyph:"right");
        SettingsToggleRow("night-soft",new RectangleF(52,397,494,86),0,2,L.T("Nuit discrète","Quiet nights"),
            L.T("35 % du volume en mode nuit","35% volume in night mode"),Settings.QuietNight,()=>Settings.QuietNight=!Settings.QuietNight);
        SettingsToggleRow("sound-pulse",new RectangleF(52,487,494,91),1,2,L.T("Vibration au poignet","Wrist vibration"),
            L.T("Une impulsion avec les alertes sonores","Pulse with audible alerts"),Settings.SoundPulse,()=>Settings.SoundPulse=!Settings.SoundPulse);

        Card(new RectangleF(580,192,668,426),Theme.SurfaceLow,36);
        for(int i=0;i<Families.Length;i++)
        {
            int f=i;
            Button("family-"+i,new RectangleF(598+127*i,211,124,50),L.T(FamilyFr[i],FamilyEn[i]),
                ()=>{family=f;tone=Families[f][0];NotificationSound.Status="";invalid=true;},
                selected:i==family,joinLeft:i>0,joinRight:i<Families.Length-1,restRadius:25,persist:false);
        }
        var choices=Families[family];
        for(int i=0;i<choices.Length;i++)
        {
            int index=choices[i];
            bool single=choices.Length==3 && i==2;
            float height=choices.Length==2?106:51;
            var box=new RectangleF(602+(i%2)*315,277+(i/2)*55,single?626:311,height);
            Button("sound-"+index,box,NotificationSound.Name(index),()=>{
                tone=index;NotificationSound.Status="";invalid=true;NotificationSound.Play(index,1,true);
            },glyph:"play",selected:index==tone,restRadius:23,persist:false);
        }
        int bit=1<<tone;
        bool custom=(Settings.CustomSounds&bit)!=0;
        SettingsToggleRow("event-on",new RectangleF(602,396,626,77),0,1,NotificationSound.Name(tone),
            custom?L.T("Son personnalisé","Custom sound"):"MixMic · Céleste",
            (Settings.SilentSounds&bit)==0,()=>Settings.SilentSounds^=bit);
        Button("event-import",new RectangleF(602,485,310,54),L.T("Importer un WAV","Import WAV"),()=>SelectFile(false),restRadius:27);
        Button("event-reset",new RectangleF(918,485,310,54),L.T("Son d’origine","Original sound"),
            ()=>{Settings.CustomSounds&=~bit;NotificationSound.Status="";},enabled:custom,restRadius:27);
        string status=NotificationSound.Status;
        Text(status==""?L.T("WAV PCM 16 bits · 3 s maximum","16-bit PCM WAV · up to 3 s"):status,
            new RectangleF(609,551,606,40),17,status==""?Theme.Muted:Theme.Accent,true);
    }
}
