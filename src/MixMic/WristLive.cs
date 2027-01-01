using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace MixMic;

internal sealed partial class WristView
{
    private long timerSecond=-1;
    private bool LiveActivity=>notice?.Kind==IslandKind.Song || notice?.Key=="timer";
    private static readonly RectangleF LiveButton=new(299,332,76,66);
    private MotionSpring songFade=new(1), liveToggle=new(0);
    private string songTitle, songArtist, oldTitle, oldArtist;

    // Keep only two text snapshots. Windows refreshes the session object every
    // second even when nothing except the position has changed.
    private void AdvanceSong(long tick,bool instant,NowPlaying track)
    {
        string title=track?.Title,artist=track?.Artist;
        if(instant || string.IsNullOrEmpty(title) || string.IsNullOrEmpty(songTitle))
        {
            albumEntry.Snap(1);
            songFade.Snap(1);
        }
        else if(title!=songTitle || artist!=songArtist)
        {
            // On rapid skips retain whichever label was most visible.
            if(songFade.Value>=.5f || oldTitle==null)
            {
                oldTitle=songTitle;
                oldArtist=songArtist;
            }
            Entry(ref albumEntry,tick,MotionTokens.WearSpatialSlow);
            Entry(ref songFade,tick,MotionTokens.WearEffectsSlow);
        }
        songTitle=title;
        songArtist=artist;
        albumEntry.Advance(tick);
        songFade.Advance(tick);
        if(!songFade.IsActive)oldTitle=oldArtist=null;
    }

    private void SongLabel(Graphics g,string value,int size,int face,Color ink,RectangleF area,StringFormat format)
    {
        bool artist=face==1;
        string previous=artist?oldArtist:oldTitle;
        if(!songFade.IsActive || previous==value)
        {
            Label(g,value,size,face,ink,area,format);
            return;
        }
        float p=Unit(songFade.Value);
        if(artist)p=Unit((p-.14f)/.86f);
        var saved=g.Save();
        g.SetClip(area,CombineMode.Intersect);
        float exit=Smooth(Unit(p/.64f));
        if(exit<1 && !string.IsNullOrEmpty(previous))
        {
            var outgoing=area;
            outgoing.Offset(0,-area.Height*.66f*exit);
            Label(g,previous,size,face,Color.FromArgb((int)(ink.A*(1-exit)),ink),outgoing,format);
        }
        float enter=Smooth(Unit((p-.25f)/.75f));
        area.Offset(0,area.Height*.53f*(1-enter)-2*Pulse(enter));
        if(enter>0)Label(g,value,size,face,Color.FromArgb((int)(ink.A*enter),ink),area,format);
        g.Restore(saved);
    }

    private void QueueActivity(long now)
    {
        if(!Settings.LiveGlance || !Settings.SmartIsland || Inbox==null || notice!=null ||
            Inbox.Current!=null || Inbox.Waiting!=0 || Sleeping)return;
        var song=media.Now;
        if(timer.IsRunning)
            Inbox.Post(new IslandNotice{Key="timer",Kind=IslandKind.Status,Source=L.T("CHRONO","TIMER"),
                Title=L.T("En cours","Running"),Body="",Glyph="timer",Seconds=1.65},now);
        else if(song?.Playing==true)
            Inbox.Post(new IslandNotice{Key="music",Kind=IslandKind.Song,Source=SourceCaption(song),
                Title=song.Title,Body=song.Artist,Seconds=1.65},now);
    }

    private string LiveHit(PointF p)
    {
        if(!LiveActivity || !LiveButton.Contains(p))return "notice";
        if(notice.Key=="timer")return "island-timer";
        return media.Now?.CanToggle==true?"island-play":"";
    }

    private bool HandleLive(string id)
    {
        if(id!="island-play" && id!="island-timer" && !(id=="notice" && notice?.Key=="timer" && Capsule))return false;
        if(!IslandShown || !Capsule || !LiveActivity)return true;
        if(id=="notice")
        {
            ClearNotice();
            SetExpanded(true,Stopwatch.GetTimestamp(),MotionPreferences.Reduced);
            Click("session");
        }
        else if(id=="island-timer" && notice.Key=="timer")
        {
            if(timer.IsRunning)timer.Stop();else timer.Start();
            wasRunning=timer.IsRunning;
            hasImage=false;
        }
        else if(id=="island-play" && notice.Kind==IslandKind.Song && media.Now?.CanToggle==true)Click("play");
        return true;
    }

    private void DrawLiveActivity(Graphics g,ExpressiveTheme t,DateTime local,Bitmap cover,float progress,
        float width,float height,float alpha,float detail)
    {
        bool clock=notice.Key=="timer";
        var track=media.Now;
        bool playing=clock?timer.IsRunning:track?.Playing==true;
        float move=Smooth(width), rise=Smooth(height);
        // Keep the text and wave inside the expanding bezel, including on interruption.
        alpha*=Smooth(Unit((height-.48f)*2.5f));
        detail*=Smooth(Unit((height-.61f)*3));
        Color Ink(Color c,float v)=>Color.FromArgb((int)(255*Unit(v)),c);
        float x=113-36*move,y=320-30*rise;
        int side=(int)(58+36*rise);
        if(!clock || move<.45f)
        {
            DrawCover(g,t,new Rectangle((int)x-side/2,(int)y-side/2,side,side),cover,1-.76f*rise);
            if(!clock)DrawVoiceDot(g,x+side*.37f,y+side*.36f,t.Alternate);
        }
        else
        {
            DrawIslandDial(g,x,y,side*.44f,(float)(timer.Elapsed.TotalSeconds%60/60),t.Accent);
            Panel.Glyph(g,"timer",x,y,40,t.Accent);
        }
        if(width<.28f)DrawMiniBars(g,t,1-Smooth(width/.28f));
        WristNumerals.Draw(g,local.ToString("HH':'mm",CultureInfo.InvariantCulture),208+119*move,
            320-66*rise,48-24*move,.28f+.47f*move+.22f*Pulse(move),t.Text,t.Alternate);
        if(alpha<=0)return;
        float top=240+14*(1-alpha)-3*Pulse(alpha);
        bool both=Settings.LiveGlance && timer.IsRunning && track?.Playing==true;
        if(both)
        {
            Panel.Glyph(g,clock?"music":"timer",154,top+13,18,Ink(t.Accent,alpha));
            Label(g,clock?track.Title:timer.Elapsed.ToString(@"hh\:mm\:ss"),16,2,Ink(t.Accent,alpha),new RectangleF(171,top,103,26),Left);
        }
        else Label(g,clock?L.T("CHRONO","TIMER"):notice.Source??"",16,2,Ink(t.Accent,alpha),new RectangleF(142,top,140,26),Left);
        SongLabel(g,clock?timer.Elapsed.ToString(@"hh\:mm\:ss"):notice.Title??"",clock?32:27,2,Ink(t.Text,alpha),
            new RectangleF(141,top+25,238,39),Left);
        SongLabel(g,clock?(playing?L.T("En cours","Running"):L.T("En pause","Paused")):notice.Body??"",
            20,1,Ink(t.Muted,detail),new RectangleF(142,top+62,232,29),Left);
        if(detail<=0)return;
        float fraction=clock?(float)(timer.Elapsed.TotalSeconds%60/60):progress;
        float end=50+219*Unit(fraction)*detail*Unit(albumEntry.Value);
        using var rail=new Pen(Ink(t.SurfaceHigh,detail),7){StartCap=LineCap.Round,EndCap=LineCap.Round};
        if(end<257)g.DrawLine(rail,end+11,365,269,365);
        rail.Color=Ink(t.Accent,detail);
        if(fraction>=0)
        {
            if(end>50)
            {
                float gain=playing && !clock && !MotionPreferences.Reduced && Settings.Visual!=WatchVisual.Off ? 1:0;
                // Reuse the player's spline buffer. Taper both ends so the wave
                // joins the playhead cleanly even with very short elapsed times.
                for(int i=0;i<curve.Length;i++)
                {
                    float u=i/(float)(curve.Length-1),dx=u*(end-50);
                    float envelope=Smooth(Unit(Math.Min(dx,end-50-dx)/16));
                    float amplitude=gain*envelope*(4+levels[(int)(dx/8)]*6);
                    curve[i]=new PointF(50+dx,365+amplitude*(float)Math.Sin(dx*.135-wavePhase*2*Math.PI));
                }
                g.DrawCurve(rail,curve);
            }
            g.DrawLine(rail,end,353,end,377);
        }
        else Label(g,L.T("Direct","Live"),18,2,Ink(t.Text,detail),new RectangleF(50,344,219,42),Center);
        if(!clock && track?.CanToggle!=true)return;
        string key=clock?"island-timer":"island-play";
        var rect=LiveButton;
        float hover=hoverId==key?Unit(hoverMotion.Value):0;
        float press=pressedId==key?pressMotion.Value:0;
        float inset=6*(1-detail)-2*Pulse(detail)+4*press-2*hover;
        rect.Inflate(-inset,-inset);
        float morph=liveToggle.Value;
        Fill(g,rect,Math.Max(9,rect.Height/2-13*Unit(morph)-5*press),
            Ink(ExpressiveTheme.Blend(t.Accent,t.Alternate,hover),detail));
        MaterialPaint.TransportIcon(g,337,365,32-4*press+2*hover,Ink(Color.Black,detail),morph);
    }
}
