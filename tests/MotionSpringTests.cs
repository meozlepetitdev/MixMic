using System;
using System.Diagnostics;

namespace MixMic;

internal static class MotionSpringTests
{
	private static readonly long Start = Stopwatch.Frequency * 10L;
	private static int assertions;

	private static long At(double seconds) => Start + (long)Math.Round(seconds * Stopwatch.Frequency);

	private static void Assert(bool condition, string message)
	{
		assertions++;
		if (!condition) throw new Exception(message);
	}

	private static void Near(float actual, float expected, float tolerance, string message)
	{
		Assert(!float.IsNaN(actual) && !float.IsInfinity(actual) &&
			Math.Abs(actual - expected) <= tolerance,
			message + $" (got {actual}, expected {expected}, tolerance {tolerance})");
	}

	private static MotionSpring Begin(SpringSpec spec, float target = 1f)
	{
		var spring = new MotionSpring(0f);
		spring.Retarget(target, spec, Start);
		return spring;
	}

	private static void Interruption()
	{
		var spring = Begin(new SpringSpec(180f, 0.65f));
		spring.Advance(At(0.06));
		float position = spring.Value;
		float velocity = spring.Velocity;
		Assert(position > 0f && velocity > 0f, "spring is moving before interruption");
		spring.Retarget(-0.5f, new SpringSpec(220f, 0.8f), At(0.06));
		Near(spring.Value, position, 0.00001f, "retarget preserves position");
		Near(spring.Velocity, velocity, 0.0001f, "retarget preserves velocity");
		Near(spring.Target, -0.5f, 0.00001f, "new target recorded");
		spring.Advance(At(0.07));
		Assert(spring.Value > position, "momentum continues briefly after reversal");
	}

	private static void Damping()
	{
		var under = Begin(new SpringSpec(100f, 0.5f));
		under.Advance(At(Math.PI / (10 * Math.Sqrt(0.75))));
		Assert(under.Value > 1.05f, "underdamped spring overshoots");
		foreach (float ratio in new[] { 1f, 1.5f, 2.5f })
		{
			var spring = Begin(new SpringSpec(100f, ratio));
			float previous = 0f;
			for (int i = 1; i <= 200; i++)
			{
				spring.Advance(At(i * 0.01));
				Assert(spring.Value >= previous - 0.00001f && spring.Value <= 1.00001f,
					"critical/overdamped motion is monotone from rest");
				previous = spring.Value;
			}
		}
	}

	private static void FrameRates()
	{
		var spec = new SpringSpec(180f, 0.7f);
		var single = Begin(spec);
		single.Advance(At(0.25));
		foreach (int fps in new[] { 30, 60, 120, 144 })
		{
			var stepped = Begin(spec);
			for (int i = 1; i < fps / 4; i++) stepped.Advance(At((double)i / fps));
			stepped.Advance(At(0.25));
			Near(stepped.Value, single.Value, 0.0002f, "position independent of frame rate");
			Near(stepped.Velocity, single.Velocity, 0.001f, "velocity independent of frame rate");
		}
	}

	private static void EffectsAndRest()
	{
		SpringSpec[] effects = {
			MotionTokens.WearEffectsFast, MotionTokens.WearEffectsDefault, MotionTokens.WearEffectsSlow,
			MotionTokens.DesktopEffectsFast, MotionTokens.DesktopEffectsDefault, MotionTokens.DesktopEffectsSlow
		};
		foreach (SpringSpec spec in effects)
		{
			Assert(spec.Stiffness > 0 && spec.DampingRatio > 0, "valid effect token");
			var spring = Begin(spec);
			for (int i = 1; i <= 600; i++)
			{
				spring.Advance(At(i * 0.01));
				Assert(spring.Value >= -0.00001f && spring.Value <= 1.00001f, "effect does not overshoot from rest");
			}
			Assert(!spring.IsActive, "effect stops at threshold");
			Near(spring.Value, 1f, 0.00001f, "effect snaps to target");
			Near(spring.Velocity, 0f, 0.00001f, "effect velocity stops");
		}
	}

	private static void SnapAndJump()
	{
		var spring = Begin(MotionTokens.WearSpatialDefault, 2f);
		spring.Advance(At(0.03));
		spring.Snap(0.25f);
		Near(spring.Value, 0.25f, 0.00001f, "snap position");
		Near(spring.Target, 0.25f, 0.00001f, "snap target");
		Near(spring.Velocity, 0f, 0.00001f, "snap velocity");
		Assert(!spring.IsActive, "snap is inactive");
		spring.Advance(At(1000));
		Near(spring.Value, 0.25f, 0.00001f, "idle value holds");
		spring.Retarget(1f, MotionTokens.WearSpatialDefault, At(1000));
		spring.Advance(At(2000));
		Near(spring.Value, 1f, 0.00001f, "large time jump settles");
		Near(spring.Velocity, 0f, 0.00001f, "large time jump clears velocity");
		Assert(!spring.IsActive, "large time jump stops");
	}

	public static int Main()
	{
		try
		{
			Interruption();
			Damping();
			FrameRates();
			EffectsAndRest();
			SnapAndJump();
			Console.WriteLine($"MotionSpring: {assertions} assertions passed.");
			return 0;
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine("MotionSpring: " + ex.Message);
			return 1;
		}
	}
}
