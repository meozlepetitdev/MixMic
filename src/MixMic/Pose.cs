using System;
using System.Drawing;

namespace MixMic;

[Serializable]
internal sealed class WristPlacement
{
	public float X = 0f, Y = 0.025f, Z = 0.11f;
	public float Pitch = -75f, Yaw = 0f, Roll = 0f;
	public float Scale = 1f;
	public static WristPlacement Default => new WristPlacement();
	public WristPlacement Copy() => (WristPlacement)MemberwiseClone();
	public bool Matches(WristPlacement p) => p != null && X == p.X && Y == p.Y && Z == p.Z &&
		Pitch == p.Pitch && Yaw == p.Yaw && Roll == p.Roll && Scale == p.Scale;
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

	public static float[] Mul(float[] a, float[] b)
	{
		float[] array = new float[12];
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

	public static float[] Inverse(float[] m)
	{
		float[] array = new float[12]
		{
			m[0],
			m[4],
			m[8],
			0f,
			m[1],
			m[5],
			m[9],
			0f,
			m[2],
			m[6],
			m[10],
			0f
		};
		for (int i = 0; i < 3; i++)
		{
			array[i * 4 + 3] = 0f - (array[i * 4] * m[3] + array[i * 4 + 1] * m[7] + array[i * 4 + 2] * m[11]);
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

	public static float Facing(float[] controller, float[] hmd, float[] placement, out float distance)
	{
		float[] array = Mul(controller, placement);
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
