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

	private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();

	private readonly NotifyIcon tray = new NotifyIcon();

	private readonly ContextMenuStrip menu = new ContextMenuStrip();

	private ToolStripMenuItem itemSend;

	private ToolStripMenuItem itemListen;

	private ToolStripMenuItem itemMute;

	private static readonly Rectangle Full = new Rectangle(0, 0, 1280, 720);

	private Rectangle vrRect = Full;

	private DateTime nextCheck;

	private int checks;

	private bool hidden;

	private bool quitting;

	private bool told;

	private bool restarting;

	private readonly bool byVr;

	private string notified = "";

	private readonly Updater updater = new Updater();

	public static bool JustUpdated;

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

	public MainForm(bool startHidden, bool startedByVr)
	{
		MainForm mainForm = this;
		hidden = startHidden;
		byVr = startedByVr;
		engine = new Engine("Spotify", "Steam Streaming Microphone");
		panel = new Panel(engine, vr, media, perf);
		Settings.Load(engine);
		lyrics = new Lyrics(media);
		lyrics.Enabled = Settings.Lyrics;
		panel.Lyrics = lyrics;
		wristView = new WristView(engine, media);
		wristView.Lyrics = lyrics;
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
		SetStyle(ControlStyles.UserPaint | ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint, value: true);
		Text = "MixMic";
		ClientSize = (flag ? new Size(1280, 720) : new Size(960, 540));
		FormBorderStyle = FormBorderStyle.FixedSingle;
		MaximizeBox = false;
		StartPosition = FormStartPosition.CenterScreen;
		using (Bitmap bitmap = Panel.Icon(64, bar: false))
		{
			Icon = Icon.FromHandle(bitmap.GetHicon());
		}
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
		using (Bitmap bitmap = Panel.Icon(32, bar: false))
		{
			tray.Icon = Icon.FromHandle(bitmap.GetHicon());
		}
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
		itemListen = new ToolStripMenuItem(L.T("Écoute via MixMic", "Listen through MixMic"), null, (object param0, EventArgs param1) =>
		{
			engine.Listen = !engine.Listen;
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
		menu.Items.Add(itemListen);
		menu.Items.Add(itemMute);
		menu.Items.Add(new ToolStripSeparator());
		menu.Items.Add(L.T("Quitter", "Quit"), null, (object param0, EventArgs param1) =>
		{
			Quit();
		});
		menu.Opening += (object param0, CancelEventArgs param1) =>
		{
			itemSend.Checked = engine.Enabled;
			itemListen.Checked = engine.Listen;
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
			if (updater.State == 3)
			{
				panel.Tab = 9;
			}
			ShowWindow();
		};
		tray.Visible = true;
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
				Process.Start(exe, "--wait " + Process.GetCurrentProcess().Id + (flag ? "" : " --tray") + (byVr ? " --vr" : "") + ((updater.State == 5) ? " --updated" : ""));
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
		if (updater.State == 3 && notified != updater.Latest)
		{
			notified = updater.Latest;
			tray.ShowBalloonTip(5000, L.F("MixMic {0} est disponible", "MixMic {0} is available", updater.Latest), L.T("Cliquez ici, ou Paramètres › À propos.", "Click here, or Settings › About."), ToolTipIcon.None);
		}
		if (updater.State == 5 && !restarting)
		{
			try
			{
				Restart(updater.Apply());
			}
			catch (Exception)
			{
			}
		}
	}

	protected override void OnResize(EventArgs e)
	{
		base.OnResize(e);
		if (WindowState == FormWindowState.Minimized && Visible)
		{
			HideToTray();
		}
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
	}

	private Point Map(Point p)
	{
		return new Point(p.X * 1280 / ClientSize.Width, p.Y * 720 / ClientSize.Height);
	}

	protected override void OnMouseDown(MouseEventArgs e)
	{
		if (e.Button == MouseButtons.Left)
		{
			panel.Pointer(Map(e.Location), down: true);
		}
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		panel.Pointer(Map(e.Location), down: false);
	}

	protected override void OnMouseUp(MouseEventArgs e)
	{
		panel.Up();
	}

	protected override void OnMouseLeave(EventArgs e)
	{
		panel.Leave();
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		IntPtr hdc = e.Graphics.GetHdc();
		try
		{
			panel.Paint(hdc, e.ClipRectangle, ClientSize);
		}
		finally
		{
			e.Graphics.ReleaseHdc(hdc);
		}
	}

	protected override void OnFormClosed(FormClosedEventArgs e)
	{
		timer.Stop();
		tray.Visible = false;
		tray.Dispose();
		Settings.Save(engine);
		vr.Close();
		lyrics.Dispose();
		media.Dispose();
		perf.Dispose();
		engine.Dispose();
		wristView.Dispose();
		base.OnFormClosed(e);
	}

	private void Tick(object s, EventArgs e)
	{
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
			if (panel.Image.Width != 1280 != vr.Connected)
			{
				panel.SetScale(vr.Connected ? 1.25f : 1f);
				vrRect = Full;
			}
			panel.NoiseSuppression = ReadNoiseSuppression();
			panel.OutputName = Wasapi.DefaultOutput(out var bluetooth);
			panel.OutputBluetooth = bluetooth;
			panel.CableBuffer = ReadCableBuffer();
			panel.StartWithWindows = Startup.Enabled;
			media.App = (engine.SourceIsCable ? "" : engine.SourceApp);
			perf.SourceExe = engine.SourceApp + ".exe";
			perf.SourceTitle = (engine.SourceIsCable ? "VB-Cable" : engine.SourceApp);
			string text = "MixMic · " + (engine.Enabled ? L.T("musique transmise", "music on") : L.T("musique non transmise", "music off")) + (engine.VoiceMuted ? L.T(" · micro coupé", " · mic muted") : "");
			tray.Text = ((text.Length > 63) ? (text.Substring(0, 62) + "…") : text);
			if (++checks == 3)
			{
				GC.Collect();
			}
		}
		vr.Pump();
		vr.UpdateWrist(Settings.Wrist, wristView);
		bool flag = Visible && WindowState != FormWindowState.Minimized;
		bool isVisible = vr.IsVisible;
		perf.Detailed = (flag || isVisible) && panel.Tab == 6;
		if (!flag && !isVisible)
		{
			panel.PreviewWanted = false;
		}
		bool flag2 = panel.PreviewWanted && panel.Tab == 2 && panel.EqTarget == 0;
		if (flag2 != engine.Preview)
		{
			engine.Preview = flag2;
			engine.Dirty = true;
		}
		if (flag || isVisible)
		{
			foreach (Rectangle item in panel.Update())
			{
				if (flag && ClientSize.Width == 1280)
				{
					Invalidate(item);
				}
				else if (flag)
				{
					Invalidate();
				}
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
		if (!flag && !isVisible)
		{
			num = ((vr.Connected && Settings.Wrist > 0) ? 45 : 200);
		}
		else
		{
			num = (panel.Busy ? 15 : 45);
		}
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
