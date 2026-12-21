using System.Drawing;
using System.Runtime.InteropServices;

namespace MixMic;

// Windows x64 VRControllerState_t, including the five two-float axes.
// https://github.com/ValveSoftware/openvr/blob/v1.0.17/headers/openvr_capi.h
[StructLayout(LayoutKind.Explicit, Size = 64)]
internal struct WristControllerState
{
	[FieldOffset(8)] public ulong Buttons;
	[FieldOffset(32)] public float Trigger;
}

internal sealed class WristPointer
{
	private uint source = uint.MaxValue;
	private bool ready;
	private bool touchReady;
	private bool touchSlide;

	public void Reset()
	{
		source = uint.MaxValue;
		ready = touchReady = touchSlide = false;
	}

	// Ignore an existing hold on entry, after tracking loss or when roles swap.
	private bool TriggerEdge(uint device, bool valid, WristControllerState state)
	{
		if (device != source || !valid) ready = false;
		source = device;
		if (!valid) return false;
		bool digital = (state.Buttons & (1UL << 33)) != 0;
		if (!digital && state.Trigger < .28f) ready = true;
		if (!ready || !(digital || state.Trigger >= .79f)) return false;
		ready = false;
		return true;
	}

	// The opposite controller's local -Z axis, expressed in the watch plane.
	public static bool Project(float[] local, float scale, out PointF pixel)
	{
		pixel = default;
		if (!(local[10] > .18f && local[11] > 0 && scale > 0)) return false;
		float distance = local[11] / local[10];
		if (distance > 1.15f) return false;
		float x = (local[3] - local[2] * distance) / (WristView.WidthMeters * scale);
		float y = (local[7] - local[6] * distance) / (WristView.HeightMeters * scale);
		if (!(x >= -.5f && x < .5f && y > -.5f && y <= .5f)) return false;
		pixel = new PointF((x + .5f) * WristView.W, (.5f - y) * WristView.H);
		return true;
	}

	public string Update(WristView view, uint device, float[] local, float scale,
		bool valid, WristControllerState state, out string hover)
	{
		if (source != device) { touchReady = touchSlide = false; view.EndSlide(); }
		bool click = TriggerEdge(device, valid, state);
		float[] tip = Pose.Tip(local);
		bool held = valid && ((state.Buttons & (1UL << 33)) != 0 || state.Trigger >= .28f);
		if (held) touchReady = false;
		else if (tip[2] > .02f) touchReady = true;
		bool near = tip[2] < .05f && tip[2] > -.04f;
		PointF point = near ? Pose.Pixel(tip, scale) : default;
		bool onFace = near && point.X >= 0 && point.X < WristView.W && point.Y >= 0 && point.Y < WristView.H;
		bool contact = onFace;
		if (!onFace) onFace = valid && Project(local, scale, out point);
		hover = onFace ? view.At(point) : "";
		view.CursorPoint = onFace ? new Point((int)point.X, (int)point.Y) : (Point?)null;
		if (view.Sliding)
		{
			if (touchSlide ? contact && tip[2] <= .018f : held && onFace) view.Slide(point.X);
			else view.EndSlide();
			return "";
		}
		touchSlide = false;
		if (touchReady && contact && tip[2] <= .006f && hover != "")
		{
			touchReady = false;
			touchSlide = hover == "gain";
			return hover;
		}
		return click ? hover : "";
	}
}
