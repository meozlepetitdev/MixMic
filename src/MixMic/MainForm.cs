using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MixMic;

internal class MainForm : Form
{
	public const string ShowEvent = "Local\\MixMic.Show";

	private readonly Engine engine;

	private readonly Vr vr = new Vr();

	private readonly Media media = new Media();

	private readonly Perf perf = new Perf();

	private readonly Panel panel;

	private readonly Lyrics lyrics;

	private readonly WristView wristView;
	private readonly IslandServer islandServer;

	private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();

	private readonly NotifyIcon tray = new NotifyIcon();

	private readonly ContextMenuStrip menu = new ContextMenuStrip();

	private ToolStripMenuItem itemSend;

	private ToolStripMenuItem itemMute;

	private static readonly Rectangle Full = new Rectangle(0, 0, 1280, 720);

	private Rectangle vrRect = Full;

	private DateTime nextCheck;
	private long nextBackgroundPaint;

	private int checks;

	private bool hidden;

	private bool quitting;

	private bool told;

	private bool restarting;

	private readonly bool byVr;

	private bool vrPriorityOwned, lastVrActive;
	private ExpressiveTheme appliedTheme;

	private readonly Updater updater = new Updater();

	public static bool JustUpdated;

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

	[DllImport("user32.dll")]
	private static extern bool DestroyIcon(IntPtr handle);

	public MainForm(bool startHidden, bool startedByVr)
	{
		MainForm mainForm = this;
		hidden = startHidden;
		byVr = startedByVr;
		engine = new Engine("Spotify", "Steam Streaming Microphone");
		Settings.Load(engine);
		MotionPreferences.Refresh();
		panel = new Panel(engine, vr, media, perf);
		lyrics = new Lyrics(media);
		lyrics.Enabled = Settings.Lyrics;
		panel.Lyrics = lyrics;
		panel.PickWallpaper = () => BeginInvoke(new Action(PickWallpaper));
		if (System.IO.File.Exists(Wallpaper.Location))
		{
			try { Wallpaper.Use(Wallpaper.Read(Wallpaper.Location, false)); }
			catch (Exception error) when (Wallpaper.ImageError(error))
			{
				panel.PhotoError = true;
			}
		}
		wristView = new WristView(engine, media);
		wristView.Inbox=new IslandFeed();
		islandServer=new IslandServer(wristView.Inbox);
		islandServer.Alert=(name,demo)=>{
			if(!vr.ShowSignal(name,demo) && tray.Visible)
				tray.ShowBalloonTip(6000,demo?"Signal VR · Test":L.T("Signal VR · Incident signalé","Signal VR · Reported incident"),
					name+" · "+L.T("Vérifie l’avatar dans VRChat.","Check the avatar in VRChat."),ToolTipIcon.Warning);
		};
		panel.IslandServer=islandServer;
		wristView.SignalPeople=islandServer.Local;
		panel.DemoNotice=()=>wristView.Inbox.Post(new IslandNotice {
			Kind=IslandKind.Message,Key="demo",Source="MixMic",Title=L.T("Montre connectée","Watch connected"),
			Body=L.T("Les notifications sont actives","Notifications are on"),Seconds=5 }, Stopwatch.GetTimestamp());
		wristView.Lyrics = lyrics;
		panel.CalibrateWrist = wristView.BeginPlacement;
		panel.AlignWrist = wristView.RequestHeadAlignment;
		panel.FitWrist = wristView.RequestWristFit;
		panel.CancelWristAlignment = wristView.CancelHeadAlignment;
		panel.FinishWristPlacement = wristView.FinishPlacement;
		panel.PreviewWristPlacement = hand => wristView.CalibrationHand == hand ? wristView.CalibrationPlacement : null;
		panel.WristAlignmentStatus = hand => wristView.CalibrationHand == hand ? wristView.Alignment : WristAlignment.None;
		if (!Settings.StartupAsked)
		{
			panel.AskStartup = true;
			hidden = false;
		}
		Startup.Refresh();
		panel.StartWithWindows = Startup.Enabled;
		panel.SetStartup = (bool on) =>
		{
			Startup.Set(on);
			panel.StartWithWindows = Startup.Enabled;
		};
		panel.Updater = updater;
		wristView.ShowUpdate = () =>
		{
			if (panel.PendingVersion == "") return;
			panel.Tab = 9;
			panel.DismissUpdate();
			ShowWindow();
		};
		panel.DismissUpdate = () =>
		{
			Settings.DismissedVersion = updater.Latest;
			wristView.UpdateVersion = "";
			Settings.Save(engine);
		};
		// If we exited with an unread update, refresh the asset URLs on startup.
		if (Settings.Updates && Updater.Parse(Settings.NotifiedVersion) > Updater.Current &&
			Settings.NotifiedVersion != Settings.DismissedVersion) Settings.LastUpdateCheck = "";
		panel.SetLanguage = (string code) =>
		{
			Settings.Lang = code;
			Settings.Save(engine);
			Restart(Assembly.GetExecutingAssembly().Location);
		};
		engine.Start();
		media.Start();
		perf.Start();
		lyrics.Start();
		Rectangle workingArea = Screen.PrimaryScreen.WorkingArea;
		bool flag = workingArea.Width >= 1300 && workingArea.Height >= 770;
		SetStyle(ControlStyles.UserPaint | ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, value: true);
		Text = "MixMic";
		ClientSize = (flag ? new Size(1280, 720) : new Size(960, 540));
		FormBorderStyle = FormBorderStyle.Sizable;
		MinimumSize = new Size(840, 500);
		StartPosition = FormStartPosition.CenterScreen;
		Icon = CreateIcon(64);
		panel.Update();
		BuildTray();
		panel.Hovered += vr.Tick;
		vr.Pointer += panel.Pointer;
		vr.PointerUp += panel.Up;
		vr.PointerLeave += panel.Leave;
		vr.Shown += () =>
		{
			vrRect = Full;
		};
		vr.Quit += () =>
		{
			mainForm.engine.ReleaseHeadset();
			if (startedByVr)
			{
				mainForm.BeginInvoke(new Action(mainForm.Quit));
			}
		};
		Thread thread = new Thread(() =>
		{
			using EventWaitHandle eventWaitHandle = new EventWaitHandle(initialState: false, EventResetMode.AutoReset, "Local\\MixMic.Show");
			while (eventWaitHandle.WaitOne())
			{
				try
				{
					BeginInvoke(new Action(ShowWindow));
				}
				catch (InvalidOperationException)
				{
					break;
				}
			}
		});
		thread.IsBackground = true;
		thread.Start();
		timer.Interval = 33;
		timer.Tick += Tick;
		timer.Start();
	}

	private void BuildTray()
	{
		tray.Icon = CreateIcon(32);
		menu.Renderer = new MaterialTrayRenderer();
		menu.ForeColor = ExpressiveTheme.Current.Text;
		tray.Text = "MixMic";
		menu.Items.Add(L.T("Ouvrir MixMic", "Open MixMic"), null, (object param0, EventArgs param1) =>
		{
			ShowWindow();
		});
		menu.Items.Add(new ToolStripSeparator());
		itemSend = new ToolStripMenuItem(L.T("Transmettre la musique", "Send music"), null, (object param0, EventArgs param1) =>
		{
			engine.Enabled = !engine.Enabled;
			engine.Dirty = true;
			Settings.Save(engine);
		});
		itemMute = new ToolStripMenuItem(L.T("Désactiver le micro", "Mute the mic"), null, (object param0, EventArgs param1) =>
		{
			engine.VoiceMuted = !engine.VoiceMuted;
			engine.Dirty = true;
			Settings.Save(engine);
		});
		menu.Items.Add(itemSend);
		menu.Items.Add(itemMute);
		menu.Items.Add(new ToolStripSeparator());
		menu.Items.Add(L.T("Quitter", "Quit"), null, (object param0, EventArgs param1) =>
		{
			Quit();
		});
		menu.Opening += (object param0, CancelEventArgs param1) =>
		{
			itemSend.Checked = engine.Enabled;
			itemMute.Checked = engine.VoiceMuted;
		};
		tray.ContextMenuStrip = menu;
		tray.MouseClick += (object s, MouseEventArgs e) =>
		{
			if (e.Button == MouseButtons.Left)
			{
				ShowWindow();
			}
		};
		tray.BalloonTipClicked += (object param0, EventArgs param1) =>
		{
			if (updater.State == Updater.Available)
			{
				panel.Tab = 9;
			}
			ShowWindow();
		};
		tray.Visible = true;
	}

	private static Icon CreateIcon(int size)
	{
		using Bitmap bitmap = Panel.Icon(size, bar: false);
		IntPtr handle = bitmap.GetHicon();
		try { using Icon native = Icon.FromHandle(handle); return (Icon)native.Clone(); }
		finally { DestroyIcon(handle); }
	}

	private sealed class MaterialTrayRenderer : ToolStripProfessionalRenderer
	{
		public MaterialTrayRenderer() : base(new MaterialTrayColors()) { RoundedEdges = false; }
	}

	private sealed class MaterialTrayColors : ProfessionalColorTable
	{
		private static ExpressiveTheme Theme => ExpressiveTheme.Current;
		public override Color ToolStripDropDownBackground => Theme.Surface;
		public override Color MenuItemSelected => Theme.Container;
		public override Color MenuItemBorder => Theme.Outline;
		public override Color MenuBorder => Theme.Outline;
		public override Color ImageMarginGradientBegin => Theme.Surface;
		public override Color ImageMarginGradientMiddle => Theme.Surface;
		public override Color ImageMarginGradientEnd => Theme.Surface;
		public override Color SeparatorLight => Theme.Surface;
		public override Color SeparatorDark => Theme.Outline;
	}

	protected override void SetVisibleCore(bool value)
	{
		if (hidden && !IsHandleCreated)
		{
			CreateHandle();
			value = false;
		}
		base.SetVisibleCore(value);
	}

	private async void PickWallpaper()
	{
		if (panel.PhotoBusy || IsDisposed) return;
		panel.PhotoBusy = true;
		panel.Redraw();
		try
		{
			ShowWindow();
			using var dialog = new OpenFileDialog
			{
				Title = L.T("Choisir un fond", "Choose a background"),
				Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp;*.gif",
				RestoreDirectory = true,
				CheckFileExists = true
			};
			if (dialog.ShowDialog(this) != DialogResult.OK) return;
			string path = dialog.FileName;
			bool first = !Wallpaper.Active;
			var next = await System.Threading.Tasks.Task.Run(() => Wallpaper.Read(path, true));
			if (IsDisposed) { next.Dispose(); return; }
			Wallpaper.Use(next);
			if (first) Settings.MatchImage = true;
			panel.PhotoError = false;
			Settings.Save(engine);
		}
		catch (Exception error) when (Wallpaper.ImageError(error) || error is Win32Exception)
		{
			panel.PhotoError = true;
		}
		finally
		{
			panel.PhotoBusy = false;
			panel.Redraw();
		}
	}

	private void ShowWindow()
	{
		hidden = false;
		Show();
		if (WindowState == FormWindowState.Minimized)
		{
			WindowState = FormWindowState.Normal;
		}
		Activate();
		panel.Redraw();
		Invalidate();
	}

	private void HideToTray()
	{
		Hide();
		if (!told)
		{
			told = true;
			tray.ShowBalloonTip(3000, L.T("MixMic continue en arrière-plan", "MixMic keeps running in the background"), L.T("Cliquez sur son icône pour le rouvrir ; Quitter est dans son menu.", "Click its icon to reopen it; Quit is in its menu."), ToolTipIcon.None);
		}
	}

	private void Quit()
	{
		quitting = true;
		Close();
	}

	private void Restart(string exe)
	{
		if (!restarting)
		{
			restarting = true;
			bool flag = Visible && WindowState != FormWindowState.Minimized;
			try
			{
				Process.Start(exe, "--wait " + Process.GetCurrentProcess().Id + (flag ? "" : " --tray") + (byVr ? " --vr" : ""));
			}
			catch (Win32Exception)
			{
				restarting = false;
				return;
			}
			Quit();
		}
	}

	private void WatchUpdates()
	{
		updater.CheckDaily();
		wristView.UpdateVersion = panel.PendingVersion;
		if (panel.PendingVersion != "" && Settings.NotifiedVersion != updater.Latest)
		{
			Settings.NotifiedVersion = updater.Latest;
			Settings.Save(engine);
			try
			{
				tray.ShowBalloonTip(5000, L.F("MixMic {0} est disponible", "MixMic {0} is available", updater.Latest),
					L.T("Clique ici ou ouvre Réglages › À propos.", "Click here, or Settings › About."), ToolTipIcon.Info);
			}
			catch (Win32Exception) { /* The in-app banner remains available. */ }
		}
		if (updater.State == Updater.Ready && !restarting)
		{
			try
			{
				bool trayMode = !Visible || WindowState == FormWindowState.Minimized;
				updater.StartInstall(trayMode, byVr);
				restarting = true;
				Quit();
			}
			catch (Exception)
			{
			}
		}
	}

	protected override void OnResize(EventArgs e)
	{
		base.OnResize(e);
		if (panel != null && Capture) Capture = false;
		if (WindowState == FormWindowState.Minimized && Visible)
		{
			HideToTray();
		}
		Invalidate();
	}

	protected override void OnFormClosing(FormClosingEventArgs e)
	{
		if (!quitting && Settings.CloseToTray && e.CloseReason == CloseReason.UserClosing)
		{
			e.Cancel = true;
			HideToTray();
		}
		else
		{
			base.OnFormClosing(e);
		}
	}

	protected override void OnHandleCreated(EventArgs e)
	{
		base.OnHandleCreated(e);
		int v = 1;
		DwmSetWindowAttribute(Handle, 20, ref v, 4);
		ApplyCaptionTheme();
	}

	private void ApplyCaptionTheme()
	{
		appliedTheme = ExpressiveTheme.Current;
		if (!IsHandleCreated) return;
		int caption = ColorTranslator.ToWin32(appliedTheme.Background);
		int text = ColorTranslator.ToWin32(appliedTheme.Text);
		DwmSetWindowAttribute(Handle, 35, ref caption, 4);
		DwmSetWindowAttribute(Handle, 36, ref text, 4);
	}

	private Point Map(Point p)
	{
		Rectangle viewport = Viewport();
		return new Point((p.X - viewport.X) * Panel.Width / Math.Max(1, viewport.Width),
			(p.Y - viewport.Y) * Panel.Height / Math.Max(1, viewport.Height));
	}

	private Rectangle Viewport()
	{
		double scale = Math.Min((double)ClientSize.Width / Panel.Width, (double)ClientSize.Height / Panel.Height);
		int width = (int)(Panel.Width * scale), height = (int)(Panel.Height * scale);
		return new Rectangle((ClientSize.Width - width) / 2, (ClientSize.Height - height) / 2, width, height);
	}

	protected override void OnMouseDown(MouseEventArgs e)
	{
		if (e.Button == MouseButtons.Left)
		{
			Capture = true;
			panel.Pointer(Map(e.Location), down: true);
			WakeMotion();
		}
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		panel.Pointer(Map(e.Location), down: false);
		if (Capture) WakeMotion();
	}

	protected override void OnMouseUp(MouseEventArgs e)
	{
		if (e.Button != MouseButtons.Left || !Capture) return;
		panel.Pointer(Map(e.Location), down: false);
		panel.Up();
		Capture = false;
		WakeMotion();
	}

	protected override void OnMouseCaptureChanged(EventArgs e)
	{
		base.OnMouseCaptureChanged(e);
		if (!Capture) panel?.CancelPointer();
	}

	protected override bool ProcessCmdKey(ref Message message, Keys keyData)
	{
		Keys key = keyData & Keys.KeyCode;
		if (panel != null && panel.Key(key, (keyData & Keys.Shift) != 0))
		{
			if (key == Keys.Escape && Capture) Capture = false;
			WakeMotion();
			return true;
		}
		return base.ProcessCmdKey(ref message, keyData);
	}

	protected override void WndProc(ref Message message)
	{
		base.WndProc(ref message);
		// Ask the supervisor to rescan after a hardware change. No device
		// enumeration or audio initialization on the window thread.
		if (message.Msg == 0x0219 && message.WParam.ToInt64() == 7 && engine != null)
			engine.Dirty = true;
		if (message.Msg == MotionPreferences.SettingsChangedMessage)
		{
			MotionPreferences.Refresh();
			panel?.Redraw();
			if (Visible || vr.Connected) WakeMotion();
		}
	}

	private void WakeMotion()
	{
		if (timer.Enabled && timer.Interval > 15) timer.Interval = 15;
	}

	protected override void OnMouseLeave(EventArgs e)
	{
		panel.Leave();
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		e.Graphics.Clear(ExpressiveTheme.Current.Background);
		panel?.Paint(e.Graphics, Viewport());
	}

	protected override void OnFormClosed(FormClosedEventArgs e)
	{
		timer.Stop();
		tray.Visible = false;
		tray.Icon?.Dispose();
		tray.Dispose();
		Settings.Save(engine);
		vr.Dev.Flush();
		vr.Close();
		islandServer.Dispose();
		lyrics.Dispose();
		media.Dispose();
		perf.Dispose();
		engine.Dispose();
		wristView.Dispose();
		panel.Dispose();
		Wallpaper.Use(null);
		base.OnFormClosed(e);
	}

	// Boost only a normal process and only for the lifetime of the VR session.
	// Keep any priority chosen explicitly by the user. Audio uses MMCSS separately.
	private void UpdateVrPriority(bool active)
	{
		if (lastVrActive == active) return;
		lastVrActive = active;
		try
		{
			using var process = Process.GetCurrentProcess();
			if (active && process.PriorityClass == ProcessPriorityClass.Normal)
			{
				process.PriorityClass = ProcessPriorityClass.AboveNormal;
				vrPriorityOwned = true;
			}
			else if (!active && vrPriorityOwned && process.PriorityClass == ProcessPriorityClass.AboveNormal)
				process.PriorityClass = ProcessPriorityClass.Normal;
		}
		catch (Exception error) when (error is Win32Exception || error is InvalidOperationException ||
			error is NotSupportedException || error is System.Security.SecurityException) { }
		if (!active) vrPriorityOwned = false;
	}

	private void Tick(object s, EventArgs e)
	{
		long frameStart=Stopwatch.GetTimestamp();
		if (appliedTheme != ExpressiveTheme.Current)
		{
			ApplyCaptionTheme();
			menu.ForeColor = appliedTheme.Text;
		}
		if (DateTime.UtcNow >= nextCheck)
		{
			nextCheck = DateTime.UtcNow.AddSeconds(2.5);
			WatchUpdates();
			if (JustUpdated && checks == 1)
			{
				JustUpdated = false;
				tray.ShowBalloonTip(4000, L.F("MixMic {0} est installé", "MixMic {0} is installed", Net.Version), L.T("Vos réglages sont conservés.", "Your settings are kept."), ToolTipIcon.None);
			}
			vr.TryConnect();
			vr.Trim();
			panel.Auto = vr.AutoLaunch;
			panel.RoundCorners = vr.Connected;
			if ((panel.Image.Width != Panel.Width) != vr.Connected)
			{
				panel.SetScale(vr.Connected ? 1.25f : 1f);
				vrRect = Full;
			}
			panel.NoiseSuppression = ReadNoiseSuppression();
			panel.OutputName = Wasapi.DefaultOutput(out var bluetooth);
			panel.OutputBluetooth = bluetooth;
			panel.CableBuffer = ReadCableBuffer();
			panel.StartWithWindows = Startup.Enabled;
			perf.SourceExe = engine.SourceApp + ".exe";
			perf.SourceTitle = (engine.SourceIsCable ? "VB-Cable" : engine.SourceApp);
			string text = "MixMic · " + (engine.Enabled ? L.T("musique transmise", "music on") : L.T("musique non transmise", "music off")) + (engine.VoiceMuted ? L.T(" · micro coupé", " · mic muted") : "");
			tray.Text = ((text.Length > 63) ? (text.Substring(0, 62) + "…") : text);
			checks++;
		}
		media.App = engine.SourceIsCable ? "" : engine.SourceApp;
		vr.Pump();
		vr.SampleScene(perf.Frames,frameStart);
		wristView.RenderPressure=perf.Frames.Level;
		UpdateVrPriority(vr.Connected);
		NotificationSound.MixTarget=engine.Device;
		NotificationSound.CableTarget=engine.CableInName;
		wristView.Inbox.BusyInVr=vr.Connected && perf.VrChatPid>0 && engine.Enabled;
		islandServer.UpdateSources();
		vr.TickSignal();
		wristView.Inbox.Expire(Stopwatch.GetTimestamp());
		int wristHand = wristView.Adjusting ? wristView.CalibrationHand : Settings.Wrist;
		perf.WatchVrChat = vr.Connected && wristHand != 0;
		long servicesDone=Stopwatch.GetTimestamp();
		vr.UpdateWrist(wristHand, wristView, perf.VrChatPid);
		bool flag = Visible && WindowState != FormWindowState.Minimized;
		bool isVisible = vr.IsVisible;
		perf.Detailed = (flag || isVisible) && panel.Tab == 6;
		// Limit the unfocused PC mirror independently of wrist input and rendering.
		bool background = !isVisible && !ContainsFocus && !Capture && (!panel.Busy || vr.Connected);
		long paintTime = Stopwatch.GetTimestamp();
		if (isVisible || (flag && (!background || paintTime >= nextBackgroundPaint)))
		{
			nextBackgroundPaint = paintTime + Stopwatch.Frequency / (perf.Frames.Level==0 ? 10 : 5);
			var changes=panel.Update();
			if(flag && changes.Count!=0)Invalidate();
			for(int i=0;i<changes.Count;i++)
			{
				var item=changes[i];
				vrRect = (vrRect.IsEmpty ? item : Rectangle.Union(vrRect, item));
			}
		}
		if (isVisible)
		{
			vr.Draw(panel.Image, panel.Pixels(vrRect));
			vrRect = Rectangle.Empty;
		}
		else
		{
			vrRect = Full;
		}
		int num;
		perf.Frames.Observe(frameStart,servicesDone,paintTime,Stopwatch.GetTimestamp(),
			flag || isVisible || vr.WristShown);
		if (!flag && !isVisible)
		{
			num = vr.Connected && wristHand > 0 ? (vr.WristShown ? 33 : 50) : 200;
		}
		else
		{
			num = panel.Busy ? 15 : background && (!vr.Connected || wristHand == 0) ? 100 : 45;
		}
		if (vr.WristAnimating || (vr.WristShown && (wristView.CursorPoint.HasValue || wristView.Grabbing)))
			num = Math.Min(16, num);
		else if (vr.WristShown && wristView.IsAnimating)
			num = Math.Min(wristView.Starting || vr.WristCompatibility ? 33 : 16, num);
		else if (vr.WristShown && wristView.MeterActive)
			num = Math.Min(33, num);
		// Acquisition hides the watch, so its polling cadence cannot depend on WristShown.
		if (vr.Stereo.Measuring || (vr.Stereo.Applied && vr.WristShown))
			num = Math.Min(num, 12);
		else if (vr.PrototypeA && vr.WristShown)
			num = Math.Min(num, 10);
		// Never trade input, calibration or pose acquisition for visual work.
		num=perf.Frames.Interval(num,num<=12 || vr.WristAnimating ||
			wristView.CursorPoint.HasValue || wristView.Grabbing || Capture || isVisible);
		if (timer.Interval != num)
		{
			timer.Interval = num;
		}
	}

	private static int ReadCableBuffer()
	{
		using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\VB-Audio\\Cable");
		object obj = registryKey?.GetValue("VBAudioCableWDM_Latency");
		return (obj is int) ? ((int)obj) : 0;
	}

	private static bool ReadNoiseSuppression()
	{
		using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\VRChat\\VRChat");
		object obj = registryKey?.GetValue("VRC_INPUT_MIC_NOISE_SUPPRESSION_h2093770996");
		return obj is int && (int)obj == 1;
	}
}
