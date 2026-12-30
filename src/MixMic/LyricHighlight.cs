using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MixMic;

// Measure only when the word changes. The watch can repaint a smooth colour
// front using just one DrawString for the common, single-row case.
internal sealed class LyricHighlight
{
	private LyricLine lastLine;
	private int lastWord;
	private SizeF lastSize;
	private float lastScale;
	private Font lastFont;
	private StringFormat lastFormat;
	private bool lastExpressive;
	private bool reverse;
	private readonly ColorBlend sweep = new ColorBlend(5);
	private RectangleF[] completed = Array.Empty<RectangleF>();
	private RectangleF[] spans = Array.Empty<RectangleF>();
	private float width;
	private readonly (LyricLine Line,int Width,int Height,float Scale,int Size)[] fitCache =
		new (LyricLine,int,int,float,int)[10];
	private int fitIndex;

	// Size against the actual wrap width, once per visible line, not per animation frame.
	internal int Fit(Graphics g,LyricLine line,int w,int h,int high,int low,StringFormat format,float scale=1)
	{
		foreach(var item in fitCache)
			if(item.Line==line && item.Width==w && item.Height==h && item.Scale==scale)return item.Size;
		int size=high;
		for(;size>low;size-=2)
		{
			g.MeasureString(line.Text,Panel.GetFont(size,2),new SizeF(w,h),format,out int fitted,out _);
			if(fitted>=line.Text.Length)break;
		}
		fitCache[fitIndex]=(line,w,h,scale,size);
		fitIndex=(fitIndex+1)%fitCache.Length;
		return size;
	}

	public void Draw(Graphics g, LyricLine line, int word, float progress, RectangleF area, Font font,
		Color ink, Color accent, StringFormat format, float scale = 1, bool expressive = false)
	{
		if (string.IsNullOrEmpty(line?.Text)) return;
		if (!line.TryWordRange(word, out int start, out int length))
		{
			using var plain = new SolidBrush(ink);
			g.DrawString(line.Text, font, plain, area, format);
			return;
		}
		GraphicsState state = g.Save();
		g.TranslateTransform(area.X, area.Y);
		var layout = new RectangleF(PointF.Empty, area.Size);
		using var brush = new SolidBrush(ink);
		try
		{
			if (lastLine != line || lastWord != word || lastSize != layout.Size || lastScale != scale ||
				lastFont != font || lastFormat != format || lastExpressive != expressive)
			{
				bool directional = false;
				reverse = false;
				foreach (char c in line.Text)
					if (c >= '\u0590' && c <= '\u08ff') { directional = true; break; }
				if (directional) reverse = line.Text[start] >= '\u0590' && line.Text[start] <= '\u08ff';
				using var wordFormat = new StringFormat(format);
				var current = new CharacterRange(start, length);
				bool prefixNeeded = start > 0 && (!expressive || directional);
				wordFormat.SetMeasurableCharacterRanges(!prefixNeeded ? new[] { current } :
					new[] { current, new CharacterRange(0, start) });
				var regions = g.MeasureCharacterRanges(line.Text, font, layout, wordFormat);
				using Region region = regions[0];
				using Region prefix = prefixNeeded ? regions[1] : null;
				using var identity = new Matrix();
				completed = prefix?.GetRegionScans(identity) ?? Array.Empty<RectangleF>();
				spans = region.GetRegionScans(identity);
				width = 0;
				foreach (RectangleF span in spans) width += span.Width;
				lastLine = line;
				lastWord = word;
				lastSize = layout.Size;
				lastScale = scale;
				lastFont = font;
				lastFormat = format;
				lastExpressive = expressive;
			}
			progress = Math.Max(0, Math.Min(1, progress));
			if (expressive && !reverse && completed.Length == 0 && spans.Length > 0 && width > 0)
			{
				DrawSweep(g, line.Text, font, format, layout, brush, accent, progress);
				return;
			}
			g.DrawString(line.Text, font, brush, layout, format);
			float remaining = width * Math.Min(1, progress);
			using var highlight = new GraphicsPath(FillMode.Winding);
			if (completed.Length != 0) highlight.AddRectangles(completed);
			foreach (RectangleF span in spans)
			{
				if (remaining <= 0) break;
				float slice = Math.Min(remaining, span.Width);
				highlight.AddRectangle(new RectangleF(reverse ? span.Right - slice : span.X, span.Y, slice, span.Height));
				remaining -= span.Width;
			}
			if (highlight.PointCount > 0)
			{
				g.SetClip(highlight, CombineMode.Intersect);
				brush.Color = accent;
				g.DrawString(line.Text, font, brush, layout, format);
			}
		}
		finally { g.Restore(state); }
	}

	private void DrawSweep(Graphics g, string text, Font font, StringFormat format, RectangleF area,
		SolidBrush baseInk, Color accent, float progress)
	{
		// Traverse wrapped syllables in reading order. Never let the colour
		// front sweep through text on a different row at the same x coordinate.
		float remaining = progress * width;
		int row = 0;
		while (row + 1 < spans.Length && remaining > spans[row].Width)
			remaining -= spans[row++].Width;
		RectangleF span = spans[row];
		float top = Math.Max(0, (float)Math.Round(span.Top));
		float bottom = Math.Min(area.Height, (float)Math.Round(span.Bottom));
		float radius = Math.Min(19, Math.Max(4, span.Width * .29f));
		float x = Math.Max(0, Math.Min(area.Width, span.X + remaining));
		float strength = 4 * progress * (1 - progress);
		// Ease the illuminated edge all the way across the first and last glyph.
		x+=radius*(2*progress-1);
		float margin = radius*2 + 1;
		float range = area.Width + 2 * margin;
		var positions = sweep.Positions;
		positions[0] = 0;
		positions[1] = (x - radius + margin) / range;
		positions[2] = (x + margin) / range;
		positions[3] = (x + radius + margin) / range;
		positions[4] = 1;
		var colors = sweep.Colors;
		colors[0] = colors[1] = accent;
		colors[2] = ExpressiveTheme.Blend(ExpressiveTheme.Blend(accent, baseInk.Color, .5f),
			Color.White, strength);
		colors[3] = colors[4] = baseInk.Color;
		using var gradient = new LinearGradientBrush(new PointF(-margin, 0), new PointF(area.Width + margin, 0),
			accent, baseInk.Color) { InterpolationColors = sweep };
		if (top > span.Height * .65f || row > 0)
		{
			var upper = g.Save();
			g.SetClip(new RectangleF(0, 0, area.Width, top), CombineMode.Intersect);
			using var done = new SolidBrush(accent);
			g.DrawString(text, font, done, area, format);
			g.Restore(upper);
		}
		if (area.Height - bottom > span.Height * .65f || row + 1 < spans.Length)
		{
			var lower = g.Save();
			g.SetClip(new RectangleF(0, bottom, area.Width, area.Height - bottom), CombineMode.Intersect);
			g.DrawString(text, font, baseInk, area, format);
			g.Restore(lower);
		}
		if(bottom<=top)return;
		var active=g.Save();
		g.SetClip(new RectangleF(0, top, area.Width, bottom - top), CombineMode.Intersect);
		// Keep shaping and kerning from the full line, lifting only the sung word.
		// Leave joined syllables, RTL runs and wrapped words intact.
		bool whole=spans.Length==1 && span.Width>6 && lastLine.TryWordRange(lastWord,out int start,out int length) &&
			(start==0 || char.IsWhiteSpace(text[start-1])) &&
			(start+length==text.Length || char.IsWhiteSpace(text[start+length]));
		if(!whole || strength<.025f)
		{
			g.DrawString(text,font,gradient,area,format);
			g.Restore(active);
			return;
		}
		float lift=Math.Min(4,span.Height*.085f)*strength;
		float edge=(float)Math.Round(span.Left),right=(float)Math.Round(span.Right);
		var box=RectangleF.FromLTRB(edge,top,right,bottom);
		g.SetClip(box,CombineMode.Exclude);
		g.DrawString(text,font,gradient,area,format);
		g.Restore(active);
		g.TranslateTransform(0,-lift);
		g.SetClip(box,CombineMode.Intersect);
		// A soft, local halo. No full-frame blur pass or per-frame bitmap.
		using var halo=new SolidBrush(Color.FromArgb((int)(51*strength),accent));
		var shifted=area;
		shifted.Offset(0,1.35f);
		g.DrawString(text,font,halo,shifted,format);
		g.DrawString(text,font,gradient,area,format);
	}
}
