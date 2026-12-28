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
	[FieldOffset(40)] public float GripPressure;

	// Legacy OpenVR exposes squeeze on axis 2 on Touch. Vr clears this
	// field for drivers where that axis is a stick, pad or unspecified.
	internal bool Squeezed(bool latch) => (Buttons & 4UL)!=0 ||
		(GripPressure <= 1.01f && GripPressure >= (latch ? .28f : .63f));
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
	public static bool Project(float[] local, float scale, out PointF pixel, float slopeX = 0, float slopeY = 0)
	{
		pixel = default;
		float z = local[10] - slopeX * local[8] - slopeY * local[9];
		if (!(z > .18f && local[11] > 0 && scale > 0)) return false;
		float distance = local[11] / z;
		if (distance > 1.15f) return false;
		float x = (local[3] - (local[2] - slopeX * local[0] - slopeY * local[1]) * distance) / (WristView.WidthMeters * scale);
		float y = (local[7] - (local[6] - slopeX * local[4] - slopeY * local[5]) * distance) / (WristView.HeightMeters * scale);
		if (!(x >= -.5f && x < .5f && y > -.5f && y <= .5f)) return false;
		pixel = new PointF((x + .5f) * WristView.W, (.5f - y) * WristView.H);
		return true;
	}

	public string Update(WristView view, uint device, float[] local, float scale,
		bool valid, WristControllerState state, out string hover, float[] aim = null, float slopeX = 0, float slopeY = 0)
	{
		if (source != device) { touchReady = touchSlide = false; view.EndSlide(); }
		bool click = TriggerEdge(device, valid, state);
		float depth = local[11] - .06f * local[10];
		bool held = valid && ((state.Buttons & (1UL << 33)) != 0 || state.Trigger >= .28f);
		if (held) touchReady = false;
		else if (depth > .02f) touchReady = true;
		// Keep the physical contact point separate from the optical ray.
		bool near = depth <= .018f && depth > -.04f;
		PointF point = near ? new PointF(
			(.5f + (local[3] - .06f * local[2]) / (WristView.WidthMeters * scale)) * WristView.W,
			(.5f - (local[7] - .06f * local[6]) / (WristView.HeightMeters * scale)) * WristView.H) : default;
		bool contact = near && point.X >= 0 && point.X < WristView.W && point.Y >= 0 && point.Y < WristView.H;
		bool onFace = contact && (touchSlide || (!held && depth <= .006f));
		if (!onFace) onFace = valid && Project(aim ?? local, scale, out point, slopeX, slopeY);
		hover = onFace ? view.At(point) : "";
		view.CursorPoint = onFace ? new Point((int)point.X, (int)point.Y) : (Point?)null;
		if (view.Sliding)
		{
			if (touchSlide ? contact && depth <= .018f : held && onFace) view.Slide(point.X);
			else view.EndSlide();
			return "";
		}
		touchSlide = false;
		if (!held && touchReady && contact && depth <= .006f && hover != "")
		{
			touchReady = false;
			touchSlide = hover == "gain" || hover == "dev-slide";
			return hover;
		}
		return click ? hover : "";
	}
}
