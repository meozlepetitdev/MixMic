using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace MixMic;

internal sealed partial class WristView
{
    // Keep the 416 x 640 texture and the same anchor. Both ray paths use the
    // physical width submitted by ApplyWristPlacement.
    internal float IslandScale=>Capsule && !Adjusting ? 1+(Settings.IslandSize-1)*(1-Smooth(Unit(shellHeight.Value))) : 1;
    private MotionSpring shellWidth=new MotionSpring(1), shellHeight=new MotionSpring(1);
    private MotionSpring numeralWeight=new MotionSpring(0);
    private long expandAt=-1;
    private bool glanceDirty;
    private readonly MotionSpring[] sections = new MotionSpring[5];
    private bool Folding => shellWidth.IsActive || shellHeight.IsActive || sections[4].IsActive || sections[0].IsActive;
    internal bool Capsule => shellHeight.Value<1 || shellHeight.Target==0 || Folding;
    // The avatar glass uses 11.8 mm corners on a 43 mm wide face.
    private float WatchRadius => Calibration?.Available==true && !Capsule ? W*11.8f/43 :
        42+31*Unit(shellHeight.Value)+(IslandShown && Capsule?24*Unit(islandHeight.Value):0);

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
                h+=(LiveActivity?122:notice.Kind==IslandKind.Message?92:56)*Math.Max(0,islandHeight.Value);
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
        QueueActivity(now);
        expandAt=now+(long)(.7*Stopwatch.Frequency);
    }

    // Head direction is only a proxy. Peripheral glances stay compact, and
    // a small deadband keeps a shaky wrist from restarting the dwell timer.
    private bool centered=true;
    internal void ReadingAngle(float front,float gaze)
    {
        centered=!Settings.SmartWrist || (front>(centered?.46f:.56f) && gaze>(centered?.73f:.81f));
    }

    internal void ReadingPose(bool facing,long now)
    {
        if((!facing || !centered) && expandAt>=0)expandAt=now+(long)(.7*Stopwatch.Frequency);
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
            if(!Folding)DrawVoiceDot(g,art.Right-6,art.Bottom-8,t.Alternate);
        }
        WristNumerals.Draw(g,local.ToString("HH':'mm",CultureInfo.InvariantCulture),
            208-(music?79:49)*drift,320-(music?265:179)*p,48+(music?22:20)*drift,.25f+.74f*p+.14f*Pulse(p),
            Color.FromArgb(opacity,ExpressiveTheme.Blend(t.Text,t.Accent,drift)),Color.FromArgb(opacity,t.Alternate));
        if(p<.25f)DrawMiniBars(g,t,1-Smooth(p*4));
    }

    private static float Pulse(float x)=>4*x*(1-x);
    private MotionSpring albumMorph=new MotionSpring(1);
    private Bitmap albumKey,albumCurrent,albumPrevious;

    private void ReleaseAlbum()
    {
        albumCurrent?.Dispose();
        albumPrevious?.Dispose();
        albumKey=albumCurrent=albumPrevious=null;
        albumMorph.Snap(1);
    }

    private void StepAlbum(long now,bool instant)
    {
        // Media owns the original and may dispose it on another thread. Only use
        // its reference as a key and copy under the media lock once per change.
        var source=MusicPage ? media.Cover : null;
        if(source==null)
        {
            albumKey=null;
            albumMorph.Snap(1);
            return;
        }
        if(source!=albumKey)
        {
            const int size=Media.CoverSize;
            albumPrevious??=new Bitmap(size,size,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using(var canvas=Graphics.FromImage(albumPrevious))
            {
                canvas.CompositingMode=CompositingMode.SourceCopy;
                if(!media.DrawCover(canvas,new Rectangle(0,0,size,size),source))return;
            }
            (albumPrevious,albumCurrent)=(albumCurrent,albumPrevious);
            if(albumKey!=null && !instant)
            {
                albumMorph.Snap(0);
                albumMorph.Retarget(1,MotionTokens.WearSpatialSlow,now);
            }
            albumKey=source;
            hasImage=false;
        }
        if(instant)albumMorph.Snap(1);
        albumMorph.Advance(now);
    }

    private void DrawCover(Graphics g,ExpressiveTheme t,Rectangle art,Bitmap cover,float amount)
    {
        float progress=Unit(albumMorph.Value);
        using var mask=MaterialPaint.Rosette(art,amount*(1-.82f*Pulse(progress)),introCurve);
        var saved=g.Save();
        g.SetClip(mask,CombineMode.Intersect);
        try
        {
            if(cover==null || cover!=albumKey)
            {
                if(cover==null || !media.DrawCover(g,art,cover)) landscape.Draw(g,art,t);
                return;
            }
            if(progress<1 && albumPrevious!=null)
            {
                // Both sleeves stay clipped to the same silhouette. The old
                // sleeve recedes while the new sleeve unwinds into place.
                var previous=art;
                int push=(int)Math.Round(art.Width*.08f*progress);
                previous.Inflate(push,push);
                previous.Offset(-push,0);
                g.DrawImage(albumPrevious,previous);
                if(progress<.01f)return;
                // A flower-shaped iris opens over the previous cover without a black frame.
                float span=art.Width*1.5f*Smooth(progress);
                if(span<1)return;
                float inset=(art.Width-span)*.5f;
                using var iris=MaterialPaint.Rosette(new RectangleF(art.X+inset,art.Y+inset,span,span),1,introCurve);
                g.SetClip(iris,CombineMode.Intersect);
                float cx=art.X+art.Width*.5f,cy=art.Y+art.Height*.5f;
                float zoom=1+.22f*(1-progress);
                g.TranslateTransform(cx,cy);
                g.RotateTransform(10*(1-progress));
                g.ScaleTransform(zoom,zoom);
                g.TranslateTransform(-cx,-cy);
            }
            g.DrawImage(albumCurrent,art);
        }
        finally { g.Restore(saved); }
    }
}
