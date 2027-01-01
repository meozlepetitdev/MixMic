using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace MixMic;

internal enum WatchFace { Music, Analog, Digital, Minimal }
internal enum WatchWidget { Session, Trackers, Controllers, Song }

internal sealed class WatchLayout
{
    internal bool Lyrics;
    internal WatchWidget Left, Right;
    internal int Code => (Lyrics ? 16 : 0) + (int)Left * 4 + (int)Right;
    internal bool HasSession => !Lyrics && (Left == WatchWidget.Session || Right == WatchWidget.Session);

    internal static WatchLayout Default(WatchFace face) => new WatchLayout {
        Lyrics = face == WatchFace.Music,
        Left = face == WatchFace.Digital ? WatchWidget.Song : WatchWidget.Session,
        Right = face == WatchFace.Minimal ? WatchWidget.Controllers : WatchWidget.Trackers
    };

    internal static WatchLayout Parse(WatchFace face, string value)
    {
        if (!int.TryParse(value, out int c) || c < 0 || c > 31 || (c & 3) == (c >> 2 & 3)) return Default(face);
        return new WatchLayout { Lyrics = c >= 16, Left = (WatchWidget)(c >> 2 & 3), Right = (WatchWidget)(c & 3) };
    }

    internal void Choose(bool left, WatchWidget value)
    {
        if (left) { if (Right == value) Right = Left; Left = value; }
        else { if (Left == value) Left = Right; Right = value; }
    }

    internal static string Name(WatchWidget id) => id switch {
        WatchWidget.Session => L.T("Session VR", "VR session"),
        WatchWidget.Trackers => "Trackers",
        WatchWidget.Controllers => L.T("Manettes", "Controllers"),
        _ => L.T("Morceau", "Track")
    };
}

internal sealed partial class WristView
{
    private (WatchFace Face, int Layout, int Minutes, string Language) lastLayout;
    private static readonly Rectangle Dial = new Rectangle(20, 20, 279, 280);
    private static readonly Rectangle DialPower = new Rectangle(310, 27, 86, 88);
    private static readonly Rectangle DialAdjust = new Rectangle(315, 124, 76, 78);
    private static readonly Rectangle DialMenu = new Rectangle(315, 214, 76, 78);
    internal static readonly Rectangle LeftWidget = new Rectangle(20, 414, 185, 116);
    internal static readonly Rectangle RightWidget = new Rectangle(211, 414, 185, 116);
    private static readonly int[] DateSlots = { 3, 9, 6, 0 };

    private string ClockHit(PointF p)
    {
        if (ContainsTile(DialPower, p, DialPower)) return "batteries";
        if (ContainsTile(DialAdjust, p, DialAdjust)) return "adjust";
        if (ContainsTile(DialMenu, p, DialMenu)) return UpdateVersion == "" ? "tools" : "update";
        return ContainsTile(Dial, p, Dial) ? "tools" : "";
    }

    private void DrawClockHome(Graphics g, ExpressiveTheme t, DateTime local, float press)
    {
        DrawBatteryPill(g, t, press, DialPower.X - BatterySummary.X);
        DrawIconButton(g, DialAdjust, "adjust", "sliders", t.SurfaceHigh, t.Text, 29, press);
        if (UpdateVersion == "")
            DrawIconButton(g, DialMenu, "tools", "grid", t.PrimaryContainer, t.OnPrimaryContainer, 38, press);
        else DrawIconButton(g, DialMenu, "update", "up", t.Accent, t.OnAccent, 38, press);
        using var tile = Lift(ref g, Dial);
        if (tile.Hidden) return;
        if (Settings.Face == WatchFace.Analog)
        {
            float open = Arrival(Dial, WakeSpatial, 25);
            using var flower = MaterialPaint.Rosette(Dial, .8f * open, introCurve);
            using var face = new SolidBrush(Hover == "tools" ? t.Accent : t.Alternate);
            g.FillPath(face, flower);
            const float cx = 159.5f, cy = 160;
            using var ink = new SolidBrush(t.OnAccent);
            for (int i = 0; i < 12; i++)
            {
                double a = i * Math.PI / 6;
                float r = i % 3 == 0 ? 5.5f : 2.8f;
                g.FillEllipse(ink, cx + 108 * (float)Math.Sin(a) - r, cy - 108 * (float)Math.Cos(a) - r, r*2, r*2);
            }
            // Move the date away from the hands, using one of four cardinal slots.
            double hour = local.Hour % 12 + local.Minute / 60.0;
            foreach (int slot in DateSlots)
            {
                double h = Math.Abs(hour - slot), m = Math.Abs(local.Minute / 5.0 - slot);
                if (Math.Min(h,12-h) < 1.1 || Math.Min(m,12-m) < 1.1) continue;
                var date = new RectangleF(140.5f + (slot == 3 ? 68 : slot == 9 ? -68 : 0),
                    146 + (slot == 6 ? 68 : slot == 0 ? -68 : 0), 38, 28);
                Fill(g, date, 12, t.OnAccent);
                Label(g, local.Day.ToString(), 17, 2, t.Alternate, date, Center);
                break;
            }
            void Hand(Graphics graphics, double turns, float length, float thickness, Color color)
            {
                double a = turns * Math.PI * 2;
                using var pen = new Pen(color, thickness) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                graphics.DrawLine(pen, cx, cy, cx+length*(float)Math.Sin(a), cy-length*(float)Math.Cos(a));
            }
            Hand(g, hour / 12, 57, 17, t.OnAccent);
            Hand(g, local.Minute / 60.0, 89, 11, t.OnAccent);
            g.FillEllipse(ink, cx-12,cy-12,24,24);
            using var pin = new SolidBrush(t.Alternate);
            g.FillEllipse(pin, cx-5,cy-5,10,10);
        }
        else if (Settings.Face == WatchFace.Digital)
        {
            MaterialPaint.Fill(g, new RectangleF(20,20,279,136),58,58,14,14,t.Accent);
            MaterialPaint.Fill(g, new RectangleF(20,162,279,138),14,14,58,58,t.TertiaryContainer);
            float axis = (Capsule ? RevealTile(Dial) : Unit(Arrival(Dial,WakeSpatial)))*(.92f-.32f*numeralWeight.Value);
            WristNumerals.Draw(g,local.ToString("HH"),159,88,128,axis,t.OnAccent,t.OnAccent);
            WristNumerals.Draw(g,local.ToString("mm"),159,231,128,axis,t.Alternate,t.Alternate);
        }
        else
        {
            var culture = CultureInfo.GetCultureInfo(L.Code == "pt" ? "pt-BR" : L.Code == "zh" ? "zh-CN" : L.Code);
            string day = local.ToString("ddd d MMM", culture).ToUpper(culture);
            if (Hover == "tools") Fill(g, Dial, 46, t.SurfaceLow);
            Label(g, day, 21, 2, t.Alternate, new RectangleF(30,57,259,34), Left);
            WristNumerals.Draw(g,local.ToString("HH':'mm",CultureInfo.InvariantCulture),159,141,84,
                (Capsule ? RevealTile(Dial) : Unit(Arrival(Dial,WakeSpatial)))*(.64f+.31f*numeralWeight.Value),t.Text,t.Alternate);
            float progress = (local.Hour * 60 + local.Minute) / 1440f;
            DrawProgress(g, new RectangleF(32,215,252,9), progress, t.Accent, t.SurfaceHighest);
            Label(g, "00", 16, 2, t.Muted, new RectangleF(32,230,54,30), Left);
            Label(g, "24", 16, 2, t.Muted, new RectangleF(230,230,54,30), Right);
        }
    }

    private static string WidgetAction(WatchWidget kind) => kind switch {
        WatchWidget.Session => "session", WatchWidget.Trackers => "trackers",
        WatchWidget.Controllers => "batteries", _ => "tools"
    };

    private static string RemainingLabel(VrDeviceStatus d) => d.MinutesLeft > 0
        ? "≈ " + ClockDuration(d.MinutesLeft) : L.T("Mesure…", "Learning…");
    private static string ClockDuration(int m) => m < 0 ? "—" : m < 60 ? m + " min" : m / 60 + " h " + (m % 60).ToString("00");

    private void DrawWidgets(Graphics g, ExpressiveTheme t, int minutes, NowPlaying track, float press)
    {
        DrawWidget(g, t, LeftWidget, Settings.Layout.Left, minutes, track, press);
        DrawWidget(g, t, RightWidget, Settings.Layout.Right, minutes, track, press);
    }

    private void DrawWidget(Graphics g, ExpressiveTheme t, Rectangle box, WatchWidget kind, int minutes, NowPlaying track, float press)
    {
        using var tile = Lift(ref g, box);
        if (tile.Hidden) return;
        string value, detail;
        Color ink = t.Alternate;
        if (kind == WatchWidget.Session)
        {
            value = ClockDuration(minutes);
            detail = "SteamVR";
        }
        else if (kind == WatchWidget.Song)
        {
            value = track?.Title ?? L.T("En pause", "Idle");
            detail = track?.Artist ?? "—";
        }
        else if (kind == WatchWidget.Controllers)
        {
            int left = -1, right = -1;
            foreach (var d in Devices)
            {
                if (d.Slot == BodySlot.LeftHand) left = d.Battery;
                if (d.Slot == BodySlot.RightHand) right = d.Battery;
            }
            string Level(int b) => b < 0 ? "—" : b + "%";
            value = Level(left) + "   " + Level(right);
            detail = L.T("Gauche · Droite", "Left · Right");
        }
        else
        {
            VrDeviceStatus weakest = null;
            foreach (var d in Devices)
            {
                if (!d.Tracker) continue;
                if (d.Signal != TrackerState.Normal) { weakest = d; break; }
                if (d.Battery >= 0 && !d.Charging && (weakest == null || d.Battery < weakest.Battery)) weakest = d;
            }
            value = weakest == null ? "—" : weakest.MinutesLeft > 0 ? RemainingLabel(weakest) : weakest.Battery + "%";
            if (weakest != null && weakest.Battery <= Settings.BatteryAlert) ink = t.Warning;
            detail = weakest == null ? L.T("Aucun actif", "None active") :
                (TrackerMap.Resolve(weakest) == BodySlot.None ? weakest.Name : SlotLabel(TrackerMap.Resolve(weakest))) +
                (weakest.MinutesLeft > 0 ? " · " + weakest.Battery + "%" : "");
            if (weakest != null && weakest.Signal != TrackerState.Normal)
            {
                ink = t.Warning;
                value = weakest.Signal == TrackerState.Lost ? L.T("Perdu","Lost") : L.T("Hors ligne","Offline");
                detail = TrackerMap.Resolve(weakest) == BodySlot.None ? weakest.Name : SlotLabel(TrackerMap.Resolve(weakest));
            }
        }
        bool leftSide = box == LeftWidget;
        ButtonShape(g, box, WidgetAction(kind), t.SurfaceHigh, ink, leftSide ? 34 : 12, press, leftSide ? 12 : 34);
        Label(g, WatchLayout.Name(kind), 17, 2, ink, new RectangleF(box.X+15,425,155,25), Left);
        Label(g, value, kind == WatchWidget.Song ? 23 : 26, 2, t.Text,new RectangleF(box.X+15,450,157,39),Left);
        Label(g, detail, 16, 1, t.Muted, new RectangleF(box.X+15,489,157,28), Left);
    }
}
