using System;
using System.Diagnostics;
using System.Drawing;

namespace MixMic;

internal sealed partial class WristView
{
	private uint grabSource = uint.MaxValue, grabWrist = uint.MaxValue;
	private bool gripReady;
	private long lastAim=-1;
	private readonly float[] pressOrigin=new float[12];
	private const double ConfirmSeconds=.16;
	private long holdStart=-1;
	private int holdStep;
	private void Hold(int step)
	{
		if(holdStep!=step)hasImage=false;
		holdStep=step;
		if(step==0)holdStart=-1;
	}

	// Acquire on squeeze. The controller naturally rotates away as fingers
	// close, so keep the initial pose through the short confirmation window.
	internal bool QuickGrab(int hand,uint wrist,uint other,float[] controller,float[] pointer,
		float[] local,float[] ray,float scale,float slopeX,float slopeY,bool valid,
		WristControllerState state,float[] head,long now)
	{
		if(Adjusting)return false;
		if(!valid || hand<1 || hand>2 || wrist==other || Starting ||
			!Pose.IsRigid(controller) || !Pose.IsRigid(pointer) ||
			!Pose.IsRigid(head) || local==null || !(scale>0))
		{
			ResetGrab();
			return false;
		}
		if(other!=grabSource || wrist!=grabWrist)
		{
			ResetGrab();
			grabSource=other;grabWrist=wrist;
		}
		bool trigger=(state.Buttons & (1UL<<33))!=0 || state.Trigger>=.79f;
		if(!state.Squeezed(holdStart>=0))
		{
			bool consumed=holdStart>=0;
			Hold(0);gripReady=!trigger && !Sliding;
			if(gripReady && TargetsWatch(local,ray,scale,slopeX,slopeY))lastAim=now;
			if(!gripReady)lastAim=-1;
			return consumed;
		}
		if(holdStart<0)
		{
			if(!gripReady)return false;
			gripReady=false;
			if(trigger || Sliding || (!TargetsWatch(local,ray,scale,slopeX,slopeY) &&
				(lastAim<0 || now-lastAim>Stopwatch.Frequency*.10)))return false;
			holdStart=now;Pressed=Hover="";
			Pose.Mul(Pose.Inverse(controller,grabInverse),pointer,pressOrigin);
		}
		double held=(now-holdStart)/(double)Stopwatch.Frequency;
		Hold(1+(int)(Math.Min(1,held/ConfirmSeconds)*24));
		if(held<ConfirmSeconds)return true;
		long pressedAt=holdStart;
		FinishEntrance();
		if(Capsule)SetExpanded(true,now,true);
		BeginPlacement(hand);
		grabSource=other;grabWrist=wrist;
		BeginDrag(pressOrigin,pressedAt);
		return UpdateGrab(wrist,other,controller,pointer,ray,scale,slopeX,slopeY,valid,state,head,now,local);
	}

	private void BeginDrag(float[] origin,long now)
	{
		beforeGrab=grabBase=draftPlacement;
		Pressed=Hover="";
		Alignment=WristAlignment.Moving;
		grabSample=now;
		Array.Copy(origin,grabOrigin,12);
		Array.Copy(origin,grabRelative,12);
	}

	private bool TargetsWatch(float[] local,float[] ray,float scale,float sx,float sy)
	{
		if(ray!=null && WristPointer.Project(ray,scale,out var point,sx,sy) &&
			PillContains(WatchBounds,WatchRadius,point))return true;
		if(local==null || scale<=0)return false;
		// A hand can approach side-on. Test both the tip and the controller
		// center, leaving normal pointer/touch hit boxes unchanged.
		bool Near(float offset)
		{
			float depth=local[11]-offset*local[10];
			if(depth<-.055f || depth>.065f)return false;
			var bounds=WatchBounds;
			bounds.Inflate(.018f*W/(WidthMeters*scale),.018f*H/(HeightMeters*scale));
			return PillContains(bounds,WatchRadius,new PointF(
				W*(.5f+(local[3]-offset*local[2])/(WidthMeters*scale)),
				H*(.5f-(local[7]-offset*local[6])/(HeightMeters*scale))));
		}
		return Near(.06f) || Near(0);
	}
	private long grabSample;
	private readonly float[] grabRaw = new float[12];
	private readonly float[] grabRelative = new float[12], grabInverse = new float[12], grabOrigin = new float[12];
	private WristPlacement grabBase, beforeGrab;
	internal bool Grabbing => beforeGrab != null;

	internal void ResetGrab(bool interrupted = false)
	{
		Hold(0);
		if (Grabbing)
		{
			if (interrupted) draftPlacement = beforeGrab;
			Alignment = WristAlignment.None;
		}
		grabBase = beforeGrab = null;
		gripReady = false;
		lastAim=-1;
		grabSource = grabWrist = uint.MaxValue;
	}

	// Require a fresh grip on the face. Keep tracking off the face and
	// consume the trigger until the grip releases.
	internal bool UpdateGrab(uint wrist, uint other, float[] controller, float[] pointer,
		float[] ray, float scale, float slopeX, float slopeY, bool valid, WristControllerState state,
		float[] head, long now,float[] local=null)
	{
		if (!Adjusting || draftPlacement == null || Alignment == WristAlignment.Waiting || !valid ||
			wrist == other || !Pose.IsRigid(controller) || !Pose.IsRigid(pointer) || !Pose.IsRigid(head))
		{
			bool consumed = Grabbing;
			ResetGrab(true);
			return consumed;
		}
		if (other != grabSource || wrist != grabWrist)
		{
			ResetGrab(true);
			grabSource = other;
			grabWrist = wrist;
		}
		bool grip = state.Squeezed(Grabbing);
		bool trigger = (state.Buttons & (1UL << 33)) != 0 ||
			state.Trigger >= (Alignment == WristAlignment.Scaling ? .28f : .79f);
		if (!grip)
		{
			if (!Grabbing)
			{
				gripReady=!trigger;
				if(!gripReady)lastAim=-1;
				else if(TargetsWatch(local,ray,scale,slopeX,slopeY))lastAim=now;
				return false;
			}
			ResetGrab();
			grabSource=other;grabWrist=wrist;gripReady=!trigger;
			return true;
		}
		if (!Grabbing)
		{
			bool start = gripReady && !trigger && (TargetsWatch(local,ray,scale,slopeX,slopeY) ||
				(lastAim>=0 && now-lastAim<=Stopwatch.Frequency*.10));
			gripReady = false;
			if (!start) return false;
			Pose.Mul(Pose.Inverse(controller,grabInverse),pointer,grabRaw);
			BeginDrag(grabRaw,now);
			return true;
		}
		Pose.Mul(Pose.Inverse(controller, grabInverse), pointer, grabRaw);
		double dt = (now - grabSample) / (double)System.Diagnostics.Stopwatch.Frequency;
		grabSample = now;
		WristAlignment mode = trigger ? WristAlignment.Scaling : WristAlignment.Moving;
		if (Alignment == mode) Pose.SmoothGrip(grabRelative, grabRaw, dt);
		else Array.Copy(grabRaw, grabRelative, 12);
		if (Alignment != mode)
		{
			// Rebase on every mode change to prevent a jump after resizing.
			Alignment = mode;
			grabBase = draftPlacement;
			Array.Copy(grabRelative, grabOrigin, 12);
		}
		else if (trigger)
		{
			float travel = 0;
			for (int i = 0; i < 12; i += 4)
				travel += (grabOrigin[i + 3] - grabRelative[i + 3]) * grabOrigin[i + 2];
			var resized = grabBase.Copy();
			resized.Scale = Math.Max(.75f, Math.Min(1.5f, grabBase.Scale + travel * 3f));
			draftPlacement = resized;
		}
		else if (Pose.TryDrag(grabOrigin, grabRelative, grabBase, out var moved) &&
			Pose.Facing(controller, head, Pose.Placement(moved), out float distance) > .20f &&
			distance > .12f && distance < 1.10f)
		{
			draftPlacement = moved;
		}
		return true;
	}
}
