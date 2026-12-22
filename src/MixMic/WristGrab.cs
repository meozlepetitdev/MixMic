using System;
using System.Diagnostics;
using System.Drawing;

namespace MixMic;

internal sealed partial class WristView
{
	private uint grabSource = uint.MaxValue, grabWrist = uint.MaxValue;
	private bool gripReady;
	private long holdStart=-1;
	private int holdStep;
	private void Hold(int step)
	{
		if(holdStep!=step)hasImage=false;
		holdStep=step;
		if(step==0)holdStart=-1;
	}

	// Deliberate off-hand hold on the dial. Releasing early or losing aim
	// requires a fresh grip, so carrying an object in VRChat cannot start a drag.
	internal bool QuickGrab(int hand,uint wrist,uint other,float[] controller,float[] pointer,
		float[] local,float[] ray,float scale,float slopeX,float slopeY,bool valid,
		WristControllerState state,float[] head,long now)
	{
		if(Adjusting)return false;
		if(!valid || hand<1 || hand>2 || wrist==other || screen!=Screen.Player || Capsule ||
			Starting || Waking || IslandShown || !Pose.IsRigid(controller) || !Pose.IsRigid(pointer) ||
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
		bool trigger=(state.Buttons & (1UL<<33))!=0 || state.Trigger>.28f;
		if((state.Buttons & 4UL)==0)
		{
			bool consumed=holdStart>=0;
			Hold(0);gripReady=!trigger;
			return consumed;
		}
		if(!gripReady && holdStart<0)return false;
		gripReady=false;
		bool hit=!trigger && TargetsWatch(local,ray,scale,slopeX,slopeY);
		if(!hit)
		{
			bool consumed=holdStart>=0;
			Hold(0);
			return consumed;
		}
		if(holdStart<0){holdStart=now;Pressed=Hover="";}
		double held=(now-holdStart)/(double)Stopwatch.Frequency;
		Hold(1+(int)(Math.Min(1,held/.42)*24));
		if(held<.42)return true;
		BeginPlacement(hand);
		grabSource=other;grabWrist=wrist;gripReady=true;
		return UpdateGrab(wrist,other,controller,pointer,ray,scale,slopeX,slopeY,valid,state,head,now,local);
	}

	private bool TargetsWatch(float[] local,float[] ray,float scale,float sx,float sy)
	{
		if(ray!=null && WristPointer.Project(ray,scale,out var point,sx,sy) &&
			PillContains(WatchBounds,WatchRadius,point))return true;
		if(local==null || scale<=0)return false;
		// Same six-centimetre contact point as WristPointer, independent of the laser.
		float depth=local[11]-.06f*local[10];
		if(depth<-.035f || depth>.045f)return false;
		return PillContains(WatchBounds,WatchRadius,new PointF(
			W*(.5f+(local[3]-.06f*local[2])/(WidthMeters*scale)),
			H*(.5f-(local[7]-.06f*local[6])/(HeightMeters*scale))));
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
		bool grip = (state.Buttons & (1UL << 2)) != 0; // OpenVR k_EButton_Grip
		bool trigger = (state.Buttons & (1UL << 33)) != 0 ||
			state.Trigger >= (Alignment == WristAlignment.Scaling ? .28f : .79f);
		if (!grip)
		{
			if (!Grabbing) { gripReady = !trigger; return false; }
			ResetGrab();
			return true;
		}
		if (!Grabbing)
		{
			bool start = gripReady && !trigger && TargetsWatch(local,ray,scale,slopeX,slopeY);
			gripReady = false;
			if (!start) return false;
			beforeGrab = draftPlacement;
			Pressed = Hover = "";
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
