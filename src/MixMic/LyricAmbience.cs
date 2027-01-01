using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MixMic;

// Downsample once on the Windows media worker. No full-size image filter.
internal sealed class LyricPalette
{
	internal readonly Color A,B,C;
	internal LyricPalette(Bitmap art)
	{
		using var thumbnail=new Bitmap(4,4);
		using(var canvas=Graphics.FromImage(thumbnail))
		{
			canvas.InterpolationMode=InterpolationMode.HighQualityBicubic;
			canvas.DrawImage(art,0,0,4,4);
		}
		A=thumbnail.GetPixel(1,0);
		B=thumbnail.GetPixel(3,2);
		C=thumbnail.GetPixel(1,3);
	}
}

internal sealed class LyricAmbience
{
	private readonly ColorBlend stops=new ColorBlend(3);
	internal void Paint(Graphics g,GraphicsPath path,RectangleF area,ExpressiveTheme theme,
		LyricPalette art,float center,double time,float pulse,bool still)
	{
		double phase=still ? 0 : center*.69+time*.21;
		float tide=.5f+.5f*(float)Math.Sin(phase);
		float drift=.5f+.5f*(float)Math.Cos(phase*.83);
		var a=theme.Accent;
		var b=theme.Alternate;
		if(art!=null)
		{
			a=ExpressiveTheme.Blend(a,ExpressiveTheme.Blend(art.A,art.B,tide),.76f);
			b=ExpressiveTheme.Blend(b,ExpressiveTheme.Blend(art.C,art.A,drift),.76f);
		}
		float beat=still?0:pulse;
		var colors=stops.Colors;
		colors[0]=ExpressiveTheme.Blend(theme.Background,a,.39f+.06f*beat);
		colors[1]=ExpressiveTheme.Blend(theme.Background,theme.PrimaryContainer,.12f);
		colors[2]=ExpressiveTheme.Blend(theme.Background,b,.31f+.04f*beat);
		stops.Positions[1]=.42f+.16f*drift;
		stops.Positions[2]=1;
		using var brush=new LinearGradientBrush(area,colors[0],colors[2],28+90*tide){InterpolationColors=stops};
		g.FillPath(brush,path);
	}

	internal static bool Matches(Engine engine,NowPlaying track)
	{
		string app=engine.SourceApp;
		return track?.Playing==true && (engine.SourceIsCable || string.IsNullOrEmpty(app) ||
			string.IsNullOrEmpty(track.AppId) || track.AppId.IndexOf(app,StringComparison.OrdinalIgnoreCase)>=0);
	}
}
