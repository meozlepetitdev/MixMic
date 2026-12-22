using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace MixMic;

internal sealed partial class WristView
{
    // Geometry is always in the original 416 x 640 texture. No change of OpenVR
    // transform, pixel scale or overlay handle is required when the capsule opens.
    private MotionSpring shellWidth=new MotionSpring(1), shellHeight=new MotionSpring(1);
    private MotionSpring numeralWeight=new MotionSpring(0);
    private long expandAt=-1;
    private bool glanceDirty;
    private readonly MotionSpring[] sections = new MotionSpring[5];
    private bool Folding => shellWidth.IsActive || shellHeight.IsActive || sections[4].IsActive || sections[0].IsActive;
    internal bool Capsule => shellHeight.Value<1 || shellHeight.Target==0 || Folding;
    private float WatchRadius => 42+31*Unit(shellHeight.Value)+(IslandShown && Capsule?24*Unit(islandHeight.Value):0);

    // Reject the transparent corners without building a GraphicsPath per pointer sample.
    private static bool PillContains(RectangleF r,float radius,PointF p)
    {
        if(!r.Contains(p))return false;
        float dx=Math.Max(0,Math.Max(r.Left+radius-p.X,p.X-r.Right+radius));
        float dy=Math.Max(0,Math.Max(r.Top+radius-p.Y,p.Y-r.Bottom+radius));
        return dx*dx+dy*dy<=radius*radius;
    }
    internal RectangleF WatchBounds
    {
        get
        {
            float w=272+142*Unit(shellWidth.Value),h=84+554*Unit(shellHeight.Value);
            if(Capsule && IslandShown)
            {
                w+=124*Math.Min(1.05f,Math.Max(0,islandWidth.Value));
                h+=(notice.Kind==IslandKind.Message?80:56)*Math.Max(0,islandHeight.Value);
            }
            return new RectangleF((W-w)*.5f,(H-h)*.5f,w,h);
        }
    }

    internal void SetExpanded(bool open,long now,bool instant)
    {
        expandAt=-1;
        float value=open?1:0;
        void Set(ref MotionSpring spring,SpringSpec spec,double delay)
        {
            if(instant) spring.Snap(value);
            else spring.Retarget(value,spec,now+(spring.IsActive ? 0 : (long)(delay*Stopwatch.Frequency)),.00045f);
        }
        Set(ref shellWidth,new SpringSpec(350*.66f*.66f,.75f),open?0:.14);
        Set(ref shellHeight,new SpringSpec(200*.62f*.62f,.80f),open?.045:.08);
        for(int i=0;i<sections.Length;i++)
            Set(ref sections[i],new SpringSpec(500*.75f*.75f,1),open?.25+.043*i:(4-i)*.02);
        glanceDirty=true;
    }

    private void BeginGlance(long now)
    {
        FinishEntrance();
        SetExpanded(false,now,true);
        expandAt=now+(long)(.7*Stopwatch.Frequency);
    }

    internal void ReadingPose(bool facing,long now)
    {
        if(!facing && expandAt>=0)expandAt=now+(long)(.7*Stopwatch.Frequency);
    }

    private void StepGlance(long now,bool reduced)
    {
        if((!Settings.SmartGlance || screen!=Screen.Player || Starting || Adjusting) && Capsule)
            SetExpanded(true,now,true);
        if(expandAt>=0 && now>=expandAt)SetExpanded(true,now,reduced);
        if(reduced && Folding)SetExpanded(shellHeight.Target==1,now,true);
        shellWidth.Advance(now);
        shellHeight.Advance(now);
        for(int i=0;i<sections.Length;i++)sections[i].Advance(now);
        if(glanceDirty){hasImage=false;glanceDirty=false;}
    }

    private float RevealTile(RectangleF r)
    {
        int section=r==Dial ? 1 : r.Y<125 ? 0 : r.Y<310 ? 1 : r.Y<409 ? 2 : r.Y<540 ? 3 : 4;
        float gate=section switch {0=>.87f,1=>.80f,2=>.62f,3=>.75f,_=>.87f};
        return Unit(sections[section].Value)*Smooth(Unit((shellHeight.Value-gate)/.12f));
    }

    private void DrawGlance(Graphics g, ExpressiveTheme t, DateTime local, Bitmap cover)
    {
        float p=Unit(shellHeight.Value),drift=Smooth(Unit((p-.27f)/.73f));
        bool music=Settings.Face==WatchFace.Music;
        // Crossfade with the actual incoming dial. Its delayed spring can lag
        // behind the bezel, especially if a slow compositor skips a frame.
        int opacity=music ? 255 : (int)(255*(1-Smooth(Unit(RevealTile(Dial)))));
        if(opacity==0)return;
        float scale=.6f+p*(Settings.Visual==WatchVisual.Orbit?.18125f:.4f);
        if(!music)scale*=1-Smooth(Unit((p-.42f)/.30f));
        int side=(int)Math.Round(96*scale);
        if(side>2)
        {
            // Let the numerals clear the artwork before it moves up toward the title.
            var art=new Rectangle((int)Math.Round(113-28*drift)-side/2,
                (int)Math.Round(320-127*Smooth(p))-side/2,side,side);
            DrawCover(g,t,art,cover,1+(morphMotion.Value-1)*p);
        }
        WristNumerals.Draw(g,local.ToString("HH':'mm",CultureInfo.InvariantCulture),
            208-(music?79:49)*drift,320-(music?265:179)*p,48+(music?22:20)*drift,.25f+.74f*p,
            Color.FromArgb(opacity,ExpressiveTheme.Blend(t.Text,t.Accent,drift)),Color.FromArgb(opacity,t.Alternate));
        if(p<.25f)DrawMiniBars(g,t,1-Smooth(p*4));
    }

    private void DrawCover(Graphics g,ExpressiveTheme t,Rectangle art,Bitmap cover,float amount)
    {
        using var mask=MaterialPaint.Rosette(art,amount,introCurve);
        var saved=g.Save();
        g.SetClip(mask,CombineMode.Intersect);
        if(cover==null || !media.DrawCover(g,art,cover)) landscape.Draw(g,art,t);
        g.Restore(saved);
    }
}
