using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MixMic.Fixtures;

internal static class DemoSleeves
{
    // Original demo sleeves. Keep them out of the application bundle.
    internal static Bitmap Sleeve(int id)
    {
        var b=new Bitmap(400,400);
        using var g=Graphics.FromImage(b);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        Color Tone(int rgb)=>Color.FromArgb(rgb>>16,(rgb>>8)&255,rgb&255);
        void Disc(int x,int y,int r,int rgb)
        {
            using var brush=new SolidBrush(Tone(rgb));
            g.FillEllipse(brush,x-r,y-r,2*r,2*r);
        }
        void Land(int rgb,params int[] pts)
        {
            using var brush=new SolidBrush(Tone(rgb));
            var p=new Point[pts.Length/2];
            for(int i=0;i<p.Length;i++)p[i]=new Point(pts[2*i],pts[2*i+1]);
            g.FillPolygon(brush,p);
        }
        if(id==0)
        {
            g.Clear(Tone(0x29185a));
            for(int i=0;i<16;i++)
            {
                g.TranslateTransform(200,200);
                g.RotateTransform(22.5f*i);
                using var brush=new SolidBrush(Tone(i%2==0?0xb292ff:0x8353fa));
                g.FillEllipse(brush,-35,-191,90,183);
                g.ResetTransform();
            }
            Disc(200,200,76,0x170e45);
            Disc(200,200,52,0xffc7ba);
        }
        else if(id==1)
        {
            g.Clear(Tone(0xff6843));
            Disc(228,157,112,0xffefb5);
            Land(0xec342a,0,245,72,177,123,202,240,136,400,254,400,400,0,400);
            Land(0x6a2245,0,179,161,256,225,222,400,170,400,400,0,400);
            Land(0x281339,0,256,111,219,279,302,400,260,400,400,0,400);
            Land(0xffa66d,145,400,251,326,208,290,304,258,233,292,288,327,211,400);
            using var bird=new Pen(Tone(0x37132d),6);
            for(int i=0;i<3;i++)
            {
                int x=90+32*i,y=87+14*i-((i%2)*37);
                g.DrawLines(bird,new[]{new Point(x-14,y-6),new Point(x,y+3),new Point(x+15,y-4)});
            }
        }
        else
        {
            g.Clear(Tone(0x073645));
            Disc(190,164,132,0x65efbf);
            Disc(224,139,112,0x043948);
            for(int i=0;i<15;i++)
            {
                using var pen=new Pen(Tone(i%4==0?0xd5ffed:0x38d4b8),7);
                int y=171+i*16;
                g.DrawBezier(pen,-30,y,160,y+198,236,y-112,446,y+34);
            }
            Disc(262,92,18,0xedffa9);
            Disc(87,58,5,0xedffa9);
            Disc(333,183,6,0xedffa9);
        }
        g.Flush();
        var rng=new Random(91);
        for(int y=0;y<400;y++)for(int x=0;x<400;x++)
        {
            var c=b.GetPixel(x,y);
            int k=rng.Next(-12,13);
            int V(int channel)=>Math.Min(255,Math.Max(0,channel+k));
            b.SetPixel(x,y,Color.FromArgb(V(c.R),V(c.G),V(c.B)));
        }
        return b;
    }
}
