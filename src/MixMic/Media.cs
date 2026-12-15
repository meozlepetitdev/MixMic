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

	public volatile Bitmap Cover;

	public volatile string Error = "";

	public volatile string App = "Spotify";

	private readonly Thread thread;

	private readonly AutoResetEvent wake = new AutoResetEvent(initialState: false);

	private volatile bool stop;

	private readonly Queue<Func<GlobalSystemMediaTransportControlsSession, IAsyncOperation<bool>>> commands = new Queue<Func<GlobalSystemMediaTransportControlsSession, IAsyncOperation<bool>>>();

	private GlobalSystemMediaTransportControlsSessionManager manager;

	private string coverKey = "";

	private int coverHash;

	private int coverTries;

	private DateTime holdUntil;

	private Bitmap retired;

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

	public void Seek(double seconds)
	{
		NowPlaying now = Now;
		if (now != null && now.CanSeek)
		{
			NowPlaying nowPlaying = new NowPlaying();
			nowPlaying.Title = now.Title;
			nowPlaying.Artist = now.Artist;
			nowPlaying.Album = now.Album;
			nowPlaying.Playing = now.Playing;
			nowPlaying.CanSeek = true;
			nowPlaying.Duration = now.Duration;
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
				Now = null;
				manager = null;
			}
			wake.WaitOne(400);
		}
	}

	private void Step()
	{
		if (manager == null)
		{
			manager = Get(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
		}
		GlobalSystemMediaTransportControlsSession globalSystemMediaTransportControlsSession = null;
		string app = App;
		if (app != "")
		{
			foreach (GlobalSystemMediaTransportControlsSession session in manager.GetSessions())
			{
				if (session.SourceAppUserModelId.IndexOf(app, StringComparison.OrdinalIgnoreCase) >= 0)
				{
					globalSystemMediaTransportControlsSession = session;
					break;
				}
			}
		}
		if (globalSystemMediaTransportControlsSession == null)
		{
			lock (commands)
			{
				commands.Clear();
			}
			Now = null;
			Cover = null;
			coverKey = "";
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
				goto IL_00ff;
			}
			IL_00ff:
			Get(func(globalSystemMediaTransportControlsSession));
		}
		GlobalSystemMediaTransportControlsSessionMediaProperties globalSystemMediaTransportControlsSessionMediaProperties = Get(globalSystemMediaTransportControlsSession.TryGetMediaPropertiesAsync());
		GlobalSystemMediaTransportControlsSessionPlaybackInfo playbackInfo = globalSystemMediaTransportControlsSession.GetPlaybackInfo();
		GlobalSystemMediaTransportControlsSessionTimelineProperties timelineProperties = globalSystemMediaTransportControlsSession.GetTimelineProperties();
		NowPlaying nowPlaying = new NowPlaying();
		nowPlaying.Title = globalSystemMediaTransportControlsSessionMediaProperties.Title ?? "";
		nowPlaying.Artist = globalSystemMediaTransportControlsSessionMediaProperties.Artist ?? "";
		nowPlaying.Album = globalSystemMediaTransportControlsSessionMediaProperties.AlbumTitle ?? "";
		nowPlaying.Playing = playbackInfo.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
		nowPlaying.Duration = (timelineProperties.EndTime - timelineProperties.StartTime).TotalSeconds;
		nowPlaying.Position = (timelineProperties.Position - timelineProperties.StartTime).TotalSeconds;
		nowPlaying.At = timelineProperties.LastUpdatedTime.UtcDateTime;
		nowPlaying.CanSeek = playbackInfo.Controls.IsPlaybackPositionEnabled && nowPlaying.Duration > 0.0;
		NowPlaying now = Now;
		if (now == null || DateTime.UtcNow > holdUntil || now.Title != nowPlaying.Title)
		{
			Now = nowPlaying;
		}
		LoadCover(globalSystemMediaTransportControlsSessionMediaProperties, nowPlaying.Title + "\n" + nowPlaying.Artist + "\n" + globalSystemMediaTransportControlsSessionMediaProperties.AlbumTitle);
	}

	private void LoadCover(GlobalSystemMediaTransportControlsSessionMediaProperties p, string key)
	{
		if (key != coverKey)
		{
			coverKey = key;
			coverTries = 0;
		}
		if (coverTries >= 6)
		{
			return;
		}
		coverTries++;
		if (p.Thumbnail == null)
		{
			if (coverTries == 6)
			{
				Cover = null;
				coverHash = 0;
			}
			return;
		}
		byte[] array;
		using (IRandomAccessStreamWithContentType randomAccessStreamWithContentType = Get(p.Thumbnail.OpenReadAsync()))
		{
			using DataReader dataReader = new DataReader(randomAccessStreamWithContentType.GetInputStreamAt(0uL));
			if (randomAccessStreamWithContentType.Size == 0 || randomAccessStreamWithContentType.Size > 8000000)
			{
				return;
			}
			DataReaderLoadOperation dataReaderLoadOperation = dataReader.LoadAsync((uint)randomAccessStreamWithContentType.Size);
			Wait(dataReaderLoadOperation);
			array = new byte[dataReaderLoadOperation.GetResults()];
			dataReader.ReadBytes(array);
		}
		int num = 17;
		byte[] array2 = array;
		foreach (byte b in array2)
		{
			num = num * 31 + b;
		}
		if (num != coverHash || Cover == null)
		{
			Bitmap cover;
			using (Image img = Image.FromStream(new MemoryStream(array)))
			{
				cover = Rounded(img);
			}
			if (retired != null)
			{
				retired.Dispose();
			}
			retired = Cover;
			Cover = cover;
			coverHash = num;
		}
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
