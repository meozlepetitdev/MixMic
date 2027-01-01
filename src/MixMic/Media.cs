using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace MixMic;

internal class Media : IDisposable
{
	public const int CoverSize = 160;

	public volatile NowPlaying Now;

	private readonly object coverLock = new object();

	public Bitmap Cover { get; private set; }
	internal volatile ExpressiveTheme CoverPalette;
	internal volatile LyricPalette LyricsPalette;

	public volatile string Error = "";

	public volatile string App = "Spotify";

	private readonly Thread thread;

	private readonly AutoResetEvent wake = new AutoResetEvent(initialState: false);

	private volatile bool stop;

	private readonly Queue<Func<GlobalSystemMediaTransportControlsSession, IAsyncOperation<bool>>> commands = new Queue<Func<GlobalSystemMediaTransportControlsSession, IAsyncOperation<bool>>>();

	private GlobalSystemMediaTransportControlsSessionManager manager;

	private GlobalSystemMediaTransportControlsSession session;

	private string selectedApp = "";

	private int sessionsDirty = 1;

	private int propertiesDirty = 1;

	private int playbackDirty = 1;

	private string coverKey = "";

	private DateTime holdUntil;

	public Media()
	{
		thread = new Thread(Run);
		thread.IsBackground = true;
		thread.SetApartmentState(ApartmentState.MTA);
	}

	public void Start()
	{
		thread.Start();
	}

	public void Dispose()
	{
		stop = true;
		wake.Set();
		if (thread.IsAlive)
		{
			thread.Join(2000);
		}
	}

	private void Send(Func<GlobalSystemMediaTransportControlsSession, IAsyncOperation<bool>> c)
	{
		lock (commands)
		{
			commands.Enqueue(c);
		}
		wake.Set();
	}

	public void Toggle()
	{
		Send((GlobalSystemMediaTransportControlsSession s) => s.TryTogglePlayPauseAsync());
	}

	public void Next()
	{
		Send((GlobalSystemMediaTransportControlsSession s) => s.TrySkipNextAsync());
	}

	public void Previous()
	{
		Send((GlobalSystemMediaTransportControlsSession s) => s.TrySkipPreviousAsync());
	}

	public bool DrawCover(Graphics graphics, Rectangle area, Bitmap expected)
	{
		lock (coverLock)
		{
			if (Cover == null || Cover != expected)
				return false;
			graphics.DrawImage(Cover, area);
			return true;
		}
	}

	internal void SetCover(Bitmap value)
	{
		// Once per cover on the metadata thread, never per frame on the wrist.
		var palette=value==null?null:ExpressiveTheme.FromCover(Wallpaper.Dominant(value,true));
		var accents=value==null?null:new LyricPalette(value);
		lock (coverLock)
		{
			Bitmap previous = Cover;
			Cover = value;
			CoverPalette=palette;
			LyricsPalette=accents;
			previous?.Dispose();
		}
	}

	public void Seek(double seconds)
	{
		NowPlaying now = Now;
		if (now != null && now.CanSeek)
		{
			seconds = Math.Max(0, Math.Min(now.Duration, seconds));
			NowPlaying nowPlaying = now.Copy();
			nowPlaying.Position = seconds;
			nowPlaying.At = DateTime.UtcNow;
			holdUntil = DateTime.UtcNow.AddSeconds(1.5);
			Now = nowPlaying;
			long ticks = (long)(seconds * 10000000.0);
			Send((GlobalSystemMediaTransportControlsSession s) => s.TryChangePlaybackPositionAsync(ticks));
		}
	}

	private static void Wait(IAsyncInfo o)
	{
		DateTime dateTime = DateTime.UtcNow.AddSeconds(3.0);
		while (o.Status == AsyncStatus.Started)
		{
			if (DateTime.UtcNow > dateTime)
			{
				o.Cancel();
				throw new TimeoutException(L.T("Windows ne répond pas", "Windows is not responding"));
			}
			Thread.Sleep(3);
		}
	}

	private static T Get<T>(IAsyncOperation<T> o)
	{
		Wait(o);
		return o.GetResults();
	}

	private void Run()
	{
		try
		{
			while (!stop)
			{
				try
				{
					Step();
					Error = "";
				}
				catch (Exception ex)
				{
					Error = ex.Message;
					ResetManager();
				}
				// App is a public setting and can change without a WinRT event.
				wake.WaitOne(1000);
			}
		}
		finally { ResetManager(); }
	}

	private void SessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, object args)
	{
		Interlocked.Exchange(ref sessionsDirty, 1);
		wake.Set();
	}

	private void PropertiesChanged(GlobalSystemMediaTransportControlsSession sender, object args)
	{
		Interlocked.Exchange(ref propertiesDirty, 1);
		wake.Set();
	}

	private void PlaybackChanged(GlobalSystemMediaTransportControlsSession sender, object args)
	{
		Interlocked.Exchange(ref playbackDirty, 1);
		wake.Set();
	}

	private void UnsubscribeSession()
	{
		if (session == null) return;
		try
		{
			session.MediaPropertiesChanged -= PropertiesChanged;
			session.PlaybackInfoChanged -= PlaybackChanged;
			session.TimelinePropertiesChanged -= PlaybackChanged;
		}
		catch (Exception) { }
		session = null;
	}

	private void ResetManager()
	{
		UnsubscribeSession();
		if (manager != null)
		{
			try
			{
				manager.SessionsChanged -= SessionsChanged;
				manager.CurrentSessionChanged -= SessionsChanged;
			}
			catch (Exception) { }
		}
		manager = null;
		Now = null;
		SetCover(null);
		coverKey = "";
		Interlocked.Exchange(ref sessionsDirty, 1);
	}

	private void Step()
	{
		if (manager == null)
		{
			manager = Get(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
			manager.SessionsChanged += SessionsChanged;
			manager.CurrentSessionChanged += SessionsChanged;
			Interlocked.Exchange(ref sessionsDirty, 1);
		}
		string app = App;
		if (Interlocked.Exchange(ref sessionsDirty, 0) != 0 || selectedApp != app)
		{
			selectedApp = app;
			GlobalSystemMediaTransportControlsSession candidate = null;
			if (!string.IsNullOrEmpty(app))
			{
				foreach (GlobalSystemMediaTransportControlsSession s in manager.GetSessions())
				{
					if ((s.SourceAppUserModelId ?? "").IndexOf(app, StringComparison.OrdinalIgnoreCase) >= 0)
					{
						candidate = s;
						break;
					}
				}
			}
			candidate = candidate ?? manager.GetCurrentSession();
			// Refresh the session on topology changes, even when its app ID is unchanged.
			UnsubscribeSession();
			session = candidate;
			if (session != null)
			{
				session.MediaPropertiesChanged += PropertiesChanged;
				session.PlaybackInfoChanged += PlaybackChanged;
				session.TimelinePropertiesChanged += PlaybackChanged;
				Interlocked.Exchange(ref propertiesDirty, 1);
				Interlocked.Exchange(ref playbackDirty, 1);
			}
			else
			{
				Now = null;
				SetCover(null);
				coverKey = "";
			}
		}
		if (session == null)
		{
			lock (commands)
			{
				commands.Clear();
			}
			return;
		}
		while (true)
		{
			Func<GlobalSystemMediaTransportControlsSession, IAsyncOperation<bool>> func;
			lock (commands)
			{
				if (commands.Count == 0)
				{
					break;
				}
				func = commands.Dequeue();
			}
			Get(func(session));
			Interlocked.Exchange(ref playbackDirty, 1);
		}
		bool metadataChanged = Interlocked.Exchange(ref propertiesDirty, 0) != 0 || Now == null;
		Interlocked.Exchange(ref playbackDirty, 0);
		// Timeline events are not delivered reliably by every player. Refresh the
		// inexpensive playback state once per second as a fallback.
		NowPlaying nowPlaying = Now?.Copy() ?? new NowPlaying();
		if (metadataChanged)
		{
			GlobalSystemMediaTransportControlsSessionMediaProperties p = Get(session.TryGetMediaPropertiesAsync());
			nowPlaying.Title = p.Title ?? "";
			nowPlaying.Artist = p.Artist ?? "";
			nowPlaying.Album = p.AlbumTitle ?? "";
			nowPlaying.AppId = session.SourceAppUserModelId ?? "";
			string key = nowPlaying.AppId + "\n" + nowPlaying.Title + "\n" + nowPlaying.Artist + "\n" + nowPlaying.Album;
			if (key != coverKey || Cover == null)
			{
				// Keep the last frame intact while Windows reads the next thumbnail.
				Bitmap next=null;
				try { next=LoadCover(p); }
				catch (Exception) { /* Artwork is optional. */ }
				SetCover(next);
				coverKey = key;
			}
		}
		GlobalSystemMediaTransportControlsSessionPlaybackInfo playbackInfo = session.GetPlaybackInfo();
		GlobalSystemMediaTransportControlsSessionTimelineProperties timelineProperties = session.GetTimelineProperties();
		nowPlaying.Playing = playbackInfo.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
		nowPlaying.Duration = (timelineProperties.EndTime - timelineProperties.StartTime).TotalSeconds;
		nowPlaying.Position = (timelineProperties.Position - timelineProperties.StartTime).TotalSeconds;
		nowPlaying.At = timelineProperties.LastUpdatedTime.UtcDateTime;
		if (nowPlaying.At == DateTime.MinValue || nowPlaying.At > DateTime.UtcNow)
			nowPlaying.At = DateTime.UtcNow;
		nowPlaying.CanSeek = playbackInfo.Controls.IsPlaybackPositionEnabled && nowPlaying.Duration > 0.0;
		nowPlaying.CanToggle = playbackInfo.Controls.IsPlayEnabled || playbackInfo.Controls.IsPauseEnabled;
		nowPlaying.CanPrevious = playbackInfo.Controls.IsPreviousEnabled;
		nowPlaying.CanNext = playbackInfo.Controls.IsNextEnabled;
		NowPlaying now = Now;
		if (now == null || DateTime.UtcNow > holdUntil || now.Title != nowPlaying.Title || now.Artist != nowPlaying.Artist || now.Playing != nowPlaying.Playing)
		{
			Now = nowPlaying;
		}
	}

	private static Bitmap LoadCover(GlobalSystemMediaTransportControlsSessionMediaProperties p)
	{
		if (p.Thumbnail == null)
		{
			return null;
		}
		byte[] array;
		using (IRandomAccessStreamWithContentType randomAccessStreamWithContentType = Get(p.Thumbnail.OpenReadAsync()))
		{
			using DataReader dataReader = new DataReader(randomAccessStreamWithContentType.GetInputStreamAt(0uL));
			if (randomAccessStreamWithContentType.Size == 0 || randomAccessStreamWithContentType.Size > 8000000)
			{
				return null;
			}
			DataReaderLoadOperation dataReaderLoadOperation = dataReader.LoadAsync((uint)randomAccessStreamWithContentType.Size);
			Wait(dataReaderLoadOperation);
			array = new byte[dataReaderLoadOperation.GetResults()];
			dataReader.ReadBytes(array);
		}
		Bitmap cover;
		using (MemoryStream stream = new MemoryStream(array))
		using (Image img = Image.FromStream(stream))
		{
			cover = Rounded(img);
		}
		return cover;
	}

	public static Bitmap Rounded(Image img)
	{
		Bitmap bitmap = new Bitmap(200, 200);
		using Bitmap bitmap2 = new Bitmap(200, 200);
		using (Graphics graphics = Graphics.FromImage(bitmap2))
		{
			graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
			graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
			int num = Math.Min(img.Width, img.Height);
			graphics.DrawImage(img, new Rectangle(0, 0, 200, 200), new Rectangle((img.Width - num) / 2, (img.Height - num) / 2, num, num), GraphicsUnit.Pixel);
		}
		using Graphics graphics2 = Graphics.FromImage(bitmap);
		using TextureBrush brush = new TextureBrush(bitmap2);
		using GraphicsPath path = Panel.RoundPath(new RectangleF(0f, 0f, 200f, 200f), 8.75f);
		graphics2.SmoothingMode = SmoothingMode.AntiAlias;
		graphics2.FillPath(brush, path);
		return bitmap;
	}
}
