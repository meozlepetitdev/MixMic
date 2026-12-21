using System;
using System.Drawing;
using Vector = (double X, double Y, double Z);

namespace MixMic;

[Serializable]
internal sealed class WristPlacement
{
	public float X = 0f, Y = 0.025f, Z = 0.11f;
	public float Pitch = -75f, Yaw = 0f, Roll = 0f;
	public float Scale = 1f;
	public static WristPlacement Default => new WristPlacement();
	public WristPlacement Copy() => (WristPlacement)MemberwiseClone();
	public bool SameTransform(WristPlacement p) => p != null && X == p.X && Y == p.Y && Z == p.Z &&
		Pitch == p.Pitch && Yaw == p.Yaw && Roll == p.Roll;
	public bool Matches(WristPlacement p) => SameTransform(p) && Scale == p.Scale;
}

internal static class Pose
{
	public static readonly float[] WristFromController = RotX(-75.0, 0f, 0.025f, 0.11f);

	public static float[] RotX(double deg, float x, float y, float z)
	{
		double num = deg * Math.PI / 180.0;
		float num2 = (float)Math.Cos(num);
		float num3 = (float)Math.Sin(num);
		return new float[12]
		{
			1f,
			0f,
			0f,
			x,
			0f,
			num2,
			0f - num3,
			y,
			0f,
			num3,
			num2,
			z
		};
	}

	public static float[] Mul(float[] a, float[] b, float[] output = null)
	{
		float[] array = output ?? new float[12];
		for (int i = 0; i < 3; i++)
		{
			for (int j = 0; j < 4; j++)
			{
				array[i * 4 + j] = a[i * 4] * b[j] + a[i * 4 + 1] * b[4 + j] + a[i * 4 + 2] * b[8 + j];
			}
			array[i * 4 + 3] += a[i * 4 + 3];
		}
		return array;
	}

	public static float[] Apply(float[] m, float x, float y, float z)
	{
		return new float[3]
		{
			m[0] * x + m[1] * y + m[2] * z + m[3],
			m[4] * x + m[5] * y + m[6] * z + m[7],
			m[8] * x + m[9] * y + m[10] * z + m[11]
		};
	}

	public static float[] Inverse(float[] m, float[] output = null)
	{
		float[] array = output ?? new float[12];
		for (int i = 0; i < 3; i++)
		{
			int k = i * 4;
			array[k] = m[i];
			array[k+1] = m[4+i];
			array[k+2] = m[8+i];
			array[k+3] = -(m[i] * m[3] + m[4+i] * m[7] + m[8+i] * m[11]);
		}
		return array;
	}

	public static float[] ToPanel(float[] controller, float[] p)
	{
		return Apply(Inverse(Mul(controller, WristFromController)), p[0], p[1], p[2]);
	}

	private static float Limit(float value, float min, float max, float fallback)
	{
		return float.IsNaN(value) || float.IsInfinity(value) ? fallback : Math.Max(min, Math.Min(max, value));
	}

	public static float EffectiveScale(WristPlacement p)
	{
		return p == null ? 1f : Limit(p.Scale, 0.75f, 1.5f, 1f);
	}

	public static float[] Placement(WristPlacement p)
	{
		p = p ?? WristPlacement.Default;
		float pitch = Limit(p.Pitch, -180f, 180f, -75f);
		float yaw = Limit(p.Yaw, -180f, 180f, 0f) * (float)Math.PI / 180f;
		float roll = Limit(p.Roll, -180f, 180f, 0f) * (float)Math.PI / 180f;
		float cy = (float)Math.Cos(yaw), sy = (float)Math.Sin(yaw);
		float cr = (float)Math.Cos(roll), sr = (float)Math.Sin(roll);
		float[] ry = { cy, 0f, sy, 0f, 0f, 1f, 0f, 0f, -sy, 0f, cy, 0f };
		float[] rz = { cr, -sr, 0f, 0f, sr, cr, 0f, 0f, 0f, 0f, 1f, 0f };
		float[] m = Mul(Mul(ry, RotX(pitch, 0f, 0f, 0f)), rz);
		m[3] = Limit(p.X, -0.2f, 0.2f, 0f);
		m[7] = Limit(p.Y, -0.2f, 0.2f, 0.025f);
		m[11] = Limit(p.Z, -0.2f, 0.2f, 0.11f);
		return m;
	}

	public static bool TryFaceHead(float[] controller, float[] hmd, WristPlacement current, out WristPlacement aligned)
	{
		aligned = current;
		if (!IsRigid(controller) || !IsRigid(hmd) || current == null ||
			!IsFinite(current.X) || !IsFinite(current.Y) || !IsFinite(current.Z) || !IsFinite(current.Scale))
			return false;

		Vector center = PanelCenter(controller, Placement(current));
		// The panel's local +Z faces the viewer. Keep the saved translation and scale.
		if (!TryUnit(Difference(Column(hmd, 3), center), out Vector normal, 0.03))
			return false;
		if (!TryUnit(Cross(Column(hmd, 1), normal), out Vector horizontal, 0.05))
		{
			// Looking along the headset's up axis makes it unsuitable as the vertical reference.
			Vector hmdRight = Column(hmd, 0);
			if (!TryUnit(Cross(Cross(normal, hmdRight), normal), out horizontal))
				return false;
		}
		Vector vertical = Cross(normal, horizontal);

		// Convert the basis into controller space using the transpose of its rotation.
		Vector deviceRight = Column(controller, 0);
		Vector deviceUp = Column(controller, 1);
		Vector deviceBack = Column(controller, 2);
		double m02 = Dot(deviceRight, normal);
		double m12 = Dot(deviceUp, normal);
		double m22 = Dot(deviceBack, normal);
		double cosPitch = Math.Sqrt(m02 * m02 + m22 * m22);
		double pitch = Math.Atan2(-m12, cosPitch);
		double yaw;
		double roll;
		if (cosPitch > 0.0001)
		{
			// Inverse of Ry(yaw) * Rx(pitch) * Rz(roll), the order used by Placement.
			yaw = Math.Atan2(m02, m22);
			roll = Math.Atan2(Dot(deviceUp, horizontal), Dot(deviceUp, vertical));
		}
		else
		{
			// At a pitch of ±90° the yaw and roll are coupled. Use the equivalent zero-roll solution.
			yaw = Math.Atan2(-Dot(deviceBack, horizontal), Dot(deviceRight, horizontal));
			roll = 0;
		}

		const double degrees = 180.0 / Math.PI;
		aligned = current.Copy();
		aligned.Pitch = (float)(pitch * degrees);
		aligned.Yaw = (float)(yaw * degrees);
		aligned.Roll = (float)(roll * degrees);
		return true;
	}

	public static float ViewingDirection(float[] controller, float[] hmd, float[] placement)
	{
		if (controller == null || hmd == null || placement == null ||
			controller.Length < 12 || hmd.Length < 12 || placement.Length < 12)
			return -1f;
		// OpenVR's forward direction is local -Z.
		Vector toPanel = Difference(PanelCenter(controller, placement), Column(hmd, 3));
		if (!TryUnit(toPanel, out Vector direction) || !TryUnit(Column(hmd, 2), out Vector backwards))
			return -1f;
		return (float)Math.Max(-1.0, Math.Min(1.0, -Dot(direction, backwards)));
	}

	private static Vector PanelCenter(float[] controller, float[] placement)
	{
		Vector offset = Column(placement, 3);
		return (
			controller[0] * offset.X + controller[1] * offset.Y + controller[2] * offset.Z + controller[3],
			controller[4] * offset.X + controller[5] * offset.Y + controller[6] * offset.Z + controller[7],
			controller[8] * offset.X + controller[9] * offset.Y + controller[10] * offset.Z + controller[11]);
	}

	private static Vector Column(float[] m, int i) => (m[i], m[4 + i], m[8 + i]);

	private static Vector Difference(Vector a, Vector b) => (a.X - b.X, a.Y - b.Y, a.Z - b.Z);

	private static double Dot(Vector a, Vector b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

	private static Vector Cross(Vector a, Vector b) =>
		(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

	private static bool TryUnit(Vector value, out Vector unit, double minLength = 0.0001)
	{
		unit = default;
		double length = Math.Sqrt(Dot(value, value));
		if (!(length > minLength) || double.IsInfinity(length)) return false;
		unit = (value.X / length, value.Y / length, value.Z / length);
		return true;
	}

	private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

	internal static bool IsRigid(float[] m)
	{
		if (m == null || m.Length < 12) return false;
		for (int i = 0; i < 12; i++)
			if (!IsFinite(m[i])) return false;
		Vector x = Column(m, 0), y = Column(m, 1), z = Column(m, 2);
		const double tolerance = 0.01;
		return Math.Abs(Dot(x, x) - 1) < tolerance && Math.Abs(Dot(y, y) - 1) < tolerance &&
			Math.Abs(Dot(z, z) - 1) < tolerance && Math.Abs(Dot(x, y)) < tolerance &&
			Math.Abs(Dot(x, z)) < tolerance && Math.Abs(Dot(y, z)) < tolerance &&
			Dot(Cross(x, y), z) > 1 - tolerance;
	}

	public static float[] ToPanel(float[] controller, float[] p, float[] placement)
	{
		return Apply(Inverse(Mul(controller, placement)), p[0], p[1], p[2]);
	}

	public static PointF Pixel(float[] local)
	{
		return new PointF((local[0] / WristView.WidthMeters + 0.5f) * WristView.W, (0.5f - local[1] / WristView.HeightMeters) * WristView.H);
	}

	public static PointF Pixel(float[] local, float scale)
	{
		return new PointF((local[0] / (WristView.WidthMeters * scale) + 0.5f) * WristView.W,
			(0.5f - local[1] / (WristView.HeightMeters * scale)) * WristView.H);
	}

	public static float[] Tip(float[] other)
	{
		return Apply(other, 0f, 0f, -0.06f);
	}

	public static float Facing(float[] controller, float[] hmd, out float distance)
	{
		return Facing(controller, hmd, WristFromController, out distance);
	}

	public static float Facing(float[] controller, float[] hmd, float[] placement, out float distance, float[] output = null)
	{
		float[] array = Mul(controller, placement, output);
		float num = hmd[3] - array[3];
		float num2 = hmd[7] - array[7];
		float num3 = hmd[11] - array[11];
		distance = (float)Math.Sqrt(num * num + num2 * num2 + num3 * num3);
		if (distance < 0.0001f)
		{
			return 0f;
		}
		return (array[2] * num + array[6] * num2 + array[10] * num3) / distance;
	}
}
