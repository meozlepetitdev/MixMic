using System;

namespace MixMic;

// 48 kHz stereo in/out, owned by a single microphone capture. One shared pitch
// track keeps the two channels phase-aligned. No allocations in Process.
// See docs/VOICE.md for the analysis and synthesis references.
internal sealed class VoiceChanger
{
	internal const int DelayFrames = 768;
	internal const int DelayMs = DelayFrames / 48;
	private const int Mask = 4095, AnalysisHop = 192, Decimation = 8;
	private const int Window = 84, MaxLag = 84, MinLag = 15; // 71–400 Hz at 6 kHz
	private readonly float[] left = new float[Mask + 1], right = new float[Mask + 1];
	private readonly float[] analysis = new float[256], frame = new float[Window + MaxLag + 2];
	private readonly float[] difference = new float[MaxLag + 2];
	private int write, decimated, pending;
	private float low, lower, dc, sum;
	private float period, rate, displacement, jump, wet;
	private int spliceLength, spliceAt, confidence;
	private float bodyL, bodyR, presenceL, presenceR, colour;
	private bool pitched;
	private int ramp;
	private bool active;

	public void Reset()
	{
		if (!active) return;
		active = false;
		Array.Clear(left, 0, left.Length);
		Array.Clear(right, 0, right.Length);
		Array.Clear(analysis, 0, analysis.Length);
		write = decimated = pending = ramp = 0;
		low = lower = dc = sum = period = 0;
		rate = displacement = jump = wet = 0;
		spliceLength = spliceAt = confidence = 0;
		bodyL = bodyR = presenceL = presenceR = colour = 0;
		pitched = false;
	}

	// One continuous read head for voiced speech. Only splice when the read
	// position has drifted by about half a cycle. Keep breath and consonants dry.
	public void Process(float[] stereo, int count, int pitch, int timbre)
	{
		if (pitch == 0 && timbre == 0) { Reset(); return; }
		if (active && pitched != (pitch != 0)) Reset();
		active = true;
		pitched = pitch != 0;
		float targetRate = (float)Math.Pow(2, Math.Max(-40, Math.Min(40, pitch)) / 120.0) - 1;
		float tone = Math.Max(-8, Math.Min(8, timbre)) * .125f;
		for (int i = 0; i < count; i += 2)
		{
			float l = stereo[i], r = stereo[i+1];
			if (!(l >= -16 && l <= 16)) l = 0;
			if (!(r >= -16 && r <= 16)) r = 0;
			if (l == 0 && r == 0 && Math.Abs(bodyL) + Math.Abs(bodyR) + Math.Abs(presenceL) + Math.Abs(presenceR) < 1e-19f)
				bodyL = bodyR = presenceL = presenceR = 0;
			if (!pitched)
			{
				Shape(ref l, ref r, tone);
				stereo[i] = l;
				stereo[i+1] = r;
				continue;
			}
			left[write] = l;
			right[write] = r;
			// Remove DC and low-pass before decimating the analysis signal only.
			float mono = .5f * (l + r);
			dc += .006f * (mono - dc);
			low += .27f * (mono - dc - low);
			lower += .27f * (low - lower);
			sum += lower;
			if ((write & (Decimation - 1)) == Decimation - 1)
			{
				analysis[decimated] = sum / Decimation;
				decimated = (decimated + 1) & 255;
				sum = 0;
			}
			if (++pending == AnalysisHop)
			{
				pending = 0;
				// Avoid slow denormal arithmetic during long pauses.
				if (Math.Abs(dc) + Math.Abs(low) + Math.Abs(lower) < 1e-20f)
					dc = low = lower = 0;
				Analyse();
			}
			int t = (write - DelayFrames) & Mask;
			float a = left[t], b = right[t];
			bool voiced = confidence > 0;
			if (voiced)
				rate = wet == 0 ? targetRate : rate + .004f * (targetRate - rate);
			if (voiced || wet > 0)
			{
				// Do not sustain a dry/wet blend: drifting copies of a vowel
				// create comb filtering. Use a short edge only at voicing changes.
				wet = voiced ? Math.Min(1, wet + 1f/96) : Math.Max(0, wet - 1f/72);
				if (spliceLength == 0 && voiced && displacement * rate > 0 &&
					Math.Abs(displacement) >= .42f * period)
					BeginSplice(t);
				float p = t + displacement;
				float x = Read(left, p), y = Read(right, p);
				if (spliceLength != 0)
				{
					float u = ++spliceAt / (float)spliceLength;
					u *= u * (3 - 2 * u);
					x += u * (Read(left, p + jump) - x);
					y += u * (Read(right, p + jump) - y);
					if (spliceAt == spliceLength)
					{
						displacement += jump;
						spliceLength = 0;
					}
				}
				a += wet * (x - a);
				b += wet * (y - b);
				displacement += rate;
				if (wet == 0)
				{
					displacement = rate = 0;
					spliceLength = 0;
				}
			}
			if (Math.Abs(colour) < 1e-12f) colour = 0;
			Shape(ref a, ref b, tone * wet);

			// Fade in after priming. Do not send unmodified microphone samples
			// while waiting for the first processed block.
			if (ramp < DelayFrames + 144)
			{
				float gain = Math.Max(0, ramp++ - DelayFrames) / 144f;
				a *= gain;
				b *= gain;
			}
			stereo[i] = a;
			stereo[i+1] = b;
			write = (write + 1) & Mask;
		}
	}

	// Broad, gentle tone shaping. No pitch estimation or delayed duplicate
	// when the pitch knob is centered. Both shelves share the same control.
	private void Shape(ref float l, ref float r, float tone)
	{
		colour += .003f * (tone - colour);
		bodyL += .048f * (l - bodyL);
		bodyR += .048f * (r - bodyR);
		presenceL += .28f * (l - presenceL);
		presenceR += .28f * (r - presenceR);
		l += colour * (.32f * (presenceL - bodyL) - .16f * bodyL);
		r += colour * (.32f * (presenceR - bodyR) - .16f * bodyR);
	}

	// Cubic interpolation keeps high harmonics consistent across fractional delays.
	private static float Read(float[] buffer, float x)
	{
		int i = (int)Math.Floor(x);
		float f = x - i;
		float a = buffer[(i-1) & Mask], b = buffer[i & Mask];
		float c = buffer[(i+1) & Mask], d = buffer[(i+2) & Mask];
		return b + .5f * f * (c-a + f * (2*a - 5*b + 4*c - d + f * (3*(b-c) + d-a)));
	}

	private void BeginSplice(int t)
	{
		// Choose a nearby cycle by stereo waveform similarity. Coarse search
		// first, then refine within a few samples at the original rate.
		int direction = displacement > 0 ? -1 : 1;
		int expected = (int)(period + .5f);
		int radius = Math.Min(48, expected / 10);
		int origin = t + (int)Math.Round(displacement);
		// Cap the comparison window so it never examines samples beyond
		// the captured 16 ms look-ahead, even on a sudden drop in pitch.
		int furthest = Math.Max(0, direction * (expected + radius + 5));
		int available = DelayFrames - (int)Math.Ceiling(displacement) - furthest - 3;
		int width = Math.Min(available, Math.Min(264, expected * 3 / 4));
		if (width < 48) return;
		int best = expected;
		float score = -2;
		for (int k = expected - radius; k <= expected + radius; k += 4)
		{
			float v = Similarity(origin, direction * k, width, 4);
			if (v > score) { best = k; score = v; }
		}
		int centre = best;
		score = -2;
		for (int k = centre - 4; k <= centre + 4; k++)
		{
			float v = Similarity(origin, direction * k, width, 2);
			if (v > score) { best = k; score = v; }
		}
		float before = Similarity(origin, direction * (best - 1), width, 2);
		float after = Similarity(origin, direction * (best + 1), width, 2);
		float curvature = 2*score - before - after;
		float fraction = curvature > 1e-6f ? .5f * (after - before) / curvature : 0;
		jump = direction * (best + Math.Max(-.5f, Math.Min(.5f, fraction)));
		spliceLength = Math.Max(32, (int)(width / (1 + rate)));
		spliceAt = 0;
	}

	private float Similarity(int origin, int shift, int width, int step)
	{
		float xy = 0, power = 1e-12f;
		for (int i = 0; i < width; i += step)
		{
			int a = (origin + i) & Mask, b = (origin + i + shift) & Mask;
			float x = left[a] + right[a], y = left[b] + right[b];
			xy += x * y;
			power += x*x + y*y;
		}
		return 2 * xy / power;
	}

	private void Analyse()
	{
		for (int i = 0; i < frame.Length; i++)
			frame[i] = analysis[(decimated - frame.Length + i) & 255];
		float power = 0;
		for (int i = 0; i < Window; i++)
		{
			float v = frame[i + MaxLag / 2];
			power += v * v;
		}
		if (confidence > 0) confidence--;
		if (power < Window * .00000025f) { confidence = 0; return; }

		// YIN-style cumulative mean normalized difference. Center each
		// comparison on the samples that will be played during the next hop.
		float total = 0;
		int best = MinLag;
		for (int lag = 1; lag <= MaxLag + 1; lag++)
		{
			int start = (MaxLag + 1 - lag) / 2;
			float d = 0;
			for (int i = start; i < start + Window; i++)
			{
				float v = frame[i] - frame[i + lag];
				d += v * v;
			}
			total += d;
			difference[lag] = total > 1e-12f ? d * lag / total : 1;
			if (lag <= MinLag) continue;
			int k = lag - 1;
			if (difference[k] < difference[best]) best = k;
			if (difference[k] < .16f && difference[k] <= difference[k-1] && difference[k] <= difference[lag])
			{
				best = k;
				break;
			}
		}
		float score = difference[best];
		if (score >= (wet > 0 ? .34f : .25f)) return;
		float l = difference[best - 1], r = difference[best + 1];
		float curvature = l + r - 2 * score;
		float shift = curvature > 1e-6f ? .5f * (l - r) / curvature : 0;
		float estimate = Decimation * (best + Math.Max(-.5f, Math.Min(.5f, shift)));
		if (wet > 0 && Math.Abs(estimate - period) > period * .24f) return;
		period = wet > 0 ? period + .65f * (estimate - period) : estimate;
		confidence = 2;
	}
}
