using System;
using System.Drawing;

namespace MixMic;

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

	public static PointF Pixel(float[] local)
	{
		return new PointF((local[0] / WristView.WidthMeters + 0.5f) * WristView.W, (0.5f - local[1] / WristView.HeightMeters) * WristView.H);
	}

	public static float[] Tip(float[] other)
	{
		return Apply(other, 0f, 0f, -0.06f);
	}

	public static float Facing(float[] controller, float[] hmd, out float distance)
	{
		float[] array = Mul(controller, WristFromController);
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
