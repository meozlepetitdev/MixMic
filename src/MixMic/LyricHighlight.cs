using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MixMic;

// Each view keeps only the geometry of the word it is painting.
internal sealed class LyricHighlight
{
	private LyricLine lastLine;
	private int lastWord;
	private SizeF lastSize;
	private float lastScale;
	private RectangleF[] completed = Array.Empty<RectangleF>();
	private RectangleF[] spans = Array.Empty<RectangleF>();
	private float width;

	public void Draw(Graphics g, LyricLine line, int word, float progress, RectangleF area, Font font,
		Color ink, Color accent, StringFormat format, float scale = 1)
	{
		if (string.IsNullOrEmpty(line?.Text)) return;
		GraphicsState state = g.Save();
		g.TranslateTransform(area.X, area.Y);
		var layout = new RectangleF(PointF.Empty, area.Size);
		using var brush = new SolidBrush(ink);
		g.DrawString(line.Text, font, brush, layout, format);
		if (line.TryWordRange(word, out int start, out int length))
		{
			if (lastLine != line || lastWord != word || lastSize != layout.Size || lastScale != scale)
			{
				using var wordFormat = new StringFormat(format);
				var current = new CharacterRange(start, length);
				wordFormat.SetMeasurableCharacterRanges(start == 0 ? new[] { current } :
					new[] { current, new CharacterRange(0, start) });
				var regions = g.MeasureCharacterRanges(line.Text, font, layout, wordFormat);
				using Region region = regions[0];
				using Region prefix = start > 0 ? regions[1] : null;
				using var identity = new Matrix();
				completed = prefix?.GetRegionScans(identity) ?? Array.Empty<RectangleF>();
				spans = region.GetRegionScans(identity);
				width = 0;
				foreach (RectangleF span in spans) width += span.Width;
				lastLine = line;
				lastWord = word;
				lastSize = layout.Size;
				lastScale = scale;
			}
			float remaining = width * Math.Min(1, progress);
			using var highlight = new GraphicsPath(FillMode.Winding);
			if (completed.Length != 0) highlight.AddRectangles(completed);
			foreach (RectangleF span in spans)
			{
				if (remaining <= 0) break;
				float slice = Math.Min(remaining, span.Width);
				highlight.AddRectangle(new RectangleF(span.X, span.Y, slice, span.Height));
				remaining -= span.Width;
			}
			if (highlight.PointCount > 0)
			{
				g.SetClip(highlight, CombineMode.Intersect);
				brush.Color = accent;
				g.DrawString(line.Text, font, brush, layout, format);
			}
		}
		g.Restore(state);
	}
}
