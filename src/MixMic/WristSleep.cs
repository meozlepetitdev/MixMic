using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace MixMic;

// HMD local up dotted with world up. Yaw alone cannot trigger rest.
internal sealed class WristSleepDetector
{
    long since = -1, last = -1;
    bool dismissed;
    internal bool Active { get; private set; }

    internal void Dismiss()
    {
        dismissed = true;
        Active = false;
        since = -1;
    }

    internal bool Step(float[] head, long now, bool enabled)
    {
        if (!enabled)
        {
            since = last = -1;
            dismissed = Active = false;
            return false;
        }
        if (now < last || now - last > 2 * Stopwatch.Frequency) since = -1;
        last = now;
        bool returning = Active || dismissed;
        if (!Pose.IsRigid(head) || (returning ? head[5] < .70f : head[5] > .47f))
        {
            since = -1;
            return Active;
        }
        if (since < 0) since = now;
        if (now - since >= (returning ? 1 : 45) * Stopwatch.Frequency)
        {
            Active = !returning;
            dismissed = false;
            since = -1;
        }
        return Active;
    }
}

internal sealed partial class WristView
{
    readonly WristSleepDetector sleep = new();
    static readonly RectangleF SleepBounds = new(20,215,376,210);
    long sleepMinute = -1;
    internal bool Sleeping => sleep.Active;

    internal void UpdateSleep(float[] head, long now, bool connected = true)
    {
        bool previous = Sleeping;
        sleep.Step(head,now, connected && Settings.SleepMode && Settings.Wrist != 0 && !Adjusting && !Grabbing && !Calibrating);
        if (Inbox != null) Inbox.Sleeping = Sleeping;
        if (previous == Sleeping) return;
        hasImage = false;
        sleepMinute = -1;
        if (Sleeping)
        {
            EndSlide();
            FinishEntrance();
            SetExpanded(true,now,true);
        }
    }

    bool DrawSleeping(DateTime time)
    {
        long minute = time.Ticks / TimeSpan.TicksPerMinute;
        if (sleepMinute == minute && lastCursor == CursorPoint) return false;
        using var g = Graphics.FromImage(Image);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);
        MaterialPaint.Fill(g,SleepBounds,74,74,Color.Black);
        var ink = Color.FromArgb(174,184,212);
        var muted = Color.FromArgb(128,142,177);
        using var moon = new SolidBrush(muted);
        g.FillEllipse(moon,193,235,30,30);
        g.FillEllipse(Brushes.Black,202,229,27,27);
        WristNumerals.Draw(g,time.ToString("HH':'mm",CultureInfo.InvariantCulture),208,318,84,.25f,ink,muted);
        Label(g,L.T("Toucher pour réveiller","Tap to wake"),19,2,muted,new RectangleF(20,365,376,38),Center);
        if (CursorPoint is Point p) g.FillEllipse(Brushes.White,p.X-5,p.Y-5,10,10);
        lastCursor = CursorPoint;
        sleepMinute = minute;
        hasImage = false;
        return true;
    }
}
