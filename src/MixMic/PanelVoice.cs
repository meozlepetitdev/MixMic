using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MixMic;

internal sealed partial class Panel
{
	private static readonly (string Fr, string En, int Pitch, int Tone)[] VoiceProfiles =
	{
		("Profonde", "Deep", -30, -6), ("Velours", "Velvet", -15, -3),
		("Claire", "Clear", 15, 3), ("Aérienne", "Airy", 30, 6)
	};

	private MotionSpring voicePitchMotion = new MotionSpring(0);
	private MotionSpring voiceToneMotion = new MotionSpring(0);
	private readonly PointF[] voiceCurve = new PointF[151];

	private void MicrophoneTabs() => SectionTabs(new RectangleF(32, 122, 654, 48),
		(4, L.T("Micro", "Mic")), (10, L.T("Voix", "Voice")), (5, L.T("Latence", "Latency")));

	private void DrawVoiceChanger()
	{
		MicrophoneTabs();
		var t = Theme;
		bool route = engine.CanChangeVoice;
		bool enabled = engine.VoiceChange;
		int pitch = engine.VoicePitch, tone = engine.VoiceTone;
		bool neutral = pitch == 0 && tone == 0;
		bool toneOnly = !neutral && pitch == 0;
		string name = neutral ? L.T("Originale", "Original") : toneOnly
			? L.T("Timbre seul", "Tone only") : L.T("Sur mesure", "Custom");
		string status = !route ? L.T("Choisis un micro ou active la sortie VB-Cable", "Choose a mic or enable VB-Cable output")
			: !enabled ? L.T("Désactivé · Tes réglages sont conservés", "Off · Your settings are saved")
			: engine.VoiceMuted ? L.T("Micro coupé", "Mic muted")
			: neutral ? L.T("Voix d’origine · Aucun délai ajouté", "Original voice · No added delay")
			: !engine.VoiceEffectActive ? L.T("En attente du micro", "Waiting for microphone")
			: toneOnly ? L.T("Actif · Hauteur d’origine", "Active · Original pitch")
			: L.T("Actif · Micro uniquement", "Active · Microphone only");
		if (enabled && route && !engine.VoiceMuted && NoiseSuppression && engine.DenoiseActive)
		{
			Card(new RectangleF(704, 122, 544, 48), t.ErrorContainer, 24);
			Text(L.T("Deux filtres actifs ? Essaie sans l’anti-bruit VRChat.", "Two filters active? Try turning off VRChat noise suppression."),
				new RectangleF(714, 122, 524, 48), 16, t.OnErrorContainer, true, StringAlignment.Center);
		}

		Card(new RectangleF(32, 182, 620, 438), t.SurfaceLow, 36);
		SettingsToggleRow("voice-enabled", new RectangleF(52, 202, 580, 78), 0, 1,
			L.T("Changeur de voix", "Voice changer"), status, enabled,
			() => engine.VoiceChange = !engine.VoiceChange, route || enabled);
		for (int i = 0; i < VoiceProfiles.Length; i++)
		{
			var preset = VoiceProfiles[i];
			bool selected = pitch == preset.Pitch && tone == preset.Tone;
			string label = L.T(preset.Fr, preset.En);
			if (selected) name = label;
			Button("voice-profile-" + i, new RectangleF(52 + (i % 2) * 292, 470 + (i / 2) * 66, 288, 62),
				label, () => { engine.VoicePitch = preset.Pitch; engine.VoiceTone = preset.Tone; },
				selected: selected, joinLeft: i % 2 == 1, joinRight: i % 2 == 0, restRadius: 31,
				glyph: selected ? "check" : null);
		}
		Card(new RectangleF(52, 292, 580, 166), t.PrimaryContainer, 36);
		Text(name, new RectangleF(79, 297, 526, 61), 35, t.OnPrimaryContainer, true, StringAlignment.Center);
		AdvanceControl(ref voicePitchMotion, pitch / 40f, MotionTokens.DesktopSpatialDefault);
		AdvanceControl(ref voiceToneMotion, tone / 8f, MotionTokens.DesktopSpatialDefault);
		DrawVoiceCurve(voicePitchMotion.Value, voiceToneMotion.Value);

		Card(new RectangleF(668, 182, 580, 438), t.SurfaceLow, 36);
		Text(L.T("Réglages fins", "Fine tuning"), new RectangleF(698, 202, 340, 52), 30, t.Text, true);
		Button("voice-neutral", new RectangleF(1045, 202, 176, 50), L.T("Réinitialiser", "Reset"),
			() => { engine.VoicePitch = engine.VoiceTone = 0; }, enabled: !neutral, restRadius: 25);
		Slider("voice-pitch", new RectangleF(700, 279, 516, 66), L.T("Hauteur en demi-tons", "Pitch in semitones"),
			(pitch + 40) / 80f, v => engine.VoicePitch = (int)Math.Round(v * 80) - 40,
			display: (pitch / 10f).ToString("+0.0;-0.0;0.0"), centered: true, step: 1f/80);
		VoiceEnds(337, L.T("Grave", "Low"), L.T("Aiguë", "High"));
		Slider("voice-tone", new RectangleF(700, 386, 516, 66), L.T("Timbre", "Tone"),
			(tone + 8) / 16f, v => engine.VoiceTone = (int)Math.Round(v * 16) - 8,
			display: tone.ToString("+0;-0;0"), centered: true, step: 1f/16);
		VoiceEnds(444, L.T("Chaud", "Warm"), L.T("Brillant", "Bright"));
		if (!route)
		{
			Button("voice-routing", new RectangleF(696, 500, 524, 90), L.T("Configurer l’entrée micro", "Set up microphone input"),
				() => Navigate(4), glyph: "mic", filled: true, restRadius: 32, persist: false);
		}
		else
		{
			Button("voice-tone-only", new RectangleF(696, 500, 247, 88), L.T("Timbre seul", "Tone only"),
				() => { if (engine.VoiceTone == 0) engine.VoiceTone = -4; engine.VoicePitch = 0; },
				selected: toneOnly, glyph: toneOnly ? "check" : "voice", restRadius: 28);
			Card(new RectangleF(953, 500, 269, 88), t.Container, 28);
			Text(toneOnly ? L.T("Hauteur d’origine", "Original pitch") : L.T("Délai du changeur", "Changer delay"),
				new RectangleF(969, 508, 237, 34), 18, t.Text, true, StringAlignment.Center);
			Text(engine.VoiceDelayExtra + L.T(" ms · Traitement local", " ms · Local processing"),
				new RectangleF(963, 542, 249, 33), 16, t.Muted, false, StringAlignment.Center);
		}
	}

	private void VoiceEnds(float y, string low, string high)
	{
		Text(low, new RectangleF(702, y, 250, 28), 16, Theme.Muted);
		Text(high, new RectangleF(966, y, 248, 28), 16, Theme.Muted, false, StringAlignment.Far);
	}

	// Illustrate the selected profile, with amplitude driven by mic level.
	private void DrawVoiceCurve(float pitch, float tone)
	{
		float depth = MotionPreferences.Reduced || engine.VoiceMuted ? 0 : Math.Min(1, engine.VoicePeak * 3);
		for (int band = 0; band < 2; band++)
		{
			for (int i = 0; i < voiceCurve.Length; i++)
			{
				double u = i / (double)(voiceCurve.Length-1);
				double phase = (u - .5) * (8.5 + 3.5 * pitch) * Math.PI;
				double shape = Math.Sin(phase + band * 1.5) + (.23 + .15 * tone) * Math.Sin(phase * 2.0);
				float amp = (float)(Math.Sin(u * Math.PI) * (band == 0 ? 20 : 29 + depth * 8));
				voiceCurve[i] = new PointF(86 + (float)u * 512, 398 + (float)shape * amp);
			}
			using var line = new Pen(band == 0 ? Color.FromArgb(140, Theme.Accent) : Theme.Alternate, band == 0 ? 5 : 7)
				{ StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
			g.DrawLines(line, voiceCurve);
		}
	}
}
