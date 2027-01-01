using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace MixMic;

internal sealed partial class WristView
{
    // A peripheral glance is read-only. Keep the same handle, anchor and GPU
    // texture as the full watch; bypass the animated render loop completely.
    private long ambientStamp=-1;
    internal bool Ambient {get;private set;}
    private bool detailPeek;
    internal bool Peripheral(float front,float gaze,float distance,float drop)
    {
        if(Adjusting || Grabbing || Calibrating || Sleeping || Starting || distance<.11f ||
           distance>(Ambient?1.12f:1.04f) || front<(Ambient?.09f:.15f) || drop>(Ambient?.94f:.87f))return false;
        bool peek=Settings.WristPeek && Settings.SmartWrist && distance<(detailPeek?.90f:.83f) &&
            front>(detailPeek?.26f:.36f) && gaze>(detailPeek?.56f:.67f) && drop<(detailPeek?.68f:.61f);
        if(peek!=detailPeek){detailPeek=peek;ambientStamp=-1;}
        return peek || Settings.WristAlwaysOn;
    }

    internal void EndAmbient()
    {
        if(!Ambient)return;
        Ambient=false;
        ambientStamp=-1;
        detailPeek=false;
        hasImage=false;
        sleepMinute=-1;
    }

    internal bool DrawAmbient(DateTime now)
    {
        long stamp=now.Ticks/(detailPeek ? TimeSpan.TicksPerSecond : TimeSpan.TicksPerMinute);
        if(Ambient && ambientStamp==stamp)return false;
        Ambient=true;
        MeterActive=false;
        miniUntil=0;
        ambientStamp=stamp;
        DirtyPixels=new Rectangle(0,0,W,H);
        using var g=Graphics.FromImage(Image);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);
        var ink=detailPeek ? Color.FromArgb(230,235,255) : Color.FromArgb(135,143,159);
        var muted=detailPeek ? Color.FromArgb(175,189,218) : Color.FromArgb(93,98,118);
        var surface=detailPeek ? new RectangleF(29,242,358,156) : new RectangleF(86,277,244,86);
        Fill(g,surface,43,Color.Black);
        WristNumerals.Draw(g,now.ToString("HH':'mm",CultureInfo.InvariantCulture),208,detailPeek?282:320,54,.36f,ink,muted);
        if(detailPeek)
        {
            var song=media.Now;
            bool music=song?.Playing==true;
            Panel.Glyph(g,music?"music":"timer",63,337,22,ink);
            Label(g,music?song.Title??"":L.T("Coup d’œil","Quick glance"),
                21,2,ink,new RectangleF(84,318,282,36),Left);
            Label(g,ActivityText(),17,1,muted,new RectangleF(48,354,320,29),Center);
        }
        return true;
    }

    private string ActivityText()
    {
        string mic=!engine.MicFound ? L.T("Micro absent","No mic") :
            engine.VoiceMuted ? L.T("Micro coupé","Mic muted") : L.T("Micro actif","Mic on");
        return timer.IsRunning ? timer.Elapsed.ToString(@"hh\:mm\:ss")+"   ·   "+mic :
            mic+"   ·   "+(engine.Enabled ? L.T("Envoi actif","Sending") : L.T("Envoi coupé","Send off"));
    }

    private long miniUntil,miniStamp=-1;
    private static readonly RectangleF MiniBounds=new(14,167,388,306);
    internal bool MiniPlayer=>miniUntil!=0;

    private string MiniHit(PointF p)
    {
        if(!MiniBounds.Contains(p) || p.X>=319 && p.Y<=249)return "mini-close";
        if(p.Y<330 || p.Y>420 || p.X<36 || p.X>380)return "";
        var track=media.Now;
        if(p.X<144)return track?.CanPrevious==true?"mini-prev":"";
        if(p.X>272)return track?.CanNext==true?"mini-next":"";
        return track?.CanToggle==true?"mini-play":"";
    }

    private void MiniAction(string id)
    {
        if(id=="mini-open")
        {
            if(!MusicPage || media.Now==null || Sleeping || Grabbing || Calibrating || IslandShown || Capsule)return;
        }
        else if(!MiniPlayer)return;
        else if(id=="mini-close"){miniUntil=0;hasImage=false;return;}
        else if(id=="mini-play" && media.Now?.CanToggle==true)media.Toggle();
        else if(id=="mini-prev" && media.Now?.CanPrevious==true)media.Previous();
        else if(id=="mini-next" && media.Now?.CanNext==true)media.Next();
        miniUntil=Stopwatch.GetTimestamp()+7*Stopwatch.Frequency;
        miniStamp=-1;
        hasImage=false;
    }

    private bool DrawMiniPlayer(DateTime time,ExpressiveTheme t)
    {
        MeterActive=false;
        long stamp=time.Ticks/TimeSpan.TicksPerSecond;
        if(stamp==miniStamp && lastCursor==CursorPoint && lastPress==Pressed && !albumMorph.IsActive)return false;
        var song=media.Now;
        lastCursor=CursorPoint;
        lastPress=Pressed;
        miniStamp=stamp;
        using var g=Graphics.FromImage(Image);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);
        Fill(g,MiniBounds,61,Color.Black);
        DrawCover(g,t,new Rectangle(46,195,86,86),media.Cover,.65f);
        Label(g,song?.Title??"",24,2,t.Text,new RectangleF(146,194,172,49),Left);
        Label(g,song?.Artist??"",19,1,t.Muted,new RectangleF(146,243,210,35),Left);
        Panel.Glyph(g,"back",352,213,27,t.Alternate);
        float progress=song?.Duration>0?Unit((float)(song.Current/song.Duration)):0;
        Fill(g,new RectangleF(48,302,320,6),3,t.SurfaceHigh);
        if(progress>.02f)Fill(g,new RectangleF(48,302,320*progress,6),3,t.Accent);
        Panel.Glyph(g,"prev",90,373,38,song?.CanPrevious==true?t.Text:t.Muted);
        Panel.Glyph(g,"next",326,373,38,song?.CanNext==true?t.Text:t.Muted);
        Fill(g,new RectangleF(149,333,118,80),40,song?.CanToggle==true?t.Accent:t.Muted);
        MaterialPaint.TransportIcon(g,208,373,40,Color.Black,song?.Playing==true?1:0);
        Label(g,ActivityText(),18,2,t.Muted,new RectangleF(38,420,340,36),Center);
        if(CursorPoint is Point p)g.FillEllipse(Brushes.White,p.X-6,p.Y-6,12,12);
        return true;
    }
}
