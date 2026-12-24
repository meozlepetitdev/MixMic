using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace MixMic;

// One SteamVR texture. Both margins use the same physical pixel pitch as
// the glass. The interactive surface stays exactly 416 x 640, unscaled.
internal sealed class WristCase : IDisposable
{
    internal const int X=39,Y=60,Width=WristView.W+2*X,Height=WristView.H+2*Y;
    internal const float Ratio=(float)Width/WristView.W;
    private readonly Bitmap image=new Bitmap(Width,Height,PixelFormat.Format32bppArgb);

    // SteamVR mouse scale remains W x H for either type of avatar.
    internal static PointF ScreenPoint(PointF p)=>new PointF(p.X*Ratio-X,p.Y*Ratio-Y);

    internal WristCase()
    {
        using var g=Graphics.FromImage(image);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);
        Color Alloy(int r)=>Color.FromArgb(r,Math.Min(255,r+4),Math.Min(255,r+10));
        void Metal(RectangleF r,float radius,float angle,params int[] stops)
        {
            using var path=Panel.RoundPath(r,radius);
            using var brush=new LinearGradientBrush(r,Color.Black,Color.White,angle);
            var ramp=new ColorBlend(stops.Length);
            for(int i=0;i<stops.Length;i++)
            {
                ramp.Colors[i]=Alloy(stops[i]);
                ramp.Positions[i]=(float)i/(stops.Length-1);
            }
            brush.InterpolationColors=ramp;
            g.FillPath(brush,path);
        }
        // Short ribbed strap ends, with the lugs partly under the bezel.
        foreach(int top in new[]{0,Height-66})
        {
            Metal(new RectangleF(106,top,282,66),16,0,20,50,59,48,25);
            using var rib=new Pen(Alloy(30),2);
            for(int i=119;i<379;i+=8)g.DrawLine(rib,i,top+3,i,top+62);
            Metal(new RectangleF(91,top==0?25:Height-74,312,49),18,0,33,160,63,38,78,175,45);
        }
        Metal(new RectangleF(462,202,29,79),11,90,35,135,237,100,54,30);
        using(var line=new Pen(Color.FromArgb(150,22,25,32),2))
            for(int i=209;i<279;i+=5)g.DrawLine(line,474,i,489,i);
        Metal(new RectangleF(467,343,9,121),4,90,60,165,83,45);
        void Rim(int pad,float angle,params int[] shades)=>
            Metal(new RectangleF(X-pad,Y-pad,WristView.W+pad*2,WristView.H+pad*2),73+pad,angle,shades);
        Rim(18,50,39,112,58,32,104,24);
        Rim(16,54,91,224,85,54,162,210,48,92);
        Rim(12,65,136,91,63,57,79,44);
        Rim(8,51,25,42,12,10,38);
        Rim(3,53,8,7);
    }

    internal Bitmap Compose(Bitmap glass,ref Rectangle dirty)
    {
        dirty.Offset(X,Y);
        using var g=Graphics.FromImage(image);
        g.SetClip(dirty);
        // Clear only the glass under the updated area, preserving the rim
        // through sleep, capsule transitions and partial audio meter draws.
        using var path=Panel.RoundPath(new RectangleF(X,Y,WristView.W,WristView.H),73);
        g.FillPath(Brushes.Black,path);
        g.DrawImageUnscaled(glass,X,Y);
        return image;
    }

    public void Dispose()=>image.Dispose();
}
