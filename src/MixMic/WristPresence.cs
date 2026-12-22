using System;
using System.Diagnostics;

namespace MixMic;

// The headset direction is a proxy for attention, independent of eye tracking.
internal sealed class WristPresence
{
    private long lastValid, changed;
    private bool candidate;
    internal bool Visible { get; private set; }

    internal void Reset()
    {
        candidate = Visible = false;
        lastValid = changed = 0;
    }

    internal bool InView(float front, float gaze, float distance, float drop, bool smart)
    {
        if (!smart)
            return front > (Visible ? .33f : .48f) && gaze > (Visible ? 0f : .18f)
                && distance < (Visible ? 1.05f : .92f);
        return front > (Visible ? .32f : .55f) && gaze > (Visible ? .59f : .79f)
            && distance > (Visible ? .075f : .115f) && distance < (Visible ? 1.02f : .85f)
            && drop < (Visible ? .72f : .57f);
    }

    internal bool Update(bool tracked, bool facing, long now, bool smart)
    {
        if (tracked) lastValid = now;
        bool desired = tracked ? facing : Visible && now - lastValid < Stopwatch.Frequency * .35;
        if (desired != candidate)
        {
            candidate = desired;
            changed = now;
        }
        double delay = desired ? .12 : smart ? .32 : .22;
        if (Visible != candidate && now - changed >= Stopwatch.Frequency * delay)
            Visible = candidate;
        return Visible;
    }
}

// One short-lived sample per device slot. Serial checks prevent a newly
// connected tracker inheriting a different tracker's discharge curve.
internal sealed class TrackerRuntime
{
    private string serial;
    private long firstTick, lastTick, lastDrop;
    private int start, low, steps;
    private long windowTick;
    private int windowLevel, windowSteps;
    private double prior;
    private readonly TrackerHistory history;
    internal TrackerRuntime(TrackerHistory history = null) { this.history = history; }

    internal int Observe(string id, int percent, bool charging, long now)
    {
        if (charging || string.IsNullOrWhiteSpace(id) || percent <= 0 || percent > 100)
        {
            serial = null;
            return -1;
        }
        if (id != serial || now < lastTick || now - lastTick > 90 * Stopwatch.Frequency ||
            percent > low + 1 || low - percent > 12)
        {
            serial = id;
            firstTick = lastTick = lastDrop = windowTick = now;
            start = low = windowLevel = percent;
            steps = windowSteps = 0;
            prior = history?.Rate(id) ?? 0;
        }
        lastTick = now;
        if (percent < low)
        {
            low = percent;
            steps++;
            lastDrop = now;
            double elapsed = (now - windowTick) / (60.0 * Stopwatch.Frequency);
            int delta = windowLevel - low;
            if (elapsed >= 10 && delta >= 3 && steps - windowSteps >= 2)
            {
                history?.Learn(id, elapsed / delta);
                windowLevel = low;
                windowSteps = steps;
                windowTick = now;
            }
        }
        int loss = start - low;
        double minutes = (lastDrop - firstTick) / (60.0 * Stopwatch.Frequency);
        bool usable = minutes >= 10 && loss >= 3 && steps >= 2;
        if (!usable && prior <= 0) return -1;
        double idle = (now - lastDrop) / (60.0 * Stopwatch.Frequency);
        if (idle > Math.Max(20, steps == 0 ? prior * 3 : minutes / steps * 3)) return -1;
        // Blend the previous sessions with this run, without double counting a window.
        double rate = !usable ? prior : prior == 0 ? minutes / loss : (minutes + prior * 12) / (loss + 12);
        double left = rate * low - idle;
        if (left <= 0 || left > 24 * 60) return -1;
        return Math.Max(5, (int)Math.Round(left / 5) * 5);
    }
}
