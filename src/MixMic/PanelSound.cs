using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace MixMic;

internal sealed partial class Panel
{
	private int soundSourcePage;
	private int soundMicPage;
	private bool micStudio;

	private static string SoundPercent(float value) => Math.Round(Math.Max(0, Math.Min(100, value))) + " %";

	private void SoundPager(string id, int page, int count, float y, Action previous, Action nextPage)
	{
		if (count <= 1) return;
		Text((page + 1) + " / " + count, new RectangleF(52, y, 100, 44), 18, Theme.Muted);
		Button(id + "Prev", new RectangleF(158, y, 72, 44), "", previous, glyph: "back",
			enabled: page > 0, joinRight: true, persist: false);
		Button(id + "Next", new RectangleF(233, y, 72, 44), "", nextPage, glyph: "right",
			enabled: page + 1 < count, joinLeft: true, persist: false);
	}

	private void MixerTabs() => SectionTabs(new RectangleF(32,122,696,48),
		(1, L.T("Source", "Source")), (2, L.T("Égaliseur", "Equalizer")), (3, L.T("Dynamique","Dynamics")));

	private void DrawSource()
	{
		MixerTabs();
		Card(new RectangleF(32, 182, 784, 438), Theme.SurfaceLow, 36);
		Card(new RectangleF(832, 182, 416, 438), Theme.TertiaryContainer, 36);
		Text(L.T("Source audio", "Audio source"), new RectangleF(56, 197, 700, 43), 31, Theme.Text, true);
		List<SourceInfo> sources = new List<SourceInfo>(engine.Sources ?? new SourceInfo[0]);
		sources.Add(new SourceInfo { Name = Engine.CableSource, Title = L.T("Entrée VB-Cable", "VB-Cable input") });
		const int perPage = 4;
		int pages = Math.Max(1, (sources.Count + perPage - 1) / perPage);
		soundSourcePage = Math.Max(0, Math.Min(pages - 1, soundSourcePage));
		int rows = Math.Min(perPage, sources.Count - soundSourcePage * perPage);
		for (int i = 0; i < rows; i++)
		{
			int index = soundSourcePage * perPage + i;
			SourceInfo source = sources[index];
			string name = source.Name;
			bool selected = string.Equals(name, engine.SourceApp, StringComparison.OrdinalIgnoreCase);
			bool available = name != Engine.CableSource || (engine.CablePresent && !engine.UseCable) || selected;
			string title = source.Title ?? name ?? "";
			string detail = source.Playing ? L.T("En lecture", "Playing") :
				!available ? L.T("VB-Cable indisponible", "VB-Cable unavailable") : null;
			SettingsListRow("soundSource" + index, new RectangleF(56, 250 + i * 69, 736, 65), i, rows, title, detail,
				name == Engine.CableSource ? "source" : "music",
				() => { engine.SourceApp = name; engine.Dirty = true; }, choice: true, selected: selected, enabled: available);
		}
		SoundPager("soundSources", soundSourcePage, pages, 558,
			() => soundSourcePage--, () => soundSourcePage++);
		Text(L.T("État du signal", "Signal status"), new RectangleF(856, 200, 364, 44), 31, Theme.OnTertiaryContainer, true);
		Card(new RectangleF(856, 253, 368, 92), Theme.SurfaceLow, 24);
		Text(engine.SourceFound ? L.T("Source disponible", "Source available") : L.T("Source indisponible", "Source unavailable"),
			new RectangleF(873, 262, 330, 34), 21, engine.SourceFound ? Theme.Accent : Theme.Warning, true);
		Bar(new RectangleF(875, 309, 330, 10), engine.SourceFound ? engine.Peak : 0, Theme.Accent);
		Text(L.T("Les applications apparaissent lorsqu’elles émettent du son.", "Apps appear when they produce sound."),
			new RectangleF(856, 361, 364, 62), 19, Theme.OnTertiaryContainer, wrap: true);
		Text(L.T("Pour VB-Cable, choisissez CABLE Input comme sortie de l’application dans le mélangeur Windows.",
			"For VB-Cable, select CABLE Input as the app output in Windows Volume Mixer."),
			new RectangleF(856, 434, 364, 128), 18, Theme.OnTertiaryContainer, wrap: true);
	}

	private void DrawEqualizer()
	{
		MixerTabs();
		Equalizer eq = engine.Eq;
		Card(new RectangleF(32, 182, 1216, 124));
		Toggle("soundEqOn", new RectangleF(52, 200, 300, 82), L.T("Égaliseur", "Equalizer"),
			L.T("Musique transmise", "Sent music"), eq.Enabled, () => eq.Enabled = !eq.Enabled);
		Equalizer.Preset[] presets = Equalizer.Presets;
		float[] gains = eq.Gains;
		for (int i = 0; i < presets.Length; i++)
		{
			Equalizer.Preset preset = presets[i];
			bool selected = eq.Enabled && Equalizer.Same(gains, preset.Gains);
			int column = i % 4;
			int row = i / 4;
			Button("soundPreset" + i, new RectangleF(368 + column * 214, 192 + row * 54, 210, 48),
				preset.Name, () => { eq.SetGains(preset.Gains); eq.Enabled = true; }, selected: selected,
				restRadius: 24, joinLeft: column > 0, joinRight: column < 3);
		}
		Card(new RectangleF(32, 318, 1216, 302));
		bool enabledBeforeDrag = eq.Enabled;
		for (int i = 0; i < Equalizer.Bands; i++)
		{
			int band = i;
			float gain = gains[i];
			float x = i < 5 ? 52 : 650;
			float y = 332 + (i % 5) * 55;
			string frequency = Equalizer.Labels[i];
			string label = frequency.EndsWith("k", StringComparison.Ordinal)
				? frequency.Substring(0, frequency.Length - 1) + " kHz" : frequency + " Hz";
			string value = (gain > 0 ? "+" : "") + gain.ToString("0.#", CultureInfo.InvariantCulture) + " dB";
			Slider("soundBand" + i, new RectangleF(x, y, 568, 52), label, (gain + 12) / 24,
				v => { float[] next = eq.Gains; next[band] = (float)Math.Round(v * 24 - 12, 1); eq.SetGains(next); eq.Enabled = true; },
				display: value, cancel: () => { eq.SetGains(gains); eq.Enabled = enabledBeforeDrag; }, centered: true);
		}
	}

	private void DrawDynamics()
	{
		MixerTabs();
		Card(new RectangleF(32,182,604,438), Theme.SurfaceLow,36);
		Card(new RectangleF(648,182,600,438), Theme.SurfaceLow,36);
		var duck=engine.Duck;
		var gain=engine.SmartGain;
		float amount=engine.DuckAmount, sensitivity=engine.DuckSensitivity, recovery=engine.DuckRecovery, strength=engine.GainStrength;
		SettingsToggleRow("smart-duck",new RectangleF(52,202,564,78),0,1,"Smart Ducking 2.0",
			L.T("La musique baisse quand tu parles","Lower music while you speak"),duck,()=>engine.Duck=!duck);
		Slider("duck-amount",new RectangleF(70,295,528,60),L.T("Atténuation","Reduction"),
			amount,v=>engine.DuckAmount=v,enabled:duck,cancel:()=>engine.DuckAmount=amount);
		Slider("duck-sense",new RectangleF(70,369,528,60),L.T("Sensibilité du micro","Mic sensitivity"),
			sensitivity,v=>engine.DuckSensitivity=v,enabled:duck,cancel:()=>engine.DuckSensitivity=sensitivity);
		Slider("duck-return",new RectangleF(70,443,528,60),L.T("Retour progressif","Recovery"),
			recovery,v=>engine.DuckRecovery=v,enabled:duck,display:Math.Round(240+960*recovery)+" ms",cancel:()=>engine.DuckRecovery=recovery);
		float reduction=engine.DuckReduction;
		string mic=engine.VoiceMuted ? L.T("Micro coupé","Mic muted") : engine.VoiceThroughApp ?
			L.T("Détection vocale","Voice detection") : L.T("Steam Link · niveau du micro","Steam Link · mic level");
		Text(mic,new RectangleF(70,519,396,36),18,Theme.Muted);
		Text((Math.Round(reduction*100)>0?"−":"")+Percent(reduction),new RectangleF(467,518,131,36),23,Theme.Alternate,true,StringAlignment.Far);
		Bar(new RectangleF(70,565,528,12),reduction,Theme.Alternate);

		SettingsToggleRow("smart-gain",new RectangleF(668,202,560,78),0,1,"Smart Gain",
			L.T("Équilibre le volume des morceaux envoyés","Balance levels across tracks you send"),gain,()=>engine.SmartGain=!gain);
		Slider("gain-strength",new RectangleF(686,295,524,60),L.T("Intensité de la correction","Correction strength"),
			strength,v=>engine.GainStrength=v,enabled:gain,cancel:()=>engine.GainStrength=strength);
		Card(new RectangleF(668,372,560,128),Theme.TertiaryContainer,28);
		Text(L.T("Correction en direct","Live adjustment"),new RectangleF(688,382,515,33),17,Theme.OnTertiaryContainer,true);
		float db=engine.SmartGainDb;
		Text(db.ToString("+0.0;-0.0;0.0")+" dB",new RectangleF(686,418,238,60),37,Theme.OnTertiaryContainer,true);
		for(int i=-12;i<=6;i++)
		{
			float h=i==0?50:Math.Abs(i%3)==0?34:22;
			bool lit=i==0 || i<0 && i>=Math.Round(db) || i>0 && i<=Math.Round(db);
			Card(new RectangleF(932+(12+i)*14,447-h/2,8,h),
				lit?Theme.OnTertiaryContainer:ExpressiveTheme.Blend(Theme.TertiaryContainer,Theme.OnTertiaryContainer,.21f),4);
		}
		float limit=engine.LimiterDb;
		Text(L.T("Limiteur de sortie","Output limiter"),new RectangleF(686,519,350,36),18,Theme.Muted);
		Text(limit.ToString("0.0")+" dB",new RectangleF(1040,518,170,36),23,limit < -4?Theme.Warning:Theme.Accent,true,StringAlignment.Far);
		Bar(new RectangleF(686,565,524,12),-limit/12,limit < -4?Theme.Warning:Theme.Accent);
	}

	private void DrawMicrophone()
	{
		MicrophoneTabs();
		Card(new RectangleF(32, 182, 664, 438), Theme.SurfaceLow, 36);
		Card(new RectangleF(712, 182, 536, 438), Theme.SurfaceLow, 36);
		Text(L.T("Entrée microphone", "Microphone input"), new RectangleF(56, 195, 610, 44), 31, Theme.Text, true);
		List<MicInfo> mics = new List<MicInfo>();
		mics.Add(new MicInfo { Id = "", Title = L.T("Micro Steam Link (Quest)", "Steam Link mic (Quest)") });
		mics.AddRange(engine.Mics ?? new MicInfo[0]);
		if (engine.MicId != "" && !mics.Exists(m => m.Id == engine.MicId))
			mics.Add(new MicInfo { Id = engine.MicId, Title = L.T("Micro débranché", "Unplugged mic") });
		const int perPage = 4;
		int pages = Math.Max(1, (mics.Count + perPage - 1) / perPage);
		soundMicPage = Math.Max(0, Math.Min(pages - 1, soundMicPage));
		int rows = Math.Min(perPage, mics.Count - soundMicPage * perPage);
		for (int i = 0; i < rows; i++)
		{
			int index = soundMicPage * perPage + i;
			MicInfo mic = mics[index];
			SettingsListRow("soundMic" + index, new RectangleF(56, 250 + i * 69, 616, 65), i, rows,
				mic.Title ?? mic.Id, string.IsNullOrWhiteSpace(mic.Detail) ? null : mic.Detail,
				mic.Id == "" ? "headset" : "mic",
				() => engine.Profiles.Select(engine,mic.Id), choice: true, selected: mic.Id == engine.MicId);
		}
		SoundPager("soundMics", soundMicPage, pages, 558, () => soundMicPage--, () => soundMicPage++);
		Button("micLevelPage",new RectangleF(736,194,242,46),L.T("Niveau","Level"),
			()=>micStudio=false,selected:!micStudio,joinRight:true,restRadius:23,persist:false);
		Button("micStudioPage",new RectangleF(982,194,242,46),L.T("Studio micro","Mic studio"),
			()=>micStudio=true,selected:micStudio,joinLeft:true,restRadius:23,persist:false);
		Bar(new RectangleF(736, 249, 480, 12), engine.VoicePeak, Theme.Alternate);
		if(micStudio){DrawMicStudio();return;}
		Slider("soundVoiceVolume", new RectangleF(736, 272, 480, 66), L.T("Volume du micro", "Mic volume"),
			engine.VoiceVolume, v => engine.VoiceVolume = v);
		SettingsToggleRow("soundMute", new RectangleF(736, 341, 488, 78), 0, 3, L.T("Couper le micro", "Mute microphone"),
			engine.VoiceMuted ? L.T("Micro coupé", "Mic muted") : L.T("Micro actif", "Mic active"), engine.VoiceMuted,
			() => engine.VoiceMuted = !engine.VoiceMuted);
		bool canDenoise = engine.MicId != "" || engine.UseCable;
		string denoise = !canDenoise ? L.T("Sortie VB-Cable requise pour Steam Link", "Steam Link requires VB-Cable output")
			: engine.DenoiseError != "" ? engine.DenoiseError
			: engine.DenoiseActive ? L.T("FastEnhancer actif", "FastEnhancer active") : L.T("Filtre local", "Local filter");
		SettingsToggleRow("soundDenoise", new RectangleF(736, 423, 488, 80), 1, 3, L.T("Suppression du bruit", "Noise suppression"),
			denoise, engine.Denoise && canDenoise, () => engine.Denoise = !engine.Denoise, canDenoise);
		SettingsToggleRow("soundCable", new RectangleF(736, 507, 488, 83), 2, 3, L.T("Sortie VB-Cable", "VB-Cable output"),
			engine.CablePresent ? L.T("Choisir CABLE Output dans VRChat", "Choose CABLE Output in VRChat")
				: L.T("VB-Cable absent", "VB-Cable missing"),
			engine.Cable, () => { engine.Cable = !engine.Cable; engine.Dirty = true; }, engine.CablePresent);
	}

	private void DrawMicStudio()
	{
		bool route=engine.CanChangeVoice;
		var dsp=engine.VoiceDsp;
		string direct=L.T("Steam Link direct • Active VB-Cable","Direct Steam Link • Enable VB-Cable");
		SettingsToggleRow("micAutoGain",new RectangleF(736,270,488,62),0,4,
			L.T("Smart Gain vocal","Smart voice gain"),
			route?L.T("Stabilise le niveau de ta voix","Balances your speaking level"):direct,
			route && engine.VoiceLevel,()=>engine.VoiceLevel=!engine.VoiceLevel,route);
		SettingsToggleRow("micClean",new RectangleF(736,336,488,62),1,4,
			L.T("Souffle et clavier","Breath and keyboard"),
			!route?direct:engine.SmartGate?L.T("Inclus dans Smart Noise Gate","Included in Smart Noise Gate"):
			L.T("Atténue le bruit entre les phrases","Quiets noise between phrases"),
			route && (engine.VoiceClean || engine.SmartGate),()=>engine.VoiceClean=!engine.VoiceClean,route && !engine.SmartGate);
		SettingsToggleRow("micGate",new RectangleF(736,402,488,62),2,4,
			"Smart Noise Gate",
			route?L.T("Adapte le seuil au bruit ambiant","Adapts the threshold to room noise"):direct,
			route && engine.SmartGate,()=>engine.SmartGate=!engine.SmartGate,route);
		SettingsToggleRow("micProfiles",new RectangleF(736,468,488,62),3,4,
			L.T("Profils par micro","Per-mic profiles"),
			L.T("Retient volume, sensibilité et filtres","Remember volume, sensitivity and filters"),
			engine.RememberMics,()=>engine.RememberMics=!engine.RememberMics);
		Card(new RectangleF(736,539,488,59),Theme.TertiaryContainer,24);
		bool live=route && engine.VoiceThroughApp && !engine.VoiceMuted && engine.VoiceVolume>0 && engine.MicFound;
		bool gating=live && engine.SmartGate && dsp.Attenuating && !dsp.Overloaded;
		Text(!route?L.T("Trajet direct","Direct path"):!live?L.T("Micro en attente","Microphone idle"):
			dsp.Overloaded?L.T("Crête limitée","Peak limited"):dsp.Attenuating?
			L.T("Bruit atténué","Noise reduced"):L.T("Limiteur actif","Limiter active"),
			new RectangleF(754,545,300,46),21,Theme.OnTertiaryContainer,true);
		Text(gating?dsp.GateDb.ToString("0")+" dB":live && engine.VoiceLevel?dsp.GainDb.ToString("+0.0;-0.0;0.0")+" dB":"—",
			new RectangleF(1058,545,148,46),23,Theme.OnTertiaryContainer,true,StringAlignment.Far);
	}

	private void DrawLatency()
	{
		MicrophoneTabs();
		Card(new RectangleF(32, 182, 650, 438));
		Card(new RectangleF(698, 182, 550, 438), Theme.Container);
		Text(L.T("Trajet de la voix", "Voice path"), new RectangleF(56, 200, 598, 40), 27, Theme.Text, true);
		Text(engine.VoiceThroughApp ? Math.Round(engine.VoiceDelayMs) + " ms" : L.T("Direct", "Direct"),
			new RectangleF(56, 254, 590, 70), 43, Theme.Accent, true);
		Text(L.T("Latence estimée dans MixMic", "Estimated latency in MixMic"), new RectangleF(56, 324, 590, 36), 20, Theme.Muted);
		SoundDetail(56, 382, 590, L.T("Entrée", "Input"), engine.VoiceThroughApp ? "20 ms" : L.T("Steam Link direct", "Direct Steam Link"));
		double processing = (engine.DenoiseActive ? Denoiser.DelayMs : 0) +
			engine.VoiceDelayExtra;
		SoundDetail(56, 438, 590, L.T("Filtres de voix", "Voice filters"),
			processing > 0 ? Math.Round(processing) + " ms" : L.T("Inactif", "Inactive"));
		SoundDetail(56, 494, 590, L.T("Sortie", "Output"), engine.UseCable ? "CABLE Output" : "Steam Streaming Microphone");
		SoundDetail(56, 550, 590, L.T("Bloc de sortie", "Output block"), engine.OutputPeriodMs.ToString("0.0") + " ms");
		Text(L.T("Sortie audio", "Audio output"), new RectangleF(722, 200, 500, 40), 27, Theme.Text, true);
		Toggle("soundLowLatency", new RectangleF(722, 254, 502, 94), L.T("Faible latence", "Low latency"),
			engine.FastBroken ? L.T("Mode normal après instabilité", "Normal mode after instability")
				: L.T("Disponible avec VB-Cable", "Available with VB-Cable"),
			engine.LowLatency, () => { engine.LowLatency = !engine.LowLatency; engine.ResetFast(); }, engine.UseCable);
		SoundDetail(722, 370, 502, L.T("Sortie Windows", "Windows output"), string.IsNullOrEmpty(OutputName) ? "—" : OutputName);
		Text(OutputBluetooth ? L.T("Bluetooth peut ajouter un retard audible.", "Bluetooth can add audible delay.")
			: L.T("Pour la latence minimale, utilisez une sortie filaire.", "Use a wired output for the lowest latency."),
			new RectangleF(722, 428, 502, 64), 19, OutputBluetooth ? Theme.Warning : Theme.Muted, wrap: true);
		if (CableBuffer > 0)
			SoundDetail(722, 499, 502, L.T("Tampon VB-Cable", "VB-Cable buffer"), CableBuffer + " " + L.T("échantillons", "samples"));
		SoundDetail(722, 550, 502, L.T("Ruptures audio", "Audio underruns"), engine.Underruns.ToString());
	}

	private void SoundDetail(float x, float y, float width, string label, string value)
	{
		Text(label, new RectangleF(x, y, width * 0.41f, 42), 18, Theme.Muted);
		Text(value, new RectangleF(x + width * 0.42f, y, width * 0.58f, 42), 19, Theme.Text, true, StringAlignment.Far);
	}

	private void SoundHistory(RectangleF r, float[] values, Color color)
	{
		if (values == null || values.Length < 2) return;
		PointF[] points = new PointF[values.Length];
		for (int i = 0; i < values.Length; i++)
			points[i] = new PointF(r.X + r.Width * i / (values.Length - 1),
				r.Bottom - r.Height * Math.Max(0, Math.Min(100, values[i])) / 100);
		using Pen pen = new Pen(color, 3) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
		g.DrawLines(pen, points);
	}

	private void DrawPerformance()
	{
		DrawSettingsTabs();
		Card(new RectangleF(32, 192, 389, 176));
		Card(new RectangleF(435, 192, 389, 176), Theme.Container);
		Card(new RectangleF(838, 192, 410, 176));
		Text("CPU", new RectangleF(54, 207, 180, 34), 23, Theme.Text, true);
		Text(SoundPercent(perf.CpuNow), new RectangleF(230, 205, 166, 42), 31, Theme.Accent, true, StringAlignment.Far);
		SoundHistory(new RectangleF(54, 260, 344, 86), perf.Cpu, Theme.Accent);
		Text("GPU", new RectangleF(457, 207, 160, 34), 23, Theme.Text, true);
		Text(SoundPercent(perf.GpuNow), new RectangleF(620, 205, 180, 42), 31, Theme.Alternate, true, StringAlignment.Far);
		SoundHistory(new RectangleF(457, 260, 344, 86), perf.Gpu, Theme.Alternate);
		Text(L.T("Mémoire", "Memory"), new RectangleF(862, 205, 358, 36), 23, Theme.Text, true);
		Text(perf.RamUsedGo.ToString("0.0") + " / " + perf.RamTotalGo.ToString("0.0") + L.T(" Go", " GB"),
			new RectangleF(862, 241, 358, 44), 27, Theme.Text, true);
		Bar(new RectangleF(862, 293, 360, 12), perf.RamPct / 100, Theme.Accent);
		Text("VRAM  " + perf.VramUsedGo.ToString("0.0") + " / " + perf.VramTotalGo.ToString("0.0") + L.T(" Go", " GB"),
			new RectangleF(862, 312, 358, 42), 18, Theme.Muted);
		Card(new RectangleF(32, 374, 594, 180), Theme.Container);
		Card(new RectangleF(642, 374, 606, 180));
		Text(L.T("Activité GPU", "GPU activity"), new RectangleF(56, 382, 548, 34), 22, Theme.Text, true);
		string[] labels = { "3D", L.T("Encodage", "Encode"), L.T("Décodage", "Decode"), L.T("Copie", "Copy") };
		float[] values = { perf.Gpu3D, perf.Encode, perf.Decode, perf.Copy };
		for (int i = 0; i < labels.Length; i++)
		{
			float y = 415 + i * 30;
			Text(labels[i], new RectangleF(56, y, 160, 34), 18, Theme.Muted);
			Bar(new RectangleF(228, y + 12, 270, 10), values[i] / 100, Theme.Alternate);
			Text(SoundPercent(values[i]), new RectangleF(510, y, 90, 34), 18, Theme.Text, false, StringAlignment.Far);
		}
		Text(L.T("Applications", "Applications"), new RectangleF(666, 382, 554, 34), 22, Theme.Text, true);
		ProcRow[] rows = perf.Rows ?? Array.Empty<ProcRow>();
		for (int i = 0; i < Math.Min(4, rows.Length); i++)
		{
			ProcRow row = rows[i];
			float y = 415 + i * 30;
			Text(row.Name, new RectangleF(666, y, 180, 34), 18, row.Running ? Theme.Text : Theme.Muted);
			Text(row.Running ? row.Cpu.ToString("0.0") + " %" : L.T("Fermé", "Closed"),
				new RectangleF(850, y, 146, 34), 18, Theme.Muted, false, StringAlignment.Far);
			Text(row.Running ? (row.RamMo >= 1024 ? (row.RamMo / 1024).ToString("0.0") + L.T(" Go", " GB") : row.RamMo.ToString("0") + L.T(" Mo", " MB")) : "—",
				new RectangleF(1010, y, 210, 34), 18, Theme.Text, false, StringAlignment.Far);
		}
		var stats=perf.Frames.Read(frameTime);
		string stage=stats.Bottleneck switch {
			FrameBudget.Stage.Wrist=>L.T("Montre","Watch"),
			FrameBudget.Stage.Panel=>L.T("Panneau","Panel"),
			_=>L.T("Services","Services")
		};
		Card(new RectangleF(32,562,1216,58),Theme.Container);
		Text(L.T("Interface MixMic · 30 s","MixMic UI · 30 s"),new RectangleF(54,570,232,42),18,Theme.Text,true);
		Text(L.T("Cycles ≥ 33 ms","Cycles ≥ 33 ms")+"  "+stats.Slow,new RectangleF(296,570,230,42),18,Theme.Muted);
		Text(L.T("Pic","Peak")+"  "+(stats.Peak>0 ? stats.Peak.ToString("0.0")+" ms  ·  "+stage : "—"),
			new RectangleF(540,570,382,42),18,Theme.Text);
		Text(perf.Frames.VrLevel>0 ? "VR Guardian · "+perf.Frames.VrLevel+"/2" :
			perf.Frames.Level>0 ? L.T("Cadence réduite","Reduced cadence") :
			perf.Frames.VrSample ? L.T("VR Guardian · stable","VR Guardian · stable") : L.T("Cadence normale","Normal cadence"),
			new RectangleF(932,570,288,42),18,Theme.Accent,true,StringAlignment.Far);
	}
}
