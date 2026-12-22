using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;

namespace MixMic;

internal sealed partial class WristView
{
	private bool bodyMode;
	private string selecting;
	private MotionSpring bodySpring;
	private static readonly Rectangle BodyTab = new Rectangle(22, 111, 183, 60);
	private static readonly Rectangle ListTab = new Rectangle(211, 111, 183, 60);
	private static Rectangle PowerRow(int i) => new Rectangle(22, 184 + 74 * i, 372, 68);
	private static Rectangle RoleBox(int i) => i == 10 ? new Rectangle(24, 538, 368, 72) :
		new Rectangle(24 + i % 2 * 187, 140 + i / 2 * 78, 181, 71);
	private static BodySlot RoleAt(int i) => i == 10 ? BodySlot.None : (BodySlot)((int)BodySlot.Chest + i);
	private readonly VrDeviceStatus[] locations = new VrDeviceStatus[(int)BodySlot.RightFoot + 1];

	internal static string SlotLabel(BodySlot slot) => slot switch
	{
		BodySlot.Chest => L.T("Torse", "Chest"),
		BodySlot.Waist => L.T("Taille", "Waist"),
		BodySlot.LeftShoulder => L.T("Épaule G", "Left shoulder"),
		BodySlot.RightShoulder => L.T("Épaule D", "Right shoulder"),
		BodySlot.LeftElbow => L.T("Coude G", "Left elbow"),
		BodySlot.RightElbow => L.T("Coude D", "Right elbow"),
		BodySlot.LeftKnee => L.T("Genou G", "Left knee"),
		BodySlot.RightKnee => L.T("Genou D", "Right knee"),
		BodySlot.LeftFoot => L.T("Pied G", "Left foot"),
		BodySlot.RightFoot => L.T("Pied D", "Right foot"),
		_ => L.T("Non attribué", "Unassigned")
	};

	private string PowerAt(PointF point)
	{
		Point p = Point.Truncate(point);
		if (HeaderAction.Contains(p)) return "back";
		if (selecting != null)
		{
			if (!Array.Exists(Devices, d => d.Serial == selecting && d.Tracker && d.Signal != TrackerState.Disconnected)) return "";
			for (int i = 0; i <= 10; i++)
				if (RoleBox(i).Contains(p)) return "role" + i;
			return "";
		}
		if (BodyTab.Contains(p)) return "body";
		if (ListTab.Contains(p)) return "list";
		if (bodyMode) return "";
		for (int i = 0; i < DevicesPerPage; i++)
		{
			int index = batteryPage * DevicesPerPage + i;
			if (index >= Devices.Length) break;
			var d = Devices[index];
			if (PowerRow(i).Contains(p) && d.Tracker && d.Signal != TrackerState.Disconnected && !string.IsNullOrEmpty(d.Serial)) return "assign" + i;
		}
		return null;
	}

	private bool PowerClick(string id)
	{
		if (selecting != null)
		{
			if (id != "back")
			{
				if (!id.StartsWith("role") || !int.TryParse(id.Substring(4), out int role) || role < 0 || role > 10) return true;
				if (Array.Exists(Devices, d => d.Tracker && d.Serial == selecting && d.Signal != TrackerState.Disconnected))
				{
					TrackerMap.Set(selecting, RoleAt(role));
					Settings.Save(engine);
				}
			}
			selecting = null;
		}
		else if (id == "body" || id == "list")
		{
			bodyMode = id == "body";
			bodySpring.Retarget(bodyMode ? 1 : 0, MotionTokens.WearSpatialDefault, Stopwatch.GetTimestamp());
		}
		else if (!bodyMode && id.StartsWith("assign") && int.TryParse(id.Substring(6), out int row))
		{
			int index = batteryPage * DevicesPerPage + row;
			if (row < 0 || row >= DevicesPerPage || index >= Devices.Length || !Devices[index].Tracker ||
				Devices[index].Signal == TrackerState.Disconnected || string.IsNullOrEmpty(Devices[index].Serial)) return true;
			selecting = Devices[index].Serial;
		}
		else return false;
		hasImage = false;
		MoveContent();
		return true;
	}

	private void DrawPowerTabs(Graphics g, ExpressiveTheme t, float press)
	{
		void Tab(Rectangle box, string id, string title, float mix, bool first)
		{
			mix = Math.Min(1, Math.Max(0, mix));
			Color bg = ExpressiveTheme.Blend(t.SurfaceHigh, t.Accent, mix);
			Color ink = ExpressiveTheme.Blend(t.Text, t.OnAccent, mix);
			float corner = 9 + 12 * mix;
			ButtonShape(g, box, id, bg, ink, first ? 30 : corner, press, first ? corner : 30);
			if (mix > .55f) Panel.Glyph(g, "check", box.X + 33, box.Y + 30, 25, ink);
			Label(g, title, 21, 2, ink, new RectangleF(box.X + mix * 9, box.Y, box.Width, box.Height), Center);
		}
		Tab(BodyTab, "body", L.T("Corps", "Body"), bodySpring.Value, true);
		Tab(ListTab, "list", L.T("Liste", "List"), 1 - bodySpring.Value, false);
	}

	private void DrawAssignment(Graphics g, ExpressiveTheme t, float press)
	{
		var d = Array.Find(Devices, item => item.Tracker && item.Serial == selecting && item.Signal != TrackerState.Disconnected);
		DrawPageTitle(g, t, d == null ? L.T("Déconnecté", "Disconnected") : d.Name + " · " + SlotLabel(TrackerMap.Resolve(d)),
			L.T("Position", "Position"), false, press);
		if (d == null) return;
		for (int i = 0; i <= 10; i++)
		{
			var r = RoleBox(i);
			bool active = i != 10 && RoleAt(i) == TrackerMap.Resolve(d);
			Color ink = active ? t.OnAccent : i == 10 ? t.Alternate : t.Text;
			ButtonShape(g, r, "role" + i, active ? t.Accent : i == 10 ? t.TertiaryContainer : t.SurfaceHigh,
				ink, i == 10 || i % 2 == 0 ? 35 : 12, press, i == 10 || i % 2 == 1 ? 35 : 12);
			Label(g, i == 10 ? L.T("Suivre SteamVR", "Use SteamVR role") : SlotLabel(RoleAt(i)), 20, 2, ink, r, Center);
		}
	}

	private static string SignalLabel(VrDeviceStatus d) => d.Signal == TrackerState.Lost ?
		L.T("Suivi perdu", "Tracking lost") : L.T("Déconnecté", "Disconnected");

	private static Color PowerColor(VrDeviceStatus d, ExpressiveTheme t) =>
		d.Signal != TrackerState.Normal ? t.Warning :
		d.Battery < 0 ? t.Muted : d.Charging ? t.Alternate : d.Battery <= Settings.BatteryAlert ? t.Warning : t.Accent;

	private static void Bolt(Graphics g, int x, int y, Color color)
	{
		using var pen = new Pen(color, 2.8f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
		g.DrawLines(pen, new[] { new Point(x+3,y-9), new Point(x-4,y+1), new Point(x+5,y+1), new Point(x-2,y+10) });
	}

	private void DrawSkeleton(Graphics g, ExpressiveTheme t)
	{
		Array.Clear(locations, 0, locations.Length);
		int unplaced = 0;
		foreach (var d in Devices)
		{
			int slot = (int)TrackerMap.Resolve(d);
			if (slot == 0) { unplaced++; continue; }
			if (locations[slot] != null)
			{
				unplaced++;
				if (d.Battery < 0 || (locations[slot].Battery >= 0 && locations[slot].Battery <= d.Battery)) continue;
			}
			locations[slot] = d;
		}
		Fill(g, new RectangleF(16, 185, 384, 431), 44, t.SurfaceLow);
		var saved = g.Save();
		g.TranslateTransform(0, 12 * (1 - bodySpring.Value));
		using var bone = new Pen(t.PrimaryContainer, 15) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
		using var light = new Pen(t.Accent, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
		void Limb(params Point[] points)
		{
			g.DrawLines(bone, points);
			g.DrawLines(light, points);
		}
		Limb(new Point(208,236),new Point(208,393));
		Limb(new Point(160,270),new Point(208,264),new Point(256,270));
		Limb(new Point(179,397),new Point(208,388),new Point(237,397));
		for (int s = -1; s <= 1; s += 2)
		{
			Point P(int x,int y) => new Point(208 + s*x,y);
			Limb(P(48,270),P(71,317),P(85,373));
			Limb(P(29,397),P(37,476),P(45,551),P(61,558));
			for (int j = 0; j < 3; j++)
				g.DrawBezier(light,P(7,281+j*18),P(23,281+j*18),P(37,285+j*18),P(33-j*3,294+j*18));
			Fill(g,new RectangleF(208+s*29-10,387,20,20),10,t.Outline);
		}
		Fill(g, new RectangleF(185, 199, 46, 51), 21, t.Accent);
		Fill(g, new RectangleF(181, 211, 54, 25), 11, t.OnAccent);
		Panel.Glyph(g, "headset", 208, 223, 27, t.Accent);
		void Pin(BodySlot slot,int x,int y,bool left,int labelY)
		{
			var d = locations[(int)slot];
			if (d == null)
			{
				if (slot != BodySlot.Head) Fill(g,new RectangleF(x-7,y-7,14,14),7,t.SurfaceHighest);
				return;
			}
			Color c = PowerColor(d,t);
			bool low = d.Battery >= 0 && !d.Charging && d.Battery <= Settings.BatteryAlert;
			int edge = left ? 110 : 306;
			int from = slot == BodySlot.Head ? x + (left ? -27 : 27) : x;
			using var leader = new Pen(c, 2) { LineJoin = LineJoin.Round };
			Point[] points = { new Point(from,y), new Point((from+edge)/2,labelY),new Point(edge,labelY) };
			using var halo = new Pen(t.SurfaceLow, 5) { LineJoin = LineJoin.Round };
			g.DrawLines(halo,points);
			g.DrawLines(leader,points);
			if (slot != BodySlot.Head)
			{
				Fill(g,new RectangleF(x-12,y-12,24,24),12,t.SurfaceLow);
				Fill(g,new RectangleF(x-9,y-9,18,18),9,c);
				Fill(g,new RectangleF(x-4,y-4,8,8),4,t.OnAccent);
			}
			int px = left ? 26 : 306;
			var rect = new RectangleF(px,labelY-20,84,40);
			if (d.Signal != TrackerState.Normal)
			{
				Fill(g,rect,12,t.ErrorContainer);
				Label(g,d.Signal == TrackerState.Lost ? L.T("Perdu","Lost") : L.T("Hors ligne","Offline"),
					16,2,t.Warning,rect,Center);
				return;
			}
			Fill(g,rect,low ? 12 : 20,low ? t.Warning : d.Charging ? t.TertiaryContainer : t.SurfaceHigh);
			if (d.Charging) Bolt(g,px+13,labelY,c);
			if (d.Charging) { rect.X += 12; rect.Width -= 12; }
			Label(g,d.Battery < 0 ? "—" : d.Battery+"%",22,2,low ? t.OnAccent : c,rect,Center);
		}
		Pin(BodySlot.Head,208,223,true,219);
		Pin(BodySlot.Chest,208,299,false,219);
		Pin(BodySlot.LeftShoulder,160,270,true,268);
		Pin(BodySlot.RightShoulder,256,270,false,268);
		Pin(BodySlot.LeftElbow,137,317,true,317);
		Pin(BodySlot.RightElbow,279,317,false,317);
		Pin(BodySlot.LeftHand,123,373,true,373);
		Pin(BodySlot.RightHand,293,373,false,373);
		Pin(BodySlot.Waist,208,388,false,425);
		Pin(BodySlot.LeftKnee,171,476,true,479);
		Pin(BodySlot.RightKnee,245,476,false,479);
		Pin(BodySlot.LeftFoot,163,551,true,547);
		Pin(BodySlot.RightFoot,253,551,false,547);
		if (unplaced > 0)
			Label(g,L.F("{0} hors schéma · voir Liste", "{0} off diagram · see List",unplaced),17,2,t.Alternate,new RectangleF(24,574,368,32),Center);
		else
		{
			Label(g,L.T("Gauche","Left"),16,2,t.Muted,new RectangleF(26,574,84,30),Center);
			Label(g,L.T("Droite","Right"),16,2,t.Muted,new RectangleF(306,574,84,30),Center);
		}
		g.Restore(saved);
	}
}
