using System;

namespace MixMic;

internal static class WristPlacementTests
{
	private const float Tolerance = 0.0002f;
	private static int assertions;

	private static void Assert(bool condition, string message)
	{
		assertions++;
		if (!condition) throw new Exception(message);
	}

	private static void Near(float actual, float expected, string message)
	{
		Assert(Math.Abs(actual - expected) < Tolerance, $"{message} (got {actual}, expected {expected})");
	}

	private static float[] At(float x, float y, float z, float pitch = 0, float yaw = 0, float roll = 0)
	{
		float[] p = Pose.Placement(new WristPlacement { Pitch = pitch, Yaw = yaw, Roll = roll });
		p[3] = x;
		p[7] = y;
		p[11] = z;
		return p;
	}

	private static void EqualTransform(float[] actual, float[] expected, string name)
	{
		for (int i = 0; i < expected.Length; i++)
			Near(actual[i], expected[i], $"{name} element {i}");
	}

	private static WristPlacement Align(float[] controller, float[] hmd, WristPlacement current)
	{
		Assert(Pose.TryFaceHead(controller, hmd, current, out WristPlacement aligned), "valid poses can be aligned");
		Assert(aligned != current, "alignment creates an independent draft");
		Assert(aligned.X == current.X && aligned.Y == current.Y && aligned.Z == current.Z &&
			aligned.Scale == current.Scale, "alignment preserves exact translation and scale");
		float facing = Pose.Facing(controller, hmd, Pose.Placement(aligned), out float distance);
		Near(facing, 1, "panel front points at the headset");
		Assert(distance > 0.03f, "headset center is clear of the overlay");
		return aligned;
	}

	private static void HandPoses()
	{
		var current = new WristPlacement { X = 0.038f, Y = -0.02f, Z = 0.094f, Pitch = -123, Yaw = 17, Roll = 31, Scale = 1.21f };
		float[] left = At(-0.25f, 0.95f, -0.48f, -62, 18, 30);
		float[] right = At(0.26f, 0.88f, -0.53f, -67, -19, -31);
		float[] headset = At(0.01f, 1.56f, 0.06f, -22, 8, 13);
		foreach (float[] controller in new[] { left, right })
		{
			WristPlacement aligned = Align(controller, headset, current);
			float[] world = Pose.Mul(controller, Pose.Placement(aligned));
			float upDot = world[1] * headset[1] + world[5] * headset[5] + world[9] * headset[9];
			Assert(upDot > 0.3f, "panel remains upright relative to headset");
			float[] basis = Pose.ToPanel(controller, Pose.Apply(world, 0.02f, -0.018f, 0.007f), Pose.Placement(aligned));
			Near(basis[0], 0.02f, "touch transform shares the rendered horizontal basis");
			Near(basis[1], -0.018f, "touch transform shares the rendered vertical basis");
			Near(basis[2], 0.007f, "touch depth is signed toward the viewer");
		}
		Assert(current.Pitch == -123 && current.Yaw == 17 && current.Roll == 31, "realignment does not alter source");
	}

	private static void RollAndSingularities()
	{
		var current = new WristPlacement { X = 0, Y = 0, Z = 0 };
		float[] identity = At(0, 0, 0);
		float[] rolled = At(0, 0, 0.45f, roll: 120);
		float[] r = Pose.Placement(Align(identity, rolled, current));
		Near(r[1], rolled[1], "projected headset up retains its sign after a large roll");
		Near(r[5], rolled[5], "screen stays readable at 120 degrees of headset roll");

		foreach (float sign in new[] { -1f, 1f })
		{
			float[] overhead = At(0, sign * 0.42f, 0);
			WristPlacement aligned = Align(identity, overhead, current);
			Near(aligned.Pitch, -sign * 90, "pitch at vertical singularity");
			Near(aligned.Roll, 0, "singular zero-roll solution");
			float[] matrix = Pose.Placement(aligned);
			Near(matrix[0], 1, "fallback keeps headset right when the up vector is parallel to the normal");
			Align(identity, At(0.00002f, sign * 0.45f, 0.00001f, roll: 21), current);
		}
	}

	private static void ReferenceSpace()
	{
		var current = new WristPlacement { X = -0.07f, Y = 0.04f, Z = 0.1f, Scale = 0.8f };
		float[] controller = At(0.22f, 0.86f, -0.43f, -40, 35, 18);
		float[] headset = At(0, 1.5f, 0.02f, -24, 0, 9);
		float[] changeOfOrigin = At(-1.5f, 2.4f, -0.7f, -28, 54, 29);
		WristPlacement original = Align(controller, headset, current);
		WristPlacement changed = Align(Pose.Mul(changeOfOrigin, controller), Pose.Mul(changeOfOrigin, headset), current);
		EqualTransform(Pose.Placement(original), Pose.Placement(changed), "common seated or standing reference");
		Near(Pose.ViewingDirection(controller, headset, Pose.Placement(original)),
			Pose.ViewingDirection(Pose.Mul(changeOfOrigin, controller), Pose.Mul(changeOfOrigin, headset), Pose.Placement(changed)),
			"view cosine does not depend on world origin");
	}

	private static void ViewAndInvalidPoses()
	{
		var current = new WristPlacement { X = 0, Y = 0, Z = 0 };
		float[] center = Pose.Placement(current);
		float[] origin = At(0, 0, 0);
		Near(Pose.ViewingDirection(At(0, 0, -0.5f), origin, center), 1, "-Z is forward");
		Near(Pose.ViewingDirection(At(0, 0, 0.5f), origin, center), -1, "panel behind the headset");
		Near(Pose.ViewingDirection(At(0.5f, 0, 0), origin, center), 0, "perpendicular to headset forward");
		Near(Pose.ViewingDirection(At(-0.5f, 0, 0), At(0, 0, 0, yaw: 90), center), 1, "headset forward rotates with yaw");
		Near(Pose.ViewingDirection(origin, origin, center), -1, "overlapping direction is invalid");
		Near(Pose.ViewingDirection(origin, null, center), -1, "untracked headset is invalid");
		float[] reflected = At(0, 0, 0.5f);
		reflected[0] = -1;
		float[] nonFinite = At(0, 0, 0.5f);
		nonFinite[3] = float.NaN;
		foreach (float[] invalid in new[] { null, new float[8], new float[12], reflected, nonFinite, At(0, 0, 0.015f) })
		{
			Assert(!Pose.TryFaceHead(origin, invalid, current, out WristPlacement kept) && kept == current,
				"alignment refuses invalid poses and preserves the previous placement");
		}
		var differentScale = current.Copy();
		differentScale.Scale = 1.2f;
		Assert(current.SameTransform(differentScale) && !current.Matches(differentScale), "width changes do not affect native transform");
		differentScale.Z = .005f;
		Assert(!current.SameTransform(differentScale), "reference transform detects a translation");
	}

	public static int Main()
	{
		HandPoses();
		RollAndSingularities();
		ReferenceSpace();
		ViewAndInvalidPoses();
		Console.WriteLine($"Wrist placement: {assertions} assertions passed.");
		return 0;
	}
}
