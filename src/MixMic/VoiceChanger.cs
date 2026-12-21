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
	private float period, targetWeight, weight;
	private float offset, nextOffset, hop, elapsed, slope, nextSlope;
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
		low = lower = dc = sum = period = targetWeight = weight = 0;
		offset = nextOffset = hop = elapsed = slope = nextSlope = 0;
	}

	// Pitch in tenths of a semitone. Resonance shifts the vocal envelope by
	// changing playback speed inside each grain, independently of grain spacing.
	public void Process(float[] stereo, int count, int pitch, int resonance)
	{
		if (pitch == 0 && resonance == 0) { Reset(); return; }
		active = true;
		float ratio = (float)Math.Pow(2, Math.Max(-40, Math.Min(40, pitch)) / 120.0);
		float stretch = Math.Max(-8, Math.Min(8, resonance)) * .01f;
		for (int i = 0; i < count; i += 2)
		{
			float l = stereo[i], r = stereo[i+1];
			if (!(l >= -16 && l <= 16)) l = 0;
			if (!(r >= -16 && r <= 16)) r = 0;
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
			weight += Math.Max(-1f / 144, Math.Min(1f / 240, targetWeight - weight));
			if (weight > 0 && period > 0)
			{
				if (hop == 0)
				{
					// Anchor the first grain at a nearby peak in the dry speech.
					float peak = 0;
					int centre = 0;
					for (int k = -(int)(period / 2); k <= (int)(period / 2); k += 2)
					{
						int j = (t + k) & Mask;
						float value = Math.Abs(left[j] + right[j]);
						if (value > peak) { peak = value; centre = k; }
					}
					elapsed = -centre;
					hop = period / ratio;
					if (elapsed < 0) elapsed += hop;
					offset = nextOffset = 0;
					slope = nextSlope = stretch;
					if (centre > 0) offset = hop - period;
					else nextOffset = period - hop;
				}
				if (elapsed >= hop)
				{
					elapsed -= hop;
					offset = nextOffset;
					slope = nextSlope;
					hop = period / ratio;
					// Pick the closest source pulse to the next output pulse.
					float delta = offset - hop;
					nextOffset = delta - period * (float)Math.Floor(delta / period + .5f);
					nextSlope = stretch;
				}
				float u = Math.Min(1, elapsed / hop);
				float blend = u * u * (3 - 2 * u);
				float p = t + offset + elapsed * slope;
				float q = t + nextOffset + (elapsed - hop) * nextSlope;
				float al = Read(left, p), ar = Read(right, p);
				a += weight * (al + blend * (Read(left, q) - al) - a);
				b += weight * (ar + blend * (Read(right, q) - ar) - b);
				elapsed++;
			}
			else hop = 0;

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

	private static float Read(float[] buffer, float x)
	{
		x += Mask + 1;
		int i = (int)x;
		float sample = buffer[i & Mask];
		return sample + (x - i) * (buffer[(i + 1) & Mask] - sample);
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
		targetWeight = 0;
		if (power < Window * .00000025f) return;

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
		if (score >= .32f) return;
		float l = difference[best - 1], r = difference[best + 1];
		float curvature = l + r - 2 * score;
		float shift = curvature > 1e-6f ? .5f * (l - r) / curvature : 0;
		float estimate = Decimation * (best + Math.Max(-.5f, Math.Min(.5f, shift)));
		if (weight > 0 && Math.Abs(estimate - period) > period * .24f) return;
		period = weight > 0 ? period + .65f * (estimate - period) : estimate;
		targetWeight = Math.Min(1, (.32f - score) / .16f);
	}
}
