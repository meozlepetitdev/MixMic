using System;

namespace MixMic;

internal sealed partial class WristView
{
	private uint grabSource = uint.MaxValue, grabWrist = uint.MaxValue;
	private bool gripReady;
	private long grabSample;
	private readonly float[] grabRaw = new float[12];
	private readonly float[] grabRelative = new float[12], grabInverse = new float[12], grabOrigin = new float[12];
	private WristPlacement grabBase, beforeGrab;
	internal bool Grabbing => beforeGrab != null;

	internal void ResetGrab(bool interrupted = false)
	{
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
		float[] head, long now)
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
			bool start = gripReady && !trigger && ray != null &&
				WristPointer.Project(ray, scale, out _, slopeX, slopeY);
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
