using System;
using System.Diagnostics;

namespace MixMic;

internal readonly struct SpringSpec
{
	public readonly float Stiffness;
	public readonly float DampingRatio;

	public SpringSpec(float stiffness, float dampingRatio)
	{
		if (!(stiffness > 0) || float.IsInfinity(stiffness))
			throw new ArgumentOutOfRangeException(nameof(stiffness));
		if (!(dampingRatio > 0) || float.IsInfinity(dampingRatio))
			throw new ArgumentOutOfRangeException(nameof(dampingRatio));
		Stiffness = stiffness;
		DampingRatio = dampingRatio;
	}
}

internal static class MotionTokens
{
	// AndroidX ExpressiveMotionTokens v41.1.19.
	public static readonly SpringSpec DesktopSpatialFast = new SpringSpec(800f, .60f);
	public static readonly SpringSpec DesktopSpatialDefault = new SpringSpec(380f, .80f);
	public static readonly SpringSpec DesktopSpatialSlow = new SpringSpec(200f, .80f);
	public static readonly SpringSpec DesktopEffectsFast = new SpringSpec(3800f, 1f);
	public static readonly SpringSpec DesktopEffectsDefault = new SpringSpec(1600f, 1f);
	public static readonly SpringSpec DesktopEffectsSlow = new SpringSpec(800f, 1f);

	// Wear Compose Material 3 uses its own response for the smaller surface.
	public static readonly SpringSpec WearSpatialFast = new SpringSpec(800f, .70f);
	public static readonly SpringSpec WearSpatialDefault = new SpringSpec(350f, .75f);
	public static readonly SpringSpec WearSpatialSlow = new SpringSpec(200f, .80f);
	public static readonly SpringSpec WearEffectsFast = new SpringSpec(1400f, 1f);
	public static readonly SpringSpec WearEffectsDefault = new SpringSpec(500f, 1f);
	public static readonly SpringSpec WearEffectsSlow = new SpringSpec(260f, 1f);
}

/// <summary>A unit-mass spring evaluated from the last retarget at a monotonic timestamp.</summary>
internal struct MotionSpring
{
	private long started;
	private long sampled;
	private SpringSpec spec;
	private double offset, speed;
	private double frequency, decay, alternate;
	private float tolerance;

	public float Value { get; private set; }
	public float Velocity { get; private set; }
	public float Target { get; private set; }
	public bool IsActive { get; private set; }

	public MotionSpring(float value)
	{
		this = default;
		Snap(value);
	}

	public void Snap(float value)
	{
		if (float.IsNaN(value) || float.IsInfinity(value))
			throw new ArgumentOutOfRangeException(nameof(value));
		Value = Target = value;
		Velocity = 0f;
		IsActive = false;
	}

	public void Retarget(float target, SpringSpec next, long now, float tolerance = 0.001f)
	{
		if (float.IsNaN(target) || float.IsInfinity(target))
			throw new ArgumentOutOfRangeException(nameof(target));
		if (!(next.Stiffness > 0) || !(next.DampingRatio > 0))
			throw new ArgumentException("A spring needs positive stiffness and damping.", nameof(next));
		if (!(tolerance > 0) || float.IsInfinity(tolerance))
			throw new ArgumentOutOfRangeException(nameof(tolerance));

		Advance(now);
		if (IsActive && Target == target && spec.Stiffness == next.Stiffness &&
			spec.DampingRatio == next.DampingRatio && this.tolerance == tolerance)
			return;

		// Moving controls carry both position and velocity into the new trajectory.
		offset = (double)Value - target;
		speed = Velocity;
		if (Math.Abs(offset) <= tolerance && Math.Abs(speed) <= tolerance * 10)
		{
			Snap(target);
			return;
		}

		Target = target;
		spec = next;
		this.tolerance = tolerance;
		frequency = Math.Sqrt(next.Stiffness);
		decay = next.DampingRatio * frequency;
		alternate = frequency * Math.Sqrt(Math.Abs(1.0 - (double)next.DampingRatio * next.DampingRatio));
		started = sampled = now;
		IsActive = true;
	}

	public void Advance(long now)
	{
		if (!IsActive || now <= sampled) return;
		sampled = now;
		double t = ((double)now - started) / Stopwatch.Frequency;
		double displacement, velocity;

		// Solve x'' + 2*zeta*omega*x' + omega^2*x = 0. The value is independent
		// of skipped frames and each call reuses the coefficients of this segment.
		if (spec.DampingRatio < .9999f)
		{
			double sin = Math.Sin(alternate * t);
			double cos = Math.Cos(alternate * t);
			double envelope = Math.Exp(-decay * t);
			double b = (speed + decay * offset) / alternate;
			double wave = offset * cos + b * sin;
			displacement = envelope * wave;
			velocity = envelope * ((-offset * sin + b * cos) * alternate - decay * wave);
		}
		else if (spec.DampingRatio > 1.0001f)
		{
			double fastRoot = -decay - alternate;
			double slowRoot = frequency * frequency / fastRoot;
			double a = (speed - fastRoot * offset) / (slowRoot - fastRoot);
			double slow = a * Math.Exp(slowRoot * t);
			double fast = (offset - a) * Math.Exp(fastRoot * t);
			displacement = slow + fast;
			velocity = slow * slowRoot + fast * fastRoot;
		}
		else
		{
			double envelope = Math.Exp(-frequency * t);
			double b = speed + frequency * offset;
			double line = offset + b * t;
			displacement = envelope * line;
			velocity = envelope * (b - frequency * line);
		}

		if (Math.Abs(displacement) <= tolerance && Math.Abs(velocity) <= tolerance * 10)
		{
			Snap(Target);
			return;
		}

		Value = Target + (float)displacement;
		Velocity = (float)velocity;
	}
}
