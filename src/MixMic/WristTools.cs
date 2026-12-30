using System;
using System.Diagnostics;
using System.Drawing;

namespace MixMic;

internal sealed partial class WristView
{
	private static readonly string[] TabIds = { "volume-tab", "alerts-tab", "timer-tab" };
	private static readonly string[] TabIcons = { "volume", "vibrate", "timer" };
	private static readonly int[] Limits = { 10, 15, 20, 25 };
	private static readonly Rectangle SliderZone = new Rectangle(24, 356, 368, 92);
	private static readonly Rectangle SendChoice = new Rectangle(24, 214, 181, 62);
	private static readonly Rectangle SpotifyChoice = new Rectangle(211, 214, 181, 62);
	private static readonly Rectangle ToolLeft = new Rectangle(24, 477, 181, 80);
	private static readonly Rectangle ToolRight = new Rectangle(211, 477, 181, 80);
	private static readonly Rectangle AlertToggle = new Rectangle(24, 224, 368, 83);
	private static readonly Rectangle SignalToggle = new Rectangle(24, 411, 368, 83);
	private static readonly Rectangle TestPulse = new Rectangle(24, 523, 186, 76);
	private static readonly Rectangle Reports = new Rectangle(216, 523, 176, 76);
	private static Rectangle TabBox(int i) => new Rectangle(22 + i * 126, 119, 120, 80);
	private static Rectangle LimitBox(int i) => new Rectangle(24 + i * 93, 317, 89, 72);
	private bool ToolsOpen => screen >= Screen.Volume;
	private MotionSpring tabSpring;
	private MotionSpring alertSwitch;
	internal TimeSpan TimerElapsed => timer.Elapsed;
	private (int Volume, int Limit, int Elapsed, int Session, bool Running, bool Drag, bool Spotify, bool Muted) lastTools;
	private readonly Stopwatch timer = new Stopwatch();
	public long SessionStart;
	public bool TestVibration;
	private bool sliding;
	public bool Sliding => sliding || devSliding;
	private float startVolume;
	private bool spotifySelected;
	private int Percent => spotifySelected ? engine.Spotify.Percent : MusicLevel.Percent(engine.Volume);

	private (int Volume, int Limit, int Elapsed, int Session, bool Running, bool Drag, bool Spotify, bool Muted) ToolFrame(long tick, bool reduced)
	{
		if(screen!=Screen.Alerts || !Settings.SignalAlerts || Settings.Streamer)CloseReports();
		if(screen==Screen.Alerts && reportReady!=CanOpenReports){reportReady=CanOpenReports;hasImage=false;}
		if(reportRows!=null && reportRevision!=SignalPeople.Revision){reportStale=true;reportRevision=SignalPeople.Revision;hasImage=false;}
		int tab = (int)screen - (int)Screen.Volume;
		if (!ToolsOpen || reduced || last.Screen < Screen.Volume) tabSpring.Snap(Math.Max(0, tab));
		else if (tabSpring.Target != tab) tabSpring.Retarget(tab, MotionTokens.WearSpatialDefault, tick);
		tabSpring.Advance(tick);
		float on = Settings.BatteryAlertsEnabled ? 1 : 0;
		if (screen != Screen.Alerts || last.Screen != Screen.Alerts || reduced) alertSwitch.Snap(on);
		else if (alertSwitch.Target != on) alertSwitch.Retarget(on, MotionTokens.WearSpatialFast, tick);
		alertSwitch.Advance(tick);
		if (!ToolsOpen) return default;
		bool clock = screen == Screen.Timer;
		return (screen == Screen.Volume ? Percent : 0, Settings.BatteryAlertsEnabled ? Settings.BatteryAlert : 0,
			clock ? (int)timer.Elapsed.TotalSeconds : 0,
			clock && SessionStart > 0 ? (int)Math.Max(0, (tick - SessionStart) / Stopwatch.Frequency) : 0,
			clock && timer.IsRunning, sliding, screen == Screen.Volume && spotifySelected,
			screen == Screen.Volume && spotifySelected && engine.Spotify.Muted);
	}

	private string ToolAt(PointF point)
	{
		Point p = Point.Truncate(point);
		if(screen==Screen.Alerts && reportRows!=null)return ReportAt(p);
		if (HeaderAction.Contains(p)) return "back";
		if (Calibration?.Available==true && DevTool.Contains(p)) return "dev-open";
		for (int i = 0; i < 3; i++)
			if (TabBox(i).Contains(p)) return TabIds[i];
		if (screen == Screen.Volume)
		{
			if (SendChoice.Contains(p)) return "send-choice";
			if (SpotifyChoice.Contains(p)) return "spotify-choice";
			if (Percent < 0) return "";
			if (SliderZone.Contains(p)) return "gain";
			if (ToolLeft.Contains(p)) return "quieter";
			if (ToolRight.Contains(p)) return "louder";
		}
		if (screen == Screen.Alerts)
		{
			if (AlertToggle.Contains(p)) return "alerts-switch";
			if (SignalToggle.Contains(p)) return "signal-switch";
			if (TestPulse.Contains(p)) return "pulse";
			if (CanOpenReports && Reports.Contains(p)) return "signal-report";
			for (int i = 0; i < Limits.Length; i++)
				if (LimitBox(i).Contains(p)) return "limit" + i;
		}
		if (screen == Screen.Timer)
		{
			if (ToolLeft.Contains(p)) return "run";
			if (ToolRight.Contains(p) && !timer.IsRunning) return "clear";
		}
		return "";
	}

	public void Slide(float x)
	{
		if (devSliding)
		{
			if (Calibrating) Calibration.Set(Math.Round((x-46)*Calibration.Limit/324*10)/10);
			return;
		}
		if (!sliding || screen != Screen.Volume || float.IsNaN(x)) return;
		float level = MusicLevel.Snap(((Waking ? WakeX(x) : x) - 46) / 324);
		if (spotifySelected) engine.Spotify.Request(level);
		else engine.Volume = MusicLevel.Gain(level);
	}

	public void EndSlide()
	{
		devSliding=false;
		if (!sliding) return;
		sliding = false;
		if (!spotifySelected && startVolume != engine.Volume) Settings.Save(engine);
	}

	private void ClickTool(string id)
	{
		if(screen==Screen.Alerts && reportRows!=null){ClickReport(id);return;}
		if (id=="dev-open" && Calibration?.Available==true)
		{
			EndSlide();
			Calibration.Show(true);
			return;
		}
		if (id == "back") { ChangeScreen(Screen.Player); return; }
		int tab = Array.IndexOf(TabIds, id);
		if (tab >= 0)
		{
			Screen next = (Screen)((int)Screen.Volume + tab);
			if (screen != next) ChangeScreen(next);
			return;
		}
		if (screen == Screen.Volume)
		{
			if (id == "send-choice" || id == "spotify-choice")
			{
				EndSlide();
				spotifySelected = id == "spotify-choice";
			}
			else if (Percent < 0) return;
			else if (id == "gain" && CursorPoint.HasValue)
			{
				startVolume = engine.Volume;
				sliding = true;
				Slide(CursorPoint.Value.X);
			}
			else if (id == "quieter" || id == "louder")
			{
				float level = Math.Max(0, Math.Min(100, Percent + (id == "louder" ? 5 : -5))) / 100f;
				if (spotifySelected) engine.Spotify.Request(level);
				else { engine.Volume = MusicLevel.Gain(level); Settings.Save(engine); }
			}
		}
		else if (screen == Screen.Alerts)
		{
			if(id=="signal-report" && CanOpenReports){OpenReports();return;}
			if (id == "pulse") { TestVibration = true; return; }
			if (id == "alerts-switch") Settings.BatteryAlertsEnabled = !Settings.BatteryAlertsEnabled;
			else if (id == "signal-switch") Settings.TrackingAlerts = !Settings.TrackingAlerts;
			else if (id.Length == 6 && id.StartsWith("limit") && id[5] >= '0' && id[5] <= '3')
			{
				Settings.BatteryAlert = Limits[id[5] - '0'];
				Settings.BatteryAlertsEnabled = true;
			}
			else return;
			Settings.Save(engine);
		}
		else if (screen == Screen.Timer)
		{
			if (id == "run")
			{
				if (timer.IsRunning) timer.Stop();
				else timer.Start();
			}
			if (id == "clear" && !timer.IsRunning) timer.Reset();
		}
		hasImage = false;
	}

	private static string Duration(int seconds) =>
		(seconds / 3600).ToString("00") + ":" + (seconds / 60 % 60).ToString("00") + ":" + (seconds % 60).ToString("00");

	private void DrawTools(Graphics g, ExpressiveTheme t, float press,
		(int Volume, int Limit, int Elapsed, int Session, bool Running, bool Drag, bool Spotify, bool Muted) state, float offset)
	{
		if(screen==Screen.Alerts && reportRows!=null){DrawReports(g,t,press);return;}
		string Caption(int tab) => tab == 0 ? "Volume" : tab == 1 ? L.T("Alertes", "Alerts") : L.T("Chrono", "Timer");
		DrawPageTitle(g, t, null, L.T("Outils", "Tools"), false, press);
		if (Calibration?.Available==true)
		{
			ButtonShape(g,DevTool,"dev-open",t.TertiaryContainer,t.OnTertiaryContainer,30,press);
			Label(g,"DEV",22,2,t.OnTertiaryContainer,DevTool,Center);
		}
		for (int i = 0; i < 3; i++)
		{
			Rectangle r = TabBox(i);
			float focus = Math.Max(0, 1 - Math.Abs(i - tabSpring.Value));
			Color fill = ExpressiveTheme.Blend(t.SurfaceHigh, t.Accent, focus);
			Color ink = ExpressiveTheme.Blend(t.Text, t.OnAccent, focus);
			float radius = 9 + 17 * focus;
			ButtonShape(g, r, TabIds[i], fill, ink, i == 0 ? 37 : radius, press, i == 2 ? 37 : radius);
			Panel.Glyph(g, TabIcons[i], r.X + 60, 144, 26 + focus * 4, ink);
			Label(g, Caption(i), 18, 2, ink, new RectangleF(r.X, 160, r.Width, 30), Center);
		}
		var save = g.Save();
		g.TranslateTransform(offset, 0);
		void Button(Rectangle r, string id, string label, Color bg, Color ink, int left, int right)
		{
			ButtonShape(g, r, id, bg, ink, left, press, right);
			Label(g, label, 21, 2, ink, r, Center);
		}
		if (screen == Screen.Volume)
		{
			float blend = Unit(sourceChoice.Value);
			Button(SendChoice, "send-choice", L.T("Envoi micro", "Mic send"),
				ExpressiveTheme.Blend(t.Accent, t.SurfaceHigh, blend), ExpressiveTheme.Blend(t.OnAccent, t.Text, blend),
				31, (int)(21 - 13 * sourceChoice.Value));
			Button(SpotifyChoice, "spotify-choice", "Spotify",
				ExpressiveTheme.Blend(t.SurfaceHigh, t.Accent, blend), ExpressiveTheme.Blend(t.Text, t.OnAccent, blend),
				(int)(8 + 13 * sourceChoice.Value), 31);
			Fill(g, new RectangleF(24, 287, 368, 178), 37, t.SurfaceLow);
			if (state.Volume < 0)
			{
				Panel.Glyph(g, "volume", 208, 337, 40, t.Alternate);
				Label(g, L.T("Lance un titre dans Spotify sur ce PC.", "Play a track in Spotify on this PC."),
					22, 2, t.Text, new RectangleF(47, 364, 322, 85), CenteredWrap);
				g.Restore(save);
				return;
			}
			Label(g, state.Volume + " %", 62, 2, t.Accent, new RectangleF(30, 286, 356, 78), Center);
			float x = 46 + state.Volume * 3.24f;
			float h = 36 + 10 * volumeThumb.Value;
			if (x > 56) MaterialPaint.Fill(g, new RectangleF(46, 402 - h / 2, x - 56, h), h / 2, 5, t.Accent);
			if (x < 360) MaterialPaint.Fill(g, new RectangleF(x + 10, 402 - h / 2, 360 - x, h), 5, h / 2, t.SecondaryContainer);
			if(x<336)Fill(g,new RectangleF(349,398,8,8),4,t.Alternate);
			float thumbWidth=8-3*Unit(volumeThumb.Value);
			Fill(g, new RectangleF(x-thumbWidth*.5f,370,thumbWidth,64),thumbWidth*.5f,t.Alternate);
			Button(ToolLeft, "quieter", "− 5 %", t.SecondaryContainer, t.Text, 40, 10);
			Button(ToolRight, "louder", "+ 5 %", t.SecondaryContainer, t.Text, 10, 40);
			string detail = state.Spotify
				? (state.Muted ? L.T("Muet dans Windows", "Muted in Windows") : L.T("Mélangeur Windows", "Windows mixer"))
				: (engine.Enabled ? L.T("Envoi actif", "Sending") : L.T("Envoi coupé", "Send off"));
			Label(g, detail, 19, 2, (state.Spotify ? !state.Muted : engine.Enabled) ? t.Alternate : t.Muted,
				new RectangleF(30, 568, 356, 40), Center);
		}
		else if (screen == Screen.Alerts)
		{
			bool on = Settings.BatteryAlertsEnabled;
			ButtonShape(g, AlertToggle, "alerts-switch", t.SurfaceHigh, t.Text, 31, press);
			Label(g, L.T("Batterie faible", "Low battery"), 24, 2, t.Text, new RectangleF(45, 224, 226, 83), Left);
			float blend = Math.Max(0, Math.Min(1, alertSwitch.Value));
			Fill(g, new RectangleF(300, 246, 70, 39), 20, ExpressiveTheme.Blend(t.SecondaryContainer, t.Accent, blend));
			Fill(g, new RectangleF(305 + 31 * alertSwitch.Value, 251, 29, 29), 15, on ? t.OnAccent : t.Muted);
			bool notify = Settings.TrackingAlerts;
			ButtonShape(g, SignalToggle, "signal-switch", t.SurfaceHigh, t.Text, 31, press);
			Label(g, L.T("Perte de suivi", "Tracking loss"), 23, 2, t.Text, new RectangleF(45, 416, 240, 40), Left);
			Label(g, L.T("Vibrer après 2 secondes", "Vibrate after 2 seconds"), 16, 1, t.Muted, new RectangleF(45, 452, 250, 30), Left);
			Fill(g, new RectangleF(300, 433, 70, 39), 20, notify ? t.Accent : t.SecondaryContainer);
			Fill(g, new RectangleF(notify ? 336 : 305, 438, 29, 29), 15, notify ? t.OnAccent : t.Muted);
			for (int i = 0; i < 4; i++)
			{
				bool active = on && state.Limit == Limits[i];
				Button(LimitBox(i), "limit" + i, Limits[i] + "%", active ? t.Accent : t.SurfaceHigh,
					active ? t.OnAccent : t.Text, i == 0 ? 36 : active ? 23 : 8, i == 3 ? 36 : active ? 23 : 8);
			}
			Button(TestPulse,"pulse",L.T("Vibration","Vibrate"),t.TertiaryContainer,t.OnTertiaryContainer,38,10);
			Button(Reports,"signal-report","Signal VR",CanOpenReports?t.Accent:t.SurfaceHigh,CanOpenReports?t.OnAccent:t.Muted,10,38);
		}
		else
		{
			Fill(g, new RectangleF(24, 221, 368, 244), 42, t.SurfaceLow);
			Label(g, L.T("Session SteamVR", "SteamVR session"), 19, 2, t.Muted, new RectangleF(35, 229, 346, 35), Center);
			Label(g, Duration(state.Session), 30, 2, t.Alternate, new RectangleF(35, 261, 346, 43), Center);
			Label(g, Duration(state.Elapsed), 62, 2, t.Accent, new RectangleF(28, 311, 360, 92), Center);
			float part = (state.Elapsed % 60) / 60f;
			DrawProgress(g, new RectangleF(52, 420, 312, 12), part, t.Accent, t.SecondaryContainer);
			Button(ToolLeft, "run", state.Running ? "Pause" : timer.ElapsedTicks == 0 ? L.T("Démarrer", "Start") : L.T("Reprendre", "Resume"),
				t.Accent, t.OnAccent, 40, 12);
			Button(ToolRight, "clear", L.T("Remise à zéro", "Reset"), state.Running ? t.SurfaceLow : t.SurfaceHigh,
				state.Running ? t.Outline : t.Text, 12, 40);
			Label(g, state.Running ? L.T("En cours", "Running") : timer.ElapsedTicks == 0 ? L.T("À l’arrêt", "Stopped") : L.T("En pause", "Paused"), 19, 2, t.Muted,
				new RectangleF(30, 568, 356, 40), Center);
		}
		g.Restore(save);
	}
}
