using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Text;

namespace MixMic;

// Store one bounded average (seconds per percentage point) per serial.
// No samples, wall-clock timestamps or poses are written to disk.
internal sealed class TrackerHistory
{
    private readonly Dictionary<string,int> seconds = new Dictionary<string,int>(StringComparer.Ordinal);
    private readonly string file;
    private bool dirty;

    internal TrackerHistory(string folder)
    {
        file = Path.Combine(folder,"tracker-rates.txt");
        try
        {
            if (!File.Exists(file) || new FileInfo(file).Length > 65536) return;
            foreach (string row in File.ReadLines(file))
            {
                if (seconds.Count >= 64) break;
                int cut = row.IndexOf(':');
                if (cut < 1 || cut > 768 || !int.TryParse(row.Substring(cut+1), NumberStyles.None,
                    CultureInfo.InvariantCulture, out int value) || value < 36 || value > 864) continue;
                try
                {
                    string id = Encoding.UTF8.GetString(Convert.FromBase64String(row.Substring(0,cut)));
                    if (!string.IsNullOrWhiteSpace(id)) seconds[id] = value;
                }
                catch (FormatException) { }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal double Rate(string id) => seconds.TryGetValue(id,out int rate) ? rate / 60.0 : 0;

    // Both models count down to zero. A leading NUL cannot occur in an
    // OpenVR serial, so changing direction also resets the sampling window.
    internal static void Observe(TrackerRuntime runtime, VrDeviceStatus device, long now)
    {
        int level = device.Battery;
        string id = device.Serial;
        device.MinutesLeft = device.MinutesToFull = -1;
        if (level < 0 || level > 100 || string.IsNullOrWhiteSpace(id))
        {
            runtime.Observe(null, -1, false, now);
            return;
        }
        if (device.Charging)
            device.MinutesToFull = runtime.Observe("\0charge:" + id, 100 - level, false, now);
        else
            device.MinutesLeft = runtime.Observe(id, level, false, now);
    }

    internal void Learn(string id, double minutesPerPoint)
    {
        double secondsPerPoint = minutesPerPoint * 60;
        if (!(secondsPerPoint >= 36 && secondsPerPoint <= 864) || string.IsNullOrWhiteSpace(id)
            || Encoding.UTF8.GetByteCount(id) > 512) return;
        if (seconds.TryGetValue(id,out int prior))
        {
            // Limit the influence of a driver that reports in coarse steps.
            secondsPerPoint = prior * .70 + .30 * Math.Max(prior * .5, Math.Min(prior * 2,secondsPerPoint));
        }
        else if (seconds.Count >= 64) return;
        int next = (int)Math.Round(secondsPerPoint);
        if (prior == next) return;
        seconds[id] = next;
        dirty = true;
    }

    internal void Flush()
    {
        if (!dirty) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            var text = new StringBuilder();
            foreach (var item in seconds)
                text.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(item.Key))).Append(':')
                    .AppendLine(item.Value.ToString(CultureInfo.InvariantCulture));
            File.WriteAllText(file+".tmp",text.ToString());
            if (File.Exists(file)) File.Replace(file+".tmp",file,null);
            else File.Move(file+".tmp",file);
            dirty = false;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

internal enum TrackerState { Normal, Lost, Disconnected }

internal sealed class TrackerSignal
{
    internal readonly string Serial;
    internal TrackerState State { get; private set; }
    private TrackerState candidate;
    private long since, previous = -1;
    private bool acquired;
    internal TrackerSignal(string serial) { Serial = serial; }

    // Only notify on an actual loss, never while a tracker is starting.
    internal bool Sample(bool connected, bool valid, long now)
    {
        var next = !connected ? TrackerState.Disconnected : valid ? TrackerState.Normal : TrackerState.Lost;
        if (previous < 0 || previous > now || now-previous > Stopwatch.Frequency || next != candidate)
        {
            candidate = next;
            since = now;
        }
        previous = now;
        if (now - since < Stopwatch.Frequency * (next == TrackerState.Normal ? .6 : 2)) return false;
        bool report = acquired && State == TrackerState.Normal && next == TrackerState.Lost;
        State = next;
        acquired = next == TrackerState.Normal;
        return report;
    }
}
