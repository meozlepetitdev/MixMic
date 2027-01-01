using System.Drawing;
using System;
using System.Diagnostics;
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
	private PointF origin;
	private long began,lastSample;
	private string gesture;
	private int page;

	public void Reset()
	{
		source = uint.MaxValue;
		gesture=null;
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
		bool valid, WristControllerState state, out string hover, float[] aim = null, float slopeX = 0, float slopeY = 0,long? sample=null)
	{
		if (source != device) { gesture=null; touchReady = touchSlide = false; view.EndSlide(); }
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
		if(gesture!=null)
		{
			// A contact consumes one physical approach. Reject ray clicks, role
			// changes, tracking gaps and incidental movement onto other controls.
			hover="";
			if(!contact || held || page!=view.TouchPage)
			{
				bool tap=gesture=="dial" && depth>.018f && !held && page==view.TouchPage &&
					(sample??Stopwatch.GetTimestamp())-began<Stopwatch.Frequency*.48;
				gesture=null;
				return tap?"tools":"";
			}
			view.CursorPoint=Point.Truncate(point);
			long tick=sample??Stopwatch.GetTimestamp();
			double seconds=(tick-began)/(double)Stopwatch.Frequency;
			if(tick<lastSample || tick-lastSample>Stopwatch.Frequency*.35){gesture=null;return "";}
			lastSample=tick;
			float dx=point.X-origin.X,dy=point.Y-origin.Y;
			if(gesture=="dial" && dx*dx+dy*dy>32*32)gesture="media";
			if(seconds<0 || seconds>.96 || depth<-.022f)gesture=null;
			else if(gesture=="art" && dx*dx+dy*dy<=32*32 && seconds>=.55)
			{
				gesture=null;
				return "mini-open";
			}
			else if(seconds>=.075 && seconds<=.65)
			{
				if(gesture=="art" && dx*dx+dy*dy>32*32)gesture="media";
				if(Math.Abs(dx)>108 && Math.Abs(dx)>Math.Abs(dy)*1.8f)
				{
					string hit=view.Swipe(dx>0?1:-1,0);
					gesture=null;
					return hit;
				}
				if(Math.Abs(dy)>116 && Math.Abs(dy)>Math.Abs(dx)*1.8f)
				{
					string hit=view.Swipe(0,dy>0?1:-1);
					gesture=null;
					return hit;
				}
			}
			return "";
		}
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
		if(!held && touchReady && contact && depth<=.006f && depth>=-.022f &&
			(gesture=view.GestureAt(point,hover))!=null)
		{
			touchReady=false;
			origin=point;
			began=lastSample=sample??Stopwatch.GetTimestamp();
			page=view.TouchPage;
			return "";
		}
		if (!held && touchReady && contact && depth <= .006f && hover != "")
		{
			touchReady = false;
			touchSlide = hover == "gain" || hover == "dev-slide";
			return hover;
		}
		return click ? hover : "";
	}
}

internal sealed partial class WristView
{
	internal int TouchPage=> !Settings.WristGestures || Starting || Waking || Adjusting || Ambient ||
		Grabbing || Calibrating || IslandShown || Capsule || MiniPlayer || Sleeping || Sliding ||
		reportRows!=null ? -1 : (int)screen;

	internal string GestureAt(PointF p,string hit)
	{
		if(TouchPage<0)return null;
		if(screen==Screen.Player && Settings.Face==WatchFace.Music && MediaTile.Contains(Point.Truncate(p)))
			return p.X>=35 && p.X<135 && p.Y>=143 && p.Y<244 && media.Now!=null?"art":"media";
		if(screen==Screen.Player && Settings.Face!=WatchFace.Music && Dial.Contains(Point.Truncate(p)) && hit=="tools")
			return "dial";
		if(screen==Screen.Words && p.X>=28 && p.X<92 && p.Y>=36 && p.Y<100 && hit=="")return "art";
		if(screen!=Screen.Player && p.Y>=28 && p.Y<109 && p.X>=22 && p.X<306 && hit=="")return "back";
		return null;
	}

	internal string Swipe(int horizontal,int vertical)
	{
		if(TouchPage<0)return "";
		if(screen!=Screen.Player)return horizontal>0?"back":"";
		if(vertical!=0)return vertical<0?"tools":"batteries";
		var song=media.Now;
		if(horizontal<0 && song?.CanNext==true)return "next";
		if(horizontal>0 && song?.CanPrevious==true)return "prev";
		return "";
	}
}
