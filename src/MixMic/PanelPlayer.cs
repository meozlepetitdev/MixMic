using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MixMic;

internal sealed partial class Panel
{
	private readonly MaterialPaint.AlbumLandscape landscape = new MaterialPaint.AlbumLandscape();
	private int untimedPage;
	private LyricsSet previousUntimed;
	private double seekPreview = -1;
	private MotionSpring playbackShape;
	private MotionSpring trackEntry = new MotionSpring(1);
	private MotionSpring duckExpansion;
	private string lastArtist, lastTrackName;
	private bool playbackShapeReady;
	private string lastPlayerTitle;
	private int playerTitleSize = 49;
	private readonly LyricHighlight lyricHighlight = new LyricHighlight();
	private MotionSpring lyricScroll = new MotionSpring(-1);
	private (LyricsSet Set, NowPlaying Track, bool Matches) lyricMatch;
	private LyricsSet scrollingLyrics;
	private double lastLyricPosition;
	private long lastLyricFrame;
	private static readonly StringFormat LyricFormat = new StringFormat(StringFormat.GenericTypographic)
	{
		LineAlignment = StringAlignment.Center,
		Trimming = StringTrimming.EllipsisWord,
		FormatFlags = StringFormatFlags.LineLimit
	};

	private void DrawPlayer()
	{
		NowPlaying track = media.Now;
		bool playing = track?.Playing == true;
		float playTarget = playing ? 1 : 0;
		if (!playbackShapeReady)
		{
			playbackShape.Snap(playTarget);
			duckExpansion.Snap(engine.Duck ? 1 : 0);
		}
		playbackShapeReady = true;
		AdvanceControl(ref playbackShape, playTarget, MotionTokens.DesktopSpatialDefault);
		AdvanceControl(ref duckExpansion, engine.Duck ? 1 : 0, MotionTokens.DesktopSpatialDefault);
		if (lastTrackName != track?.Title || lastArtist != track?.Artist) trackEntry.Snap(0);
		lastArtist = track?.Artist;
		lastTrackName = track?.Title;
		AdvanceControl(ref trackEntry, 1, MotionTokens.DesktopSpatialSlow);

		Color paper = ExpressiveTheme.Blend(Theme.Accent, Color.White, .28f);
		Color print = Wallpaper.Active ? Theme.Text : Theme.OnAccent;
		if (Wallpaper.Active) paper = Theme.Background;
		Card(new RectangleF(32, 123, 754, 370), Wallpaper.Active ? Glass(Theme.Background) : paper, 46);
		GraphicsState album = g.Save();
		g.TranslateTransform(205, 279);
		float zoom = .82f + .18f * trackEntry.Value;
		g.ScaleTransform(zoom, zoom);
		g.TranslateTransform(-205, -279);
		DrawCoverTile(new Rectangle(66, 140, 278, 278));
		g.Restore(album);
		GraphicsState metadata = g.Save();
		g.TranslateTransform(18 * (1 - trackEntry.Value), 0);
		string device = track?.AppId ?? "";
		string source = string.IsNullOrWhiteSpace(device) ? engine.SourceIsCable ? "VB-Cable" : engine.SourceApp
			: device.IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0 ? "Spotify"
			: device.IndexOf("firefox", StringComparison.OrdinalIgnoreCase) >= 0 ? "Firefox"
			: device.IndexOf("chrome", StringComparison.OrdinalIgnoreCase) >= 0 ? "Chrome"
			: L.T("Lecteur Windows", "Windows media");
		string title = string.IsNullOrWhiteSpace(track?.Title) ? L.T("Rien à écouter", "Nothing playing") : track.Title;
		string artist = track?.Artist;
		if (string.IsNullOrWhiteSpace(artist) && track == null)
			artist = L.T("Lance un morceau pour commencer.", "Play a track to get started.");

		float sourceWidth = Math.Min(242, Math.Max(114, g.MeasureString(source, GetFont(16, 2)).Width + 53));
		Card(new RectangleF(370, 175, sourceWidth, 38), print, 19);
		Glyph(g, "music", 391, 194, 21, paper);
		Text(source, new RectangleF(409, 175, sourceWidth - 52, 38), 16, paper, true);
		var titleArea = new RectangleF(368, 216, 393, 136);
		if (lastPlayerTitle != title)
		{
			playerTitleSize = 50;
			while (playerTitleSize > 32)
			{
				g.MeasureString(title, GetFont(playerTitleSize, 2), titleArea.Size, LyricFormat, out int fitted, out _);
				if (fitted == title.Length) break;
				playerTitleSize -= 3;
			}
			lastPlayerTitle = title;
		}
		Text(title, titleArea, playerTitleSize, print, true, wrap: true);
		Text(artist, new RectangleF(371, 350, 380, 40), 23, Wallpaper.Active ? Theme.Alternate : print);
		g.Restore(metadata);

		bool sourceControl = engine.SourceFound && !engine.SourceIsCable;
		Button("track-prev", new RectangleF(32, 501, 198, 106), "", () => Transport("prev"), glyph: "prev",
			enabled: track?.CanPrevious ?? sourceControl, restRadius: 53, joinRight: true, persist: false);
		Button("track-play", new RectangleF(236, 501, 346, 106), "", () => Transport("play"), filled: true,
			glyph: playing ? "pause" : "play", enabled: track?.CanToggle ?? sourceControl,
			restRadius: 53 - 29 * playbackShape.Value, persist: false);
		Button("track-next", new RectangleF(588, 501, 198, 106), "", () => Transport("next"), glyph: "next",
			enabled: track?.CanNext ?? sourceControl, restRadius: 53, joinLeft: true, persist: false);

		double position = seekPreview >= 0 ? seekPreview : track?.Current ?? 0;
		double duration = track?.Duration ?? 0;
		RectangleF rail = new RectangleF(151, 443, 516, 14);
		if (track?.CanSeek == true && duration > 0)
		{
			Track("track-seek", rail, (float)(position / duration), value => seekPreview = duration * value, true,
				() =>
				{
					NowPlaying current = media.Now;
					if (seekPreview >= 0 && current?.CanSeek == true && current.AppId == track.AppId &&
						Lyrics.TrackKey(current) == Lyrics.TrackKey(track)) media.Seek(seekPreview);
					seekPreview = -1;
				}, persist: false, cancel: () => seekPreview = -1);
		}
		else
		{
			Card(rail, ExpressiveTheme.Blend(paper, print, .24f), 7);
			if (duration > 0) Card(new RectangleF(rail.X, rail.Y, rail.Width * Clamp((float)(position / duration)), 14), print, 7);
		}
		Text(track == null ? "—" : Time(position), new RectangleF(56, 437, 78, 26), 17, print, true, StringAlignment.Center);
		Text(duration > 0 ? Time(duration) : "—", new RectangleF(684, 437, 78, 26), 17, print, true, StringAlignment.Center);

		GraphicsState mixer = g.Save();
		g.TranslateTransform(0, (1 - mixerEntry.Value) * 7);
		DrawMixerControls();
		g.Restore(mixer);
	}

	private void DrawCoverTile(Rectangle art)
	{
		Bitmap cover = media.Cover;
		using var rosette = MaterialPaint.Rosette(art, playbackShape.Value);
		GraphicsState clip = g.Save();
		g.SetClip(rosette, CombineMode.Intersect);
		bool rendered = cover != null && media.DrawCover(g, art, cover);
		if (!rendered)
		{
			if (Wallpaper.Active) DrawWallpaperCover(art);
			else landscape.Draw(g, art, Theme);
		}
		g.Restore(clip);
	}

	private void DrawMixerControls()
	{
		RectangleF area = new RectangleF(804, 123, 444, 484);
		Card(area, Theme.SurfaceLow, 42);
		Text(L.T("Mixage", "Mixer"), new RectangleF(831, 132, 225, 50), 36, Theme.Alternate, true);
		int lit = engine.Enabled && engine.SourceFound ? (int)(Clamp(engine.Peak) * 16) : 0;
		for (int i = 0; i < 16; i++)
			Card(new RectangleF(1078 + i * 9, 146, 5, 24), i < lit ? Theme.Alternate : Theme.SecondaryContainer, 2.5f);
		float spotify = engine.Spotify.Gain;
		Card(new RectangleF(826, 185, 400, 76), Theme.TertiaryContainer, 25);
		if (spotify >= 0)
		{
			Slider("spotify-volume", new RectangleF(845, 193, 360, 60),
				engine.Spotify.Muted ? L.T("Spotify · Muet", "Spotify · Muted") : "Spotify · Windows",
				MusicLevel.Percent(spotify) / 100f, engine.Spotify.Request,
				cancel: () => engine.Spotify.RequestGain(spotify), persist: false);
		}
		else
		{
			Text("Spotify · Windows", new RectangleF(847, 194, 360, 26), 18, Theme.OnTertiaryContainer, true);
			Text(L.T("Lance un titre sur ce PC pour régler le son.", "Play a track on this PC to adjust the volume."),
				new RectangleF(847, 221, 360, 27), 15, Theme.OnTertiaryContainer);
		}
		string status = !engine.Enabled ? L.T("Envoi en pause", "Sending paused")
			: engine.SourceConflict ? L.T("Entrée et sortie sur le même câble", "Input and output share the cable")
			: !engine.SourceFound ? L.T("La source audio est absente", "Audio source missing")
			: !engine.MicFound ? L.T("Sortie micro indisponible", "Microphone output unavailable")
			: L.T("La musique passe dans le micro", "Music is routed to the microphone");
		MaterialPaint.Fill(g, new RectangleF(826, 269, 400, 68), 24, 24, 7, 7, Theme.SurfaceHigh);
		Toggle("send", new RectangleF(832, 270, 388, 66), L.T("Transmettre", "Send music"), status,
			engine.Enabled, () => engine.Enabled = !engine.Enabled);
		float expansion = Clamp(duckExpansion.Value);
		MaterialPaint.Fill(g, new RectangleF(826, 341, 400, 71), 7, 7, Theme.SurfaceHigh);
		MaterialPaint.Fill(g, new RectangleF(826, 416, 400, 51 + 63 * expansion), 7, 7, 24, 24, Theme.SurfaceHigh);
		float send = engine.Volume;
		Slider("music-volume", new RectangleF(845, 347, 360, 60), L.T("Musique envoyée au micro", "Music sent to mic"),
			MusicLevel.Percent(send) / 100f, value => engine.Volume = MusicLevel.Gain(MusicLevel.Snap(value)),
			cancel: () => engine.Volume = send);
		Toggle("lower", new RectangleF(832, 416, 388, 51), L.T("Atténuer quand je parle", "Lower when I speak"), "",
			engine.Duck, () => engine.Duck = !engine.Duck);
		if (expansion > 0)
		{
			GraphicsState reveal = g.Save();
			g.SetClip(new RectangleF(826, 463, 400, 67 * expansion), CombineMode.Intersect);
			Slider("duck-level", new RectangleF(845, 464, 360, 58), L.T("Intensité de l’atténuation", "Reduction amount"),
				engine.DuckAmount, value => engine.DuckAmount = value, enabled: engine.Duck && expansion > .85f);
			g.Restore(reveal);
		}
		Button("choose-source", new RectangleF(826, 538, 400, 52), L.T("Choisir la source", "Choose source"),
			() => Navigate(1), restRadius: 24, glyph: "source", persist: false);
	}

	private void Transport(string action)
	{
		if (media.Now != null)
		{
			if (action == "prev") media.Previous();
			else if (action == "next") media.Next();
			else media.Toggle();
		}
		else
			AppProcess.Command(engine.ProcessName, action == "prev" ? 12 : action == "next" ? 11 : 14);
	}

	private void DrawLyrics()
	{
		NowPlaying track = media.Now;
		LyricsSet set = LyricsForTrack(track);
		RectangleF lyricsArea = new RectangleF(32, 123, 802, 484);
		Card(lyricsArea, Theme.SurfaceLow, 36);
		Text(L.T("Paroles", "Lyrics"), new RectangleF(63, 144, 410, 69), 46, Theme.Text, true);
		if (track != null)
			Text(track.Title, new RectangleF(449, 163, 347, 34), 17, Theme.Muted, align: StringAlignment.Far);

		if (set?.State == LyricsSet.Synced)
			DrawTimedLyrics(set, track.Current, track.Playing);
		else if (set?.State == LyricsSet.Plain)
			DrawPlainLyrics(set);
		else
			DrawLyricsPlaceholder(track, set);

		Card(new RectangleF(853, 123, 395, 484), Theme.Surface, 36);
		Text(L.T("Au poignet", "On your wrist"), new RectangleF(877, 145, 343, 57), 35, Theme.Text, true);
		Card(new RectangleF(877, 213, 347, 181), Theme.TertiaryContainer, 28);
		Card(new RectangleF(896, 234, 48, 48), Theme.SurfaceHigh, 17);
		Glyph(g, "watch", 920, 258, 27, Theme.OnTertiaryContainer);
		Text(L.T("Montre SteamVR", "SteamVR watch"), new RectangleF(956, 233, 250, 49), 23, Theme.OnTertiaryContainer, true);
		var layout = Settings.Layout;
		Button("lyrics-on-watch", new RectangleF(895, 306, 152, 57), L.T("Paroles", "Lyrics"),
			() => layout.Lyrics = true, selected: layout.Lyrics, restRadius: 28, joinRight: true);
		Button("widgets-on-watch", new RectangleF(1052, 306, 152, 57), L.T("Widgets", "Widgets"),
			() => layout.Lyrics = false, selected: !layout.Lyrics, restRadius: 28, joinLeft: true);

		Card(new RectangleF(877, 406, 347, 88), Theme.SurfaceHigh, 24);
		Toggle("lyrics-online", new RectangleF(880, 409, 341, 81), L.T("Paroles en ligne", "Online lyrics"),
			L.T("Chercher le morceau dans LRCLIB", "Look up the track on LRCLIB"), Settings.Lyrics, () =>
			{
				Settings.Lyrics = !Settings.Lyrics;
				if (Lyrics != null) { Lyrics.Enabled = Settings.Lyrics; Lyrics.Wake(); }
			});
		Button("lyrics-placement", new RectangleF(877, 511, 347, 51),
			Settings.Wrist == 0 ? L.T("Activer la montre", "Enable the watch") : L.T("Configurer le cadran", "Edit watch face"),
			() => Navigate(WatchTab, Settings.Wrist == 0 ? 0 : 5), glyph: "sliders", restRadius: 26, persist: false);
	}

	private LyricsSet LyricsForTrack(NowPlaying track)
	{
		LyricsSet set = Settings.Lyrics && track != null ? Lyrics?.Current : null;
		if (lyricMatch.Set != set || lyricMatch.Track != track)
			lyricMatch = (set, track, set != null && set.Matches(track));
		return lyricMatch.Matches ? set : null;
	}

	private void DrawLyricsPlaceholder(NowPlaying track, LyricsSet set)
	{
		string message = !Settings.Lyrics ? L.T("Les paroles sont désactivées", "Lyrics are turned off")
			: track == null ? L.T("Lance un morceau", "Play a track")
			: set?.State == LyricsSet.Instrumental ? L.T("Morceau instrumental", "Instrumental track")
			: set?.State == LyricsSet.Failed ? L.T("Paroles indisponibles", "Lyrics unavailable")
			: set?.State == LyricsSet.NotFound ? L.T("Aucune parole trouvée", "No lyrics found")
			: L.T("Recherche des paroles…", "Looking up lyrics…");
		Card(new RectangleF(56, 218, 754, 363), Theme.Surface, 26);
		Card(new RectangleF(392, 302, 81, 81), Theme.TertiaryContainer, 26);
		Glyph(g, "lyrics", 432, 343, 42, Theme.OnTertiaryContainer);
		Text(message, new RectangleF(89, 402, 688, 75), 33, Theme.Text, true, StringAlignment.Center, true);
	}

	private static int LyricsWordProgress(LyricsSet set, double time, int line)
	{
		if (line < 0 || MotionPreferences.Reduced) return 0;
		return (int)(128 * set.WordProgress(line, set.WordAt(line, time), time));
	}

	private void DrawTimedLyrics(LyricsSet set, double time, bool playing)
	{
		int current = set.LineAt(time);
		bool reduced = MotionPreferences.Reduced;
		double frameGap = (frameTime - lastLyricFrame) / (double)Stopwatch.Frequency;
		double playbackGap = time - lastLyricPosition;
		bool adjacent = scrollingLyrics == set && current == lyricScroll.Target + 1 &&
			frameGap < .5 && playbackGap > -.08 && playbackGap < frameGap + .2;
		if (scrollingLyrics != set || reduced || (current != lyricScroll.Target && !adjacent))
			lyricScroll.Snap(current);
		else if (adjacent)
			lyricScroll.Retarget(current, MotionTokens.DesktopSpatialFast, frameTime, .005f);
		lyricScroll.Advance(frameTime);
		scrollingLyrics = set;
		lastLyricFrame = frameTime;
		lastLyricPosition = time;

		int word = set.WordAt(current, time);
		float phase = reduced ? 1 : set.WordProgress(current, word, time);
		controlsMoving |= lyricScroll.IsActive || (playing && !reduced && word >= 0 && phase < 1);

		const float middle = 399, stride = 105;
		var viewport = new RectangleF(56, 217, 754, 364);
		Card(viewport, Theme.Surface, 27);
		Card(new RectangleF(66, middle - 52, 734, 104), Theme.PrimaryContainer, 24);
		GraphicsState clip = g.Save();
		g.SetClip(viewport, CombineMode.Intersect);
		float center = lyricScroll.Value;
		int first = Math.Max(-1, (int)Math.Floor(center) - 2);
		int lastLine = Math.Min(set.Lines.Length - 1, (int)Math.Ceiling(center) + 2);
		for (int i = first; i <= lastLine; i++)
		{
			float offset = i - center;
			float proximity = Clamp(1 - Math.Abs(offset) * 1.15f);
			if (Math.Abs(offset) > 1.68f) continue;
			var area = new RectangleF(92, middle + offset * stride - 44, 680, 88);
			float distance = Math.Abs(offset);
			float visibility = .77f * Clamp((1.68f - distance) / .68f);
			Color context = ExpressiveTheme.Blend(Theme.Surface, Theme.Muted, visibility);
			Color ink = ExpressiveTheme.Blend(context, Theme.OnPrimaryContainer, proximity);
			LyricLine line = i < 0 ? null : set.Lines[i];
			if (string.IsNullOrWhiteSpace(line?.Text))
			{
				if (i == current) Glyph(g, "music", area.X + 21, area.Y + area.Height / 2, 35, ink);
				continue;
			}
			lyricHighlight.Draw(g, line, i == current ? word : -1, phase, area, GetFont(34, 2),
				ink, ExpressiveTheme.Blend(ink, Theme.Alternate, .90f * proximity), LyricFormat, scale);
		}
		g.Restore(clip);
	}

	private void DrawPlainLyrics(LyricsSet set)
	{
		const int linesPerPage = 6;
		if (set != previousUntimed)
		{
			previousUntimed = set;
			untimedPage = 0;
		}
		int lastPage = Math.Max(0, (set.Lines.Length - 1) / linesPerPage);
		untimedPage = Math.Min(untimedPage, lastPage);
		Card(new RectangleF(56, 217, 754, 331), Theme.Surface, 26);
		for (int i = 0; i < linesPerPage && i + untimedPage * linesPerPage < set.Lines.Length; i++)
		{
			Text(set.Lines[i + untimedPage * linesPerPage].Text, new RectangleF(81, 232 + i * 49, 700, 48),
				23, Theme.Text, wrap: true);
		}
		if (lastPage > 0)
		{
			Text((untimedPage + 1) + " / " + (lastPage + 1), new RectangleF(555, 554, 72, 39), 16, Theme.Muted, false, StringAlignment.Far);
			Button("lyrics-prev", new RectangleF(642, 552, 70, 42), "", () => untimedPage--,
				glyph: "back", enabled: untimedPage > 0, joinRight: true, persist: false);
			Button("lyrics-next", new RectangleF(715, 552, 70, 42), "", () => untimedPage++,
				glyph: "right", enabled: untimedPage < lastPage, joinLeft: true, persist: false);
		}
	}
}
