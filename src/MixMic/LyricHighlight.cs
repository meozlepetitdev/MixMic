using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MixMic;

// Measure only when the word changes. The watch can repaint a smooth colour
// front using just one DrawString for the common, single-row case.
internal sealed class LyricHighlight
{
	internal static void Dots(Graphics g,float x,float y,float size,float progress,Color tint,bool reduced)
	{
		using var brush=new SolidBrush(tint);
		for(int i=0;i<3;i++)
		{
			float fill=reduced?.7f:Smooth(progress*3-i);
			float pulse=reduced?0:4*fill*(1-fill);
			float radius=size*(.68f+.25f*fill+.24f*pulse);
			brush.Color=Color.FromArgb((int)(96+159*fill),tint);
			g.FillEllipse(brush,x+i*size*3-radius,y-radius-pulse*size*.48f,2*radius,2*radius);
		}
	}

	// Glide without rebound. Tighten the response for closely spaced lines.
	internal static SpringSpec Scroll(LyricsSet set,int index)
	{
		double gap=index>=0 && index+1<set.Lines.Length ? set.Lines[index+1].Time-set.Lines[index].Time : 2;
		float frequency=(float)Math.Max(14,Math.Min(30,8/Math.Max(.1,gap)));
		return new SpringSpec(frequency*frequency,1);
	}

	// Stretch the gaps during a handoff, then settle back on the exact grid.
	internal static float Offset(float distance,float center)
	{
		float p=center-(float)Math.Floor(center);
		float pulse=4*p*(1-p);
		return distance+Math.Max(-1,Math.Min(1,distance))*.14f*pulse*pulse;
	}

	private static float Smooth(float x)
	{
		x=Math.Max(0,Math.Min(1,x));
		return x*x*(3-2*x);
	}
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
	private readonly float[] boundaries=new float[13];
	private int letters;
	internal static readonly StringFormat ResponseFormat=new StringFormat(StringFormat.GenericTypographic)
	{
		Alignment=StringAlignment.Far,LineAlignment=StringAlignment.Center,
		Trimming=StringTrimming.EllipsisWord,FormatFlags=StringFormatFlags.LineLimit
	};

	// Use a single shaped line. Only split uncomplicated, sustained runs;
	// ligatures, combining sequences and connected scripts keep their sweep.
	private void MeasureLetters(Graphics g,LyricLine line,int word,int start,int length,
		Font font,RectangleF layout,StringFormat format)
	{
		letters=0;
		var cue=line.Words[word];
		double end=cue.End>cue.Time?cue.End:word+1<line.Words.Length?line.Words[word+1].Time:line.End;
		if(end-cue.Time<.52 || length<2 || length>12 || spans.Length!=1 ||
			width<length*5 || start>0 && !char.IsWhiteSpace(line.Text[start-1]) ||
			start+length<line.Text.Length && !char.IsWhiteSpace(line.Text[start+length]))return;
		for(int j=0;j<length;j++)
		{
			char c=line.Text[start+j];
			if(!char.IsLetter(c) || c>0x024f || c=='f' && j+1<length && "fil".IndexOf(line.Text[start+j+1])>=0)return;
		}
		var ranges=new CharacterRange[length];
		for(int j=0;j<length;j++)ranges[j]=new CharacterRange(start+j,1);
		using var measure=new StringFormat(format);
		measure.SetMeasurableCharacterRanges(ranges);
		var boxes=g.MeasureCharacterRanges(line.Text,font,layout,measure);
		try
		{
			boundaries[0]=(float)Math.Round(spans[0].Left);
			for(int j=0;j<length;j++)
			{
				var box=boxes[j].GetBounds(g);
				boundaries[j+1]=(float)Math.Round(box.Right);
				if(boundaries[j+1]-boundaries[j]<2 || Math.Abs(box.Left-boundaries[j])>1.5)return;
			}
			if(Math.Abs(boundaries[length]-spans[0].Right)<1)letters=length;
		}
		finally{foreach(var box in boxes)box.Dispose();}
	}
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
		Color ink, Color accent, StringFormat format, float scale = 1, bool expressive = false,
		float defocus=0,float pulse=0)
	{
		if (string.IsNullOrEmpty(line?.Text)) return;
		if (!line.TryWordRange(word, out int start, out int length))
		{
			using var plain = new SolidBrush(ink);
			if(expressive && defocus>.15f)
			{
				// Compact three-tap filter on secondary text only. No offscreen surface.
				float blur=defocus*Math.Min(1.35f,font.Size*.038f);
				plain.Color=Color.FromArgb((int)(86*defocus),ink);
				var shifted=area;
				shifted.Offset(-blur,-blur*.48f);
				g.DrawString(line.Text,font,plain,shifted,format);
				shifted.Offset(2*blur,blur*.96f);
				g.DrawString(line.Text,font,plain,shifted,format);
				plain.Color=Color.FromArgb(255-(int)(105*defocus),ink);
			}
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
				letters=0;
				if(expressive && !directional)MeasureLetters(g,line,word,start,length,font,layout,format);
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
				DrawSweep(g, line.Text, font, format, layout, brush, accent, progress,pulse);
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
		SolidBrush baseInk, Color accent, float progress,float pulse)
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
		float radius = Math.Min(span.Height*.56f, Math.Max(4, span.Width * .37f));
		float x = Math.Max(0, Math.Min(area.Width, span.X + remaining));
		var cue=lastLine.Words[lastWord];
		double end=cue.End>cue.Time ? cue.End :
			lastWord+1<lastLine.Words.Length ? lastLine.Words[lastWord+1].Time : lastLine.End;
		float duration=end>cue.Time?(float)(end-cue.Time):.32f;
		float sustain=Smooth((duration-.24f)/.66f);
		float attack=Smooth(progress*(2.5f+3.5f*sustain));
		float release=Smooth((1-progress)*(2.1f+2.6f*sustain));
		float strength=attack*release*Math.Min(1,.48f+.52f*sustain+.2f*pulse);
		// Ease the illuminated edge all the way across the first and last glyph.
		// Adjacent syllables share the same edge at their boundary.
		if(lastWord==0 && row==0)x-=radius*(1-progress);
		if(lastWord==lastLine.Words.Length-1 && row==spans.Length-1)x+=radius*progress;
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
		float lift=Math.Min(5,span.Height*.10f)*strength;
		float edge=(float)Math.Round(span.Left),right=(float)Math.Round(span.Right);
		var box=RectangleF.FromLTRB(edge,top,right,bottom);
		g.SetClip(box,CombineMode.Exclude);
		g.DrawString(text,font,gradient,area,format);
		g.Restore(active);
		if(letters>1)
		{
			using var light=new SolidBrush(accent);
			for(int j=0;j<letters;j++)
			{
				float phase=(progress-.5f*j/(letters-1))*2;
				float wave=Smooth(phase*2)*Smooth((1-phase)*2);
				float dy=Math.Min(5.5f,span.Height*.112f)*wave*(1+.12f*pulse);
				var saved=g.Save();
				g.SetClip(RectangleF.FromLTRB(boundaries[j],top,boundaries[j+1],bottom),CombineMode.Intersect);
				g.TranslateTransform(0,-dy);
				if(wave>.08f)
				{
					light.Color=Color.FromArgb((int)(55*wave),accent);
					var ghost=area;
					ghost.Offset(0,1.8f);
					g.DrawString(text,font,light,ghost,format);
					ghost.Offset(0,-3.6f);
					g.DrawString(text,font,light,ghost,format);
				}
				g.DrawString(text,font,gradient,area,format);
				g.Restore(saved);
			}
			return;
		}
		float grow=1+.052f*strength*sustain;
		float pivot=(top+bottom)*.5f;
		g.TranslateTransform(0,pivot*(1-grow)-lift);
		g.ScaleTransform(1,grow);
		g.SetClip(box,CombineMode.Intersect);
		// A soft, local halo. No full-frame blur pass or per-frame bitmap.
		using var halo=new SolidBrush(Color.FromArgb((int)(39*strength),accent));
		var shifted=area;
		shifted.Offset(0,1.6f);
		g.DrawString(text,font,halo,shifted,format);
		if(sustain>.25f)
		{
			shifted.Offset(0,-3.2f);
			g.DrawString(text,font,halo,shifted,format);
		}
		g.DrawString(text,font,gradient,area,format);
	}
}
