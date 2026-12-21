using System;
using System.Drawing;

namespace MixMic;

// Residual direction in the controller tip's local frame. Unlike a pixel
// offset, this follows changes to wrist width, orientation and distance.
internal sealed class WristAim
{
	public float X { get; private set; }
	public float Y { get; private set; }
	private float meanX, meanY;
	private int samples;

	public void Reset()
	{
		X = Y = meanX = meanY = 0;
		samples = 0;
	}

	public void Observe(float[] ray, PointF p, float scale)
	{
		if (!(scale > 0 && p.X >= 0 && p.X < WristView.W && p.Y >= 0 && p.Y < WristView.H && ray[10] > .25f)) return;
		float dx = (p.X / WristView.W - .5f) * WristView.WidthMeters * scale - ray[3];
		float dy = (.5f - p.Y / WristView.H) * WristView.HeightMeters * scale - ray[7];
		float dz = -ray[11];
		float distance = -(dx * ray[2] + dy * ray[6] + dz * ray[10]);
		if (!(distance > .10f && distance < 1.15f)) return;
		float x = (dx * ray[0] + dy * ray[4] + dz * ray[8]) / distance;
		float y = (dx * ray[1] + dy * ray[5] + dz * ray[9]) / distance;
		if (!(x*x + y*y < .0225f)) return;
		if (Math.Abs(x - meanX) > .005f || Math.Abs(y - meanY) > .005f) samples = 0;
		samples = Math.Min(16, samples + 1);
		meanX += (x - meanX) / samples;
		meanY += (y - meanY) / samples;
		if (samples >= 4) { X = meanX; Y = meanY; }
	}
}
