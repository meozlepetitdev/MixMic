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

	private bool lyricOptions;
	private string lyricImportStatus="";
	private string linkRequestKey;
	private void PickTimedText(NowPlaying track,bool remove)
	{
		if(track==null || Lyrics==null)return;
		try
		{
			if(remove)Lyrics.RemoveLocal(track);
			else
			{
				using var file=new System.Windows.Forms.OpenFileDialog{RestoreDirectory=true,
					Filter="TTML / LRC (*.ttml;*.xml;*.lrc)|*.ttml;*.xml;*.lrc",CheckFileExists=true};
				if(file.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
				Lyrics.Import(track,file.FileName);
				Settings.Lyrics=Lyrics.Enabled=true;
			}
			lyricImportStatus=remove?L.T("Import retiré","Import removed"):L.T("Paroles importées","Lyrics imported");
			Lyrics.Wake();
		}
		catch(Exception){lyricImportStatus=L.T("Fichier illisible ou sans minutage","Invalid file or missing timing");}
	}

	private bool lyricSync;
	private readonly ColorBlend lyricSky=new ColorBlend(3){Positions=new[]{0f,.53f,1f}};
	private void DrawLyricOptions(NowPlaying track,LyricsSet set)
	{
		Text(L.T("Paroles","Lyrics"),new RectangleF(877,136,155,50),31,Theme.Text,true);
		if(lyricSync)
		{
			int ms=Settings.LyricOffsetMs;
			Text(L.T("Synchronisation","Timing"),new RectangleF(878,198,345,40),24,Theme.Text,true);
			Text(L.T("Valeur positive pour avancer les paroles sur le PC et la montre.","Positive values advance lyrics on PC and watch."),new RectangleF(878,238,340,65),17,Theme.Muted,wrap:true);
			Slider("lyrics-ms",new RectangleF(878,308,340,65),L.T("Décalage","Offset"),
				(ms+5000)/10000f,v=>Settings.LyricOffsetMs=(int)Math.Round(v*1000)*10-5000,
				centered:true,display:ms.ToString("+0;-0;0")+" ms",step:.005f,cancel:()=>Settings.LyricOffsetMs=ms);
			Button("lyric-minus",new RectangleF(878,399,103,54),"−50",()=>Settings.LyricOffsetMs=Math.Max(-5000,ms-50));
			Button("lyric-zero",new RectangleF(987,399,122,54),"0 ms",()=>Settings.LyricOffsetMs=0);
			Button("lyric-plus",new RectangleF(1115,399,103,54),"+50",()=>Settings.LyricOffsetMs=Math.Min(5000,ms+50));
			Button("lyric-sync-back",new RectangleF(877,522,347,56),L.T("Retour","Back"),()=>lyricSync=false,persist:false);
			return;
		}
		Button("lyric-sync",new RectangleF(1038,138,186,46),L.T("Synchro","Timing")+" · "+Settings.LyricOffsetMs+" ms",()=>lyricSync=true,persist:false);
		SettingsToggleRow("lyrics-online",new RectangleF(873,192,355,66),0,3,L.T("Afficher les paroles","Show lyrics"),"",
			Settings.Lyrics,()=>{Settings.Lyrics=!Settings.Lyrics;if(Lyrics!=null){Lyrics.Enabled=Settings.Lyrics;Lyrics.Wake();}});
		SettingsToggleRow("lyrics-flow",new RectangleF(873,262,355,70),1,3,
			L.T("Rythme estimé","Estimated timing"),L.T("Simuler les mots sans minutage","Simulate missing word timing"),
			Settings.LyricFlow,()=>Settings.LyricFlow=!Settings.LyricFlow);
		SettingsToggleRow("lyrics-fetch",new RectangleF(873,336,355,66),2,3,
			L.T("Recherche en ligne","Online lookup"),"LRCLIB  ·  lrc.red  ·  AMLL",
			Settings.LyricsOnline,()=>{Settings.LyricsOnline=!Settings.LyricsOnline;Lyrics?.Wake();});
		bool local=set?.Source.EndsWith(" · local",StringComparison.Ordinal)==true;
		Button("lyrics-import",new RectangleF(875,416,164,50),
			local?L.T("Retirer le fichier","Remove file"):"TTML / LRC",
			()=>PickTimedText(track,local),enabled:track!=null && Lyrics!=null,restRadius:25);
		Button("lyrics-link",new RectangleF(1045,416,179,50),L.T("Coller un lien","Paste link"),()=>{
			try
			{
				Lyrics.LinkTrack(track,System.Windows.Forms.Clipboard.GetText());
				linkRequestKey=Lyrics.TrackKey(track);lyricImportStatus="";
			}
			catch(Exception){lyricImportStatus=L.T("Copie le lien Spotify du titre","Copy a Spotify track link");}
		},enabled:!local && track!=null && Lyrics!=null && Settings.Lyrics && Settings.LyricsOnline,restRadius:25,persist:false);
		string feedback=lyricImportStatus;
		if(linkRequestKey!=null && track!=null && feedback=="" && linkRequestKey==Lyrics.TrackKey(track))
			feedback=set==null || set.State==LyricsSet.Searching ? L.T("Recherche dans AMLL…","Looking up AMLL…") :
				set.Source=="AMLL TTML" ? L.T("Minutage AMLL chargé","AMLL timing loaded") :
				L.T("AMLL indisponible pour ce titre","AMLL unavailable for this track");
		Text(feedback!=""?feedback:L.T("Lien Spotify pour chercher dans AMLL","Spotify track link for AMLL"),
			new RectangleF(876,469,349,44),16,Theme.Muted,align:StringAlignment.Center);
		Button("lyrics-return",new RectangleF(877,522,347,56),L.T("Retour","Back"),
			()=>{lyricOptions=false;lyricImportStatus="";linkRequestKey=null;},filled:true,restRadius:28,persist:false);
	}

	private void DrawLyrics()
	{
		NowPlaying track = media.Now;
		LyricsSet set = LyricsForTrack(track);
		double position=track?.Current??0;
		if (set?.State == LyricsSet.Synced)
			DrawTimedLyrics(set,position,track.Playing);
		else
		{
			Card(new RectangleF(32,123,802,484),Theme.SurfaceLow,36);
			Text(L.T("Paroles","Lyrics"),new RectangleF(63,144,410,69),46,Theme.Text,true);
			if(set?.State==LyricsSet.Plain)DrawPlainLyrics(set);
			else DrawLyricsPlaceholder(track,set);
		}

		Card(new RectangleF(853,123,395,484),Theme.Surface,36);
		if(lyricOptions){DrawLyricOptions(track,set);return;}
		bool playing=track?.Playing==true;
		AdvanceControl(ref playbackShape,playing?1:0,MotionTokens.DesktopSpatialDefault);
		DrawCoverTile(new Rectangle(955,143,190,190));
		Text(track?.Title??L.T("Aucune lecture","Nothing playing"),new RectangleF(875,339,351,38),27,Theme.Text,true,StringAlignment.Center);
		Text(track?.Artist??"",new RectangleF(875,376,351,28),18,Theme.Muted,false,StringAlignment.Center);
		Button("words-prev",new RectangleF(890,421,85,66),"",()=>Transport("prev"),glyph:"prev",
			enabled:track?.CanPrevious==true,restRadius:33,joinRight:true,persist:false);
		Button("words-play",new RectangleF(981,421,139,66),"",()=>Transport("play"),glyph:playing?"pause":"play",
			enabled:track?.CanToggle==true,filled:true,restRadius:33-14*playbackShape.Value,persist:false);
		Button("words-next",new RectangleF(1126,421,85,66),"",()=>Transport("next"),glyph:"next",
			enabled:track?.CanNext==true,restRadius:33,joinLeft:true,persist:false);
		var layout=Settings.Layout;
		Button("lyrics-on-watch",new RectangleF(875,522,168,58),L.T("Poignet","Wrist"),
			()=>{if(Settings.Wrist==0)Navigate(WatchTab,0);else layout.Lyrics=!layout.Lyrics;},
			glyph:"watch",selected:layout.Lyrics && Settings.Wrist!=0,restRadius:29);
		Button("lyrics-sources",new RectangleF(1049,522,176,58),"Sources",()=>lyricOptions=true,glyph:"sliders",restRadius:29,persist:false);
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
			: set?.State == LyricsSet.NotFound && !Settings.LyricsOnline ? L.T("Importe un fichier dans Sources", "Import a file under Sources")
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
		return (int)(128 * set.WordProgress(line, set.VisualWord(line,time,false), time));
	}

	private void DrawTimedLyrics(LyricsSet set, double time, bool playing)
	{
		double playback=time;
		time=LyricsSet.CaptionTime(time);
		int current = set.LineAt(time);
		float rest=set.Interlude(current,time);
		bool reduced = MotionPreferences.Reduced;
		double frameGap = (frameTime - lastLyricFrame) / (double)Stopwatch.Frequency;
		double playbackGap = time - lastLyricPosition;
		bool adjacent = scrollingLyrics == set && current == lyricScroll.Target + 1 &&
			frameGap < .5 && playbackGap > -.08 && playbackGap < frameGap + .2;
		if (scrollingLyrics != set || reduced || (current != lyricScroll.Target && !adjacent))
			lyricScroll.Snap(current);
		else if (adjacent)
			lyricScroll.Retarget(current, LyricHighlight.Scroll(set,current), frameTime, .005f);
		lyricScroll.Advance(frameTime);
		scrollingLyrics = set;
		lastLyricFrame = frameTime;
		lastLyricPosition = time;

		int word = set.VisualWord(current,time,reduced);
		float phase = reduced ? 1 : set.WordProgress(current, word, time);
		controlsMoving |= lyricScroll.IsActive || (playing && !reduced && (rest>=0 || word >= 0 && phase < 1));

		var t=Settings.IslandColors ? media.CoverPalette??Theme : Theme;
		var viewport=new RectangleF(32,123,802,484);
		using var outline=MaterialPaint.Round(viewport,40);
		var colors=lyricSky.Colors;
		colors[0]=ExpressiveTheme.Blend(t.Background,t.Accent,.36f);
		colors[1]=t.Background;
		colors[2]=ExpressiveTheme.Blend(t.Background,t.Alternate,.19f);
		using var sky=new LinearGradientBrush(viewport,colors[0],colors[2],LyricHighlight.Angle(lyricScroll.Value,reduced))
			{InterpolationColors=lyricSky};
		g.FillPath(sky,outline);
		bool estimated=current>=0 && set.Lines[current].Estimated;
		string caption=set.Source;
		if(estimated && !reduced && Settings.LyricFlow)caption+=L.T("  ·  Rythme estimé","  ·  Estimated timing");
		Glyph(g,"music",80,166,23,t.Alternate);
		if(set.Source=="lrc.red")
			Button("lyrics-red",new RectangleF(105,146,340,40),caption+" ↗",MixMic.Lyrics.OpenRed,persist:false);
		else Text(caption,new RectangleF(103,146,540,40),17,t.Text,true);
		Text(Time(playback)+"   /   "+Time(media.Now?.Duration??0),new RectangleF(642,146,150,40),17,t.Text,true,StringAlignment.Far);
		const float middle=377,stride=133;
		var clip=g.Save();
		g.SetClip(new RectangleF(58,193,750,361),CombineMode.Intersect);
		float center=lyricScroll.Value;
		int first=Math.Max(-1,(int)Math.Floor(center)-2);
		int lastLine=Math.Min(set.Lines.Length-1,(int)Math.Ceiling(center)+2);
		for(int i=first;i<=lastLine;i++)
		{
			float d=i-center, distance=Math.Abs(d);
			if(distance>=1.55f)continue;
			float focus=Clamp(1-distance);
			focus*=focus*(3-2*focus);
			var line=i<0?null:set.Lines[i];
			if(i==current && rest>=0)
			{
				LyricHighlight.Dots(g,92,middle,12,rest,t.Alternate,reduced);
				continue;
			}
			if(string.IsNullOrWhiteSpace(line?.Text))
			{
				if(i==current)Glyph(g,"music",92,middle,35,t.Alternate);
				continue;
			}
			float visibility=Clamp((1.55f-distance)/.55f)*(d<0?.32f:.48f);
			var context=ExpressiveTheme.Blend(t.Surface,t.Text,visibility);
			bool timed=line.Animate(reduced);
			Color bright=ExpressiveTheme.Blend(t.Text,t.Alternate,line.SecondVoice?.8f:.14f);
			var ink=ExpressiveTheme.Blend(context,timed && i==current?ExpressiveTheme.Blend(t.Surface,t.Text,.42f):bright,focus);
			var row=g.Save();
			float zoom=.84f+.16f*focus;
			g.TranslateTransform(line.SecondVoice?787-664*zoom:75,middle+LyricHighlight.Offset(d,center)*stride);
			g.ScaleTransform(zoom,zoom);
			int width=line.SecondVoice?664:712;
			var alignment=line.SecondVoice?LyricHighlight.ResponseFormat:LyricFormat;
			int size=lyricHighlight.Fit(g,line,width,130,44,22,alignment,scale);
			lyricHighlight.Draw(g,line,i==current?word:-1,phase,new RectangleF(0,-65,width,130),GetFont(size,2),
				ink,ExpressiveTheme.Blend(ink,bright,i==current ? 1-(1-focus)*(1-focus) : focus),alignment,scale,expressive:!reduced);
			g.Restore(row);
		}
		g.Restore(clip);
		float ratio=Clamp((float)(playback/Math.Max(1,media.Now?.Duration??1)));
		MaterialPaint.Fill(g,new RectangleF(76,572,713,5),2.5f,Color.FromArgb(52,t.Text));
		if(ratio>.008f)MaterialPaint.Fill(g,new RectangleF(76,572,713*ratio,5),2.5f,t.Alternate);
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
