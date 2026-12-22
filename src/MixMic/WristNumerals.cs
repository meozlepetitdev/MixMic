using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

namespace MixMic;

// The resource holds compatible cubic contours sampled from Roboto Flex and Google Sans Flex.
// Interpolate glyph points, not raster images. No OS font installation required.
internal static class WristNumerals
{
    private sealed class Glyph
    {
        internal readonly byte[] Types;
        internal readonly PointF[][] Samples = new PointF[5][];
        internal readonly float[] Advance = new float[5];
        internal Glyph(BinaryReader reader)
        {
            Types = reader.ReadBytes(reader.ReadUInt16());
            for (int i=0;i<5;i++)
            {
                Advance[i] = reader.ReadUInt16();
                var points = Samples[i] = new PointF[Types.Length];
                for(int j=0;j<points.Length;j++) points[j]=new PointF(reader.ReadInt16(),-reader.ReadInt16());
            }
        }
    }

    internal static readonly string[] Names={"Roboto Flex","Google Sans","Sans Round","Roboto Cond."};
    private static readonly Glyph[] glyphs = new Glyph[44];
    [ThreadStatic] private static PointF[][] work;
    static WristNumerals()
    {
        using var stream = typeof(WristNumerals).Assembly.GetManifestResourceStream("Material.Clock.bin");
        using var reader = new BinaryReader(stream);
        for(int i=0;i<glyphs.Length;i++) glyphs[i]=new Glyph(reader);
    }

    // Fixed slots prevent a jump when the minute changes. Scale is uniform on both axes.
    internal static void Draw(Graphics g, string value, float x, float y, float em, float axis, Color ink, Color separator,int style=-1)
    {
        int offset=11*(style<0?Settings.ClockStyle:style);
        float a = Math.Max(0,Math.Min(1,axis))*4;
        int i = Math.Min(3,(int)a);
        float blend = a-i, scale=em/2048f;
        float Width(Glyph glyph) => glyph.Advance[i]+(glyph.Advance[i+1]-glyph.Advance[i])*blend;
        float span=0;
        foreach(char c in value) span+=Width(glyphs[offset+(c==':' ? 10 : 0)]);
        if(value.Length==5 && scale*span>2.66f*em)
        {
            scale=2.66f*em/span;
            em=scale*2048;
        }
        float pos=x-.5f*scale*span;
        work ??= new PointF[glyphs.Length][];
        using var brush = new SolidBrush(ink);
        foreach (char c in value)
        {
            int id=c==':' ? 10 : c-'0';
            var glyph=glyphs[offset+id];
            float slot=Width(glyphs[offset+(id==10?10:0)]);
            float left=pos+scale*(slot-Width(glyph))*.5f;
            PointF[] src=glyph.Samples[i],dst=glyph.Samples[i+1],points=work[offset+id]??=new PointF[src.Length];
            for(int j=0;j<points.Length;j++)
            {
                points[j].X=left+(src[j].X+(dst[j].X-src[j].X)*blend)*scale;
                points[j].Y=y+em*.355f+(src[j].Y+(dst[j].Y-src[j].Y)*blend)*scale;
            }
            using var path = new GraphicsPath(points,glyph.Types,FillMode.Winding);
            brush.Color=id==10 ? separator : ink;
            g.FillPath(brush,path);
            pos+=scale*slot;
        }
    }
}
