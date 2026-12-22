using System;
using System.Diagnostics;
using System.Drawing;

namespace MixMic;

internal sealed partial class Panel
{
	private int placementHand = 1;

	private void SettingsPage(int next)
	{
		if (next == settingsPage) return;
		if (next != 5 && next != 6) ReleaseFacePreview();
		BeginMotion(Stopwatch.GetTimestamp());
		settingsPage = next;
		hover = focus = "";
		invalid = true;
	}

	public void PreviewAppearance(bool placement)
	{
		Navigate(7);
		SettingsPage(placement ? 2 : 1);
	}

	private void DrawSettings()
	{
		switch (settingsPage)
		{
		case 1: DrawAppearance(); return;
		case 2: DrawPlacement(); return;
		case 3: DrawLanguage(); return;
		case 4: DrawWallpaper(); return;
		case 5: DrawWatchSettings(); return;
		case 6: DrawWearEffects(); return;
		case 7: DrawIslandSettings(); return;
		case 8: DrawSounds(); return;
		case 9: DrawWatchOptions(); return;
		case 10: DrawPlacementGuide(); return;
		}
		DrawSettingsTabs();
		Card(new RectangleF(32, 192, 596, 424), Theme.SurfaceLow, 36);
		Card(new RectangleF(648, 192, 600, 424), Theme.SurfaceLow, 36);
		Text(L.T("Personnalisation", "Personalization"), new RectangleF(56, 209, 548, 54), 33, Theme.Text, true);
		SettingsListRow("appearance", new RectangleF(56, 270, 548, 62), 0, 4,
			L.T("Apparence", "Appearance"), L.T("Image de fond, palettes et animations", "Background, palettes and motion"),
			"palette", () => SettingsPage(1), persist: false);
		SettingsListRow("watch-faces", new RectangleF(56, 336, 548, 62), 1, 4,
			L.T("Cadrans et widgets", "Faces and widgets"), L.T("Style, raccourcis et réveil intelligent", "Style, shortcuts and smart wake"),
			"grid", () => SettingsPage(5), persist: false);
		SettingsListRow("wrist-settings", new RectangleF(56, 402, 548, 62), 2, 4,
			L.T("Placement de la montre", "Watch placement"), L.T("Recalage et taille du cadran", "Alignment and dial size"),
			"watch", () => SettingsPage(2), persist: false);
		SettingsListRow("language", new RectangleF(56, 468, 548, 62), 3, 4,
			L.T("Langue", "Language"), L.Name(L.Code), "lyrics", () => SettingsPage(3), persist: false);
		Card(new RectangleF(56, 541, 548, 62), Theme.TertiaryContainer, 22);
		Glyph(g, "vr", 86, 572, 24, Theme.OnTertiaryContainer);
		Text(L.T("Entrée dans VRChat", "VRChat input"), new RectangleF(111, 544, 474, 23), 14, Theme.OnTertiaryContainer);
		Text(engine.UseCable ? Engine.CableOut : Engine.DefaultDevice,
			new RectangleF(111, 565, 474, 31), 19, Theme.OnTertiaryContainer, true);

		Text(L.T("Démarrage et session", "Startup and session"), new RectangleF(672, 209, 552, 54), 33, Theme.Text, true);
		SettingsToggleRow("system-launch", new RectangleF(672, 282, 552, 70), 0, 3,
			L.T("Démarrer avec Windows", "Start with Windows"),
			L.T("Ouvrir MixMic dans la zone de notification", "Open MixMic in the notification area"),
			StartWithWindows, () => SetStartup?.Invoke(!StartWithWindows));
		SettingsToggleRow("steam-launch", new RectangleF(672, 356, 552, 70), 1, 3,
			L.T("Démarrer avec SteamVR", "Launch with SteamVR"),
			vr.Connected ? L.T("Ouvrir celui-ci en même temps que SteamVR", "Open MixMic with SteamVR")
				: L.T("Disponible quand SteamVR est lancé", "Available when SteamVR starts"), Auto, () =>
			{
				vr.SetAutoLaunch(!Auto);
				Auto = vr.AutoLaunch;
			}, vr.Connected);
		SettingsToggleRow("close-to-tray", new RectangleF(672, 430, 552, 70), 2, 3,
			L.T("Rester actif après fermeture", "Keep running when closed"),
			L.T("Réouvrir MixMic depuis son icône", "Open MixMic again from its tray icon"),
			Settings.CloseToTray, () => Settings.CloseToTray = !Settings.CloseToTray);
		Text(NoiseSuppression ? L.T("VRChat peut filtrer la musique envoyée.", "VRChat may filter sent music.")
			: L.T("La suppression du bruit de VRChat est inactive.", "VRChat noise suppression is off."),
			new RectangleF(680, 516, 536, 76), 16, NoiseSuppression ? Theme.Warning : Theme.Muted, wrap: true);
	}

	private void SettingsListRow(string id, RectangleF area, int index, int count,
		string title, string detail, string icon, Action click, bool choice = false, bool selected = false,
		bool enabled = true, bool persist = true)
	{
		if (enabled) Add(id, area, click, persist);
		Color fill = selected ? Theme.PrimaryContainer : Theme.Container;
		Color ink = selected ? Theme.OnPrimaryContainer : Theme.Text;
		float press = Clamp(PressLevel(id));
		if (!enabled)
		{
			ink = Theme.Muted;
			fill = ExpressiveTheme.Blend(Theme.SurfaceLow, Theme.Container, .55f);
		}
		else if (hover == id || press > 0)
			fill = ExpressiveTheme.Blend(fill, ink, .08f + .04f * press);

		float expansion = 4 * press;
		float top = (index == 0 ? 24 : 8) + expansion;
		float bottom = (index == count - 1 ? 24 : 8) + expansion;
		MaterialPaint.Fill(g, area, top, top, bottom, bottom, fill);
		if (focus == id)
			MaterialPaint.Stroke(g, RectangleF.Inflate(area, -2, -2), top - 2, top - 2, bottom - 2, bottom - 2,
				Theme.Focus, 2);

		float cy = area.Y + area.Height / 2;
		float left = area.Left + (icon == null ? 18 : 66);
		float right = area.Right - 48;
		if (icon != null)
		{
			Color leading = selected ? Theme.OnPrimaryContainer : enabled ? Theme.Accent : Theme.Muted;
			if (selected)
			{
				Card(new RectangleF(area.Left + 15, cy - 18, 36, 36), Theme.Accent, 18);
				leading = Theme.OnAccent;
			}
			Glyph(g, icon, area.Left + 33, cy, 23, leading);
		}
		float labelY = detail == null ? cy - 16 : cy - 24;
		Text(title, new RectangleF(left, labelY, right - left, 32), 19, ink, true);
		if (detail != null)
			Text(detail, new RectangleF(left, cy + 6, right - left, 22), 14, selected ? ink : Theme.Muted);
		if (!choice || selected)
			Glyph(g, selected ? "check" : "right", area.Right - 24, cy, 22, ink);
	}

	private void SettingsToggleRow(string id, RectangleF area, int index, int count,
		string title, string description, bool on, Action flip, bool enabled = true)
	{
		float top = index == 0 ? 24 : 8, bottom = index == count - 1 ? 24 : 8;
		Color background = enabled ? Theme.Container : Theme.Surface;
		if (hover == id && enabled) background = ExpressiveTheme.Blend(background, Theme.Text, .08f);
		MaterialPaint.Fill(g, area, top, top, bottom, bottom, background);
		Toggle(id, area, title, description, on, flip, enabled);
	}

	private void DrawSettingsTabs() => SectionTabs(new RectangleF(32, 124, 538, 53),
		(7, L.T("Général", "General")), (6, L.T("Performances", "Performance")), (9, L.T("À propos", "About")));

	private void DrawSettingsHeader(string label)
	{
		Button("settings-back", new RectangleF(32, 124, 55, 50), "", () => SettingsPage(ParentPage), glyph: "back", persist: false);
		Text(label, new RectangleF(105, 121, 1060, 57), 35, Theme.Text, true);
	}

	private void DrawPalettes()
	{
		bool photo = Wallpaper.Active && Settings.MatchImage;
		string imageName = L.T("Image", "Image");
		Text(L.T("Palettes", "Palettes"), new RectangleF(65, 225, 194, 54), 33, Theme.Text, true);
		Text(photo ? L.T("D’après l’image", "From image") : ExpressiveTheme.Name(Settings.Theme),
			new RectangleF(67, 278, 190, 33), 19, Theme.Accent, true);
		Card(new RectangleF(270, 229, 2, 94), Theme.OutlineVariant, 1);
		string[] keys = ExpressiveTheme.Keys;
		int count = keys.Length + (Wallpaper.Active ? 1 : 0);
		float step = 928f / count;
		for (int i = 0; i < count; i++)
		{
			bool image = i == keys.Length;
			string key = image ? "image" : keys[i];
			var palette = image ? ExpressiveTheme.ImagePalette : ExpressiveTheme.Get(key);
			bool selected = image ? photo : !photo && key == Settings.Theme;
			string id = "palette-" + key;
			float cx = 294 + (i + .5f) * step, cy = 257;
			var tile = new RectangleF(cx - step / 2 + 3, 202, step - 6, 148);
			Add(id, tile, () =>
			{
				Settings.MatchImage = image;
				if (!image) Settings.Theme = key;
			});
			if (!connectedMotion.TryGetValue(id, out var motion))
				motion = (new MotionSpring(selected ? 1 : 0), new MotionSpring(selected ? 1 : 0));
			AdvanceControl(ref motion.Shape, selected ? 1 : 0, MotionTokens.DesktopSpatialFast);
			AdvanceControl(ref motion.Color, selected ? 1 : 0, MotionTokens.DesktopEffectsFast);
			connectedMotion[id] = motion;
			float amount = Clamp(motion.Color.Value), press = Clamp(PressLevel(id));
			float r = 37 + 3 * motion.Shape.Value - press * 5;
			if (hover == id || focus == id)
				Card(new RectangleF(cx - 51, cy - 51, 102, 102), Color.FromArgb(32, Theme.Text), 51);
			if (focus == id) MaterialPaint.Stroke(g, tile, 32, Theme.Focus, 2);
			// Android-style palette disc: primary above two supporting tones.
			using var primary = new SolidBrush(palette.Accent);
			using var secondary = new SolidBrush(ExpressiveTheme.Blend(palette.Container, palette.Accent, .29f));
			using var tertiary = new SolidBrush(palette.Alternate);
			g.FillEllipse(primary, cx-r, cy-r, r*2, r*2);
			g.FillPie(secondary, cx-r, cy-r, r*2, r*2, 90, 90);
			g.FillPie(tertiary, cx-r, cy-r, r*2, r*2, 0, 90);
			if (amount > .01f)
			{
				using var ring = new Pen(Color.FromArgb((int)(amount * 255), Theme.Accent), 3.5f);
				g.DrawEllipse(ring, cx-r-6, cy-r-6, r*2+12, r*2+12);
				float size = Math.Max(1, 34 * motion.Shape.Value);
				Card(new RectangleF(cx - size/2, cy - size/2, size, size), palette.Background, size/2);
				if (size > 9) Glyph(g, "check", cx, cy, size * .72f, palette.Accent);
			}
			Text(image ? imageName : ExpressiveTheme.Name(key), new RectangleF(tile.X, 309, tile.Width, 32),
				18, selected ? Theme.Accent : Theme.Text, selected, StringAlignment.Center);
		}
	}

	private void DrawAppearance()
	{
		DrawSettingsHeader(L.T("Apparence", "Appearance"));
		Button("wallpaper", new RectangleF(926, 122, 322, 54), L.T("Image de fond", "Background image"),
			() => SettingsPage(4), filled: true, glyph: "photo", restRadius: 27, persist: false);
		Card(new RectangleF(32, 194, 1216, 166), Theme.SurfaceLow, 36);
		DrawPalettes();

		Card(new RectangleF(32, 376, 724, 227), Theme.Container, 32);
		Card(new RectangleF(773, 376, 475, 227), Theme.SurfaceLow, 32);
		Text(L.T("Couleur personnalisée", "Custom color"), new RectangleF(59, 392, 611, 57), 31, Theme.Text, true);
		Color seed = ExpressiveTheme.ParseSeed(Settings.CustomColor);
		string originalColor = Settings.CustomColor;
		string originalTheme = Settings.Theme;
		bool originalMatch = Settings.MatchImage;
		void RestoreColor()
		{
			Settings.CustomColor = originalColor;
			Settings.Theme = originalTheme;
			Settings.MatchImage = originalMatch;
		}
		Card(new RectangleF(605, 406, 121, 37), seed, 18);
		Slider("color-r", new RectangleF(57, 470, 211, 69), L.T("Rouge", "Red"), seed.R / 255f,
			value => SetComponent(0, value), display: seed.R.ToString(), cancel: RestoreColor);
		Slider("color-g", new RectangleF(286, 470, 211, 69), L.T("Vert", "Green"), seed.G / 255f,
			value => SetComponent(1, value), display: seed.G.ToString(), cancel: RestoreColor);
		Slider("color-b", new RectangleF(515, 470, 211, 69), L.T("Bleu", "Blue"), seed.B / 255f,
			value => SetComponent(2, value), display: seed.B.ToString(), cancel: RestoreColor);
		Text(Settings.CustomColor, new RectangleF(59, 555, 240, 32), 17, Theme.Muted, true);

		Text(L.T("Affichage", "Display"), new RectangleF(800, 385, 418, 48), 29, Theme.Text, true);
		SettingsToggleRow("watch-amoled", new RectangleF(793, 439, 435, 70), 0, 2,
			L.T("Montre AMOLED", "AMOLED watch"), L.T("Noir pur au poignet, sans image", "Pure black watch, no wallpaper"),
			Settings.WristAmoled, () => Settings.WristAmoled = !Settings.WristAmoled);
		SettingsToggleRow("reduced-motion", new RectangleF(793, 513, 435, 70), 1, 2,
			L.T("Réduire les animations", "Reduce motion"),
			MotionPreferences.SystemReduced ? L.T("Activé dans Windows", "Enabled by Windows")
				: L.T("Sur le bureau et la montre", "On the desktop and watch"), MotionPreferences.Reduced,
			() => Settings.ReduceMotion = !Settings.ReduceMotion, enabled: !MotionPreferences.SystemReduced);
	}

	private static void SetComponent(int channel, float value)
	{
		var seed = ExpressiveTheme.ParseSeed(Settings.CustomColor);
		int component = (int)Math.Round(Clamp(value) * 255);
		int r = channel == 0 ? component : seed.R;
		int green = channel == 1 ? component : seed.G;
		int b = channel == 2 ? component : seed.B;
		Settings.CustomColor = $"#{r:X2}{green:X2}{b:X2}";
		Settings.Theme = "custom";
		Settings.MatchImage = false;
	}

	private void DrawPlacementGuide()
	{
		int hand=placementHand;
		var draft=PreviewWristPlacement?.Invoke(hand);
		var pose=draft??(hand==1?Settings.WristLeft:Settings.WristRight);
		var state=WristAlignmentStatus?.Invoke(hand)??WristAlignment.None;
		bool busy=state==WristAlignment.Waiting || state==WristAlignment.Moving || state==WristAlignment.Scaling;
		DrawSettingsHeader(L.T("Calibrage guidé","Guided calibration"));
		string model=Settings.Model(hand);
		Text((hand==1?L.T("Gauche","Left"):L.T("Droite","Right"))+"  ·  "+
			(model==""?L.T("Profil initial","Initial profile"):model),new RectangleF(676,121,550,57),21,Theme.Alternate,true);
		Card(new RectangleF(32,192,598,425),Theme.SurfaceLow,36);
		Card(new RectangleF(644,192,604,425),Theme.SurfaceLow,36);
		Text(L.T("Vue de dessus","From above"),new RectangleF(59,206,270,42),22,Theme.Text,true);
		Text(L.T("Vue de côté","Side view"),new RectangleF(349,206,249,42),22,Theme.Text,true);
		var matrix=Pose.Placement(pose);
		void Diagram(int cx,bool side)
		{
			Card(new RectangleF(cx-140,252,280,280),Theme.Container,32);
			Card(new RectangleF(cx-19,337,38,172),Theme.SurfaceHigh,19);
			Card(new RectangleF(cx-28,313,56,60),Theme.SurfaceHigh,26);
			float x=WristView.WidthMeters*pose.Scale*.5f, y=WristView.HeightMeters*pose.Scale*.5f;
			PointF Project(float a,float b)
			{
				int row=side?4:0;
				return new PointF(cx+384*(matrix[row]*a+matrix[row+1]*b+matrix[row+3]),
					392+384*(matrix[8]*a+matrix[9]*b+matrix[11]));
			}
			using var fill=new SolidBrush(Color.FromArgb(86,Theme.Accent));
			using var edge=new Pen(Theme.Accent,3);
			using var marker=new Pen(Theme.Alternate,6);
			using var guide=new Pen(Theme.Muted,2){DashStyle=System.Drawing.Drawing2D.DashStyle.Dot};
			g.DrawLine(guide,new PointF(cx,392),Project(0,0));
			var outline=new[]{Project(-x,y),Project(x,y),Project(x,-y),Project(-x,-y)};
			g.FillPolygon(fill,outline);
			g.DrawPolygon(edge,outline);
			g.DrawLine(marker,Project(-x*.65f,y),Project(x*.65f,y));
		}
		Diagram(185,false);
		Diagram(477,true);
		Text(L.T("Repère coloré en haut du cadran","Color mark at the top of the dial")+"  ·  "+
			(pose.Scale*WristView.WidthMeters*100).ToString("0.#")+" cm",new RectangleF(60,544,540,53),18,Theme.Muted);
		void Step(int i,string text,bool active)
		{
			int y=216+i*66;
			Card(new RectangleF(672,y,47,47),active?Theme.Accent:Theme.Container,24);
			Text((i+1).ToString(),new RectangleF(689,y,30,46),20,active?Theme.OnAccent:Theme.Text,true);
			Text(text,new RectangleF(734,y,486,46),20,active?Theme.Text:Theme.Muted,active);
		}
		Step(0,L.T("Levez le poignet et regardez-le.","Raise your wrist and look at it."),draft==null);
		Step(1,L.T("Lancez le calage et restez immobile.","Start fitting and hold still."),state==WristAlignment.Waiting);
		Step(2,L.T("Ajustez avec le grip de l’autre main.","Adjust with the opposite grip."),draft!=null && state!=WristAlignment.Waiting);
		string info=!vr.Connected?L.T("Ouvrez SteamVR pour essayer le calage.","Start SteamVR to try fitting."):
			state==WristAlignment.Unavailable?L.T("Suivi perdu. Vérifiez la manette et le casque.","Check controller and headset tracking."):
			state==WristAlignment.Aligned?L.T("Cadran aligné. Vérifiez la position en VR.","Aligned. Check the fit in VR."):
			L.T("Le profil dépend du poignet et du modèle de manette.","Profiles follow wrist and controller model.");
		Text(info,new RectangleF(674,411,548,42),18,Theme.Alternate);
		Button("guide-fit",new RectangleF(671,465,550,60),L.T("Caler au poignet","Fit to wrist"),
			()=>FitWrist?.Invoke(hand),filled:draft==null,enabled:!busy && vr.Connected && FitWrist!=null,persist:false);
		Button("guide-cancel",new RectangleF(671,535,264,57),L.T("Annuler","Cancel"),
			()=>FinishWristPlacement?.Invoke(hand,false),enabled:draft!=null,persist:false);
		Button("guide-save",new RectangleF(943,535,278,57),L.T("Enregistrer","Save"),
			()=>FinishWristPlacement?.Invoke(hand,true),enabled:draft!=null && !busy,filled:draft!=null,persist:false);
	}

	private void DrawPlacement()
	{
		DrawSettingsHeader(L.T("Placement de la montre", "Watch placement"));
		Button("fit-guide",new RectangleF(940,122,298,54),L.T("Calibrage guidé","Guided calibration"),
			()=>SettingsPage(10),glyph:"watch",restRadius:27,persist:false);
		Card(new RectangleF(32, 192, 1216, 425), Theme.SurfaceLow, 36);
		int hand = placementHand;
		WristPlacement SavedPlacement() => hand == 1 ? Settings.WristLeft : Settings.WristRight;
		WristPlacement draft = PreviewWristPlacement?.Invoke(hand);
		WristPlacement p = draft ?? SavedPlacement();
		bool preview = draft != null;
		WristAlignment alignment = WristAlignmentStatus?.Invoke(hand) ?? WristAlignment.None;
		bool waiting = alignment == WristAlignment.Waiting;
		bool busy = waiting || alignment == WristAlignment.Moving || alignment == WristAlignment.Scaling;

		Button("fit-left", new RectangleF(56, 211, 136, 51), L.T("Gauche", "Left"),
			() => placementHand = 1, selected: hand == 1, joinRight: true, persist: false);
		Button("fit-right", new RectangleF(196, 211, 136, 51), L.T("Droite", "Right"),
			() => placementHand = 2, selected: hand == 2, joinLeft: true, persist: false);
		Button("fit-preview", new RectangleF(361, 211, 244, 51), L.T("Aperçu en VR", "Preview in VR"),
			() => CalibrateWrist?.Invoke(hand), glyph: "watch", selected: preview,
			enabled: vr.Connected && CalibrateWrist != null, persist: false);
		Button("fit-align", new RectangleF(618, 211, 272, 51), L.T("Orienter vers moi", "Face me"),
			() => AlignWrist?.Invoke(hand), enabled: vr.Connected && AlignWrist != null && !busy, persist: false);
		Button("fit-wrist", new RectangleF(903, 211, 319, 51), L.T("Caler au poignet", "Fit to wrist"),
			() => FitWrist?.Invoke(hand), filled: true, enabled: vr.Connected && FitWrist != null && !busy,
			persist: false);
		Card(new RectangleF(45, 271, 585, 283), Theme.Container, 25);
		Card(new RectangleF(652, 271, 583, 283), Theme.Container, 25);

		void EditPlacement(Action change)
		{
			// A VR action can replace the preview while a desktop slider still has capture.
			if (!ReferenceEquals(p, PreviewWristPlacement?.Invoke(hand) ?? SavedPlacement())) return;
			CancelWristAlignment?.Invoke(hand);
			change();
		}

		void AdjustSlider(string id, int x, int y, string label, float value, float min, float max, float increment,
			Action<float> change, string display)
		{
			Slider(id, new RectangleF(x, y, 554, 60), label, (value - min) / (max - min),
				t => EditPlacement(() => change(min + t * (max - min))), display: display,
				centered: min < 0 && max == -min, persist: !preview, step: increment / (max - min));
		}

		Text(L.T("Position et largeur", "Position and width"), new RectangleF(57, 275, 554, 33), 23, Theme.Text, true);
		Text(L.T("Orientation sur la manette", "Orientation on the controller"), new RectangleF(665, 275, 554, 33),
			23, Theme.Text, true);
		AdjustSlider("fit-x", 56, 314, L.T("X · Latéral (+ droite)", "X · Sideways (+ right)"), p.X, -.2f, .2f, .005f,
			v => p.X = v, (p.X * 100).ToString("+0.#;-0.#;0") + " cm");
		AdjustSlider("fit-y", 56, 375, L.T("Y · Hauteur (+ haut)", "Y · Height (+ up)"), p.Y, -.2f, .2f, .005f,
			v => p.Y = v, (p.Y * 100).ToString("+0.#;-0.#;0") + " cm");
		AdjustSlider("fit-z", 56, 436, L.T("Z · Profondeur (− avant)", "Z · Depth (− forwards)"), p.Z, -.2f, .2f, .005f,
			v => p.Z = v, (p.Z * 100).ToString("+0.#;-0.#;0") + " cm");
		AdjustSlider("fit-size", 56, 497, L.T("Largeur du cadran", "Watch face width"), p.Scale, .75f, 1.5f, .05f,
			v => p.Scale = v, (p.Scale * WristView.WidthMeters * 100).ToString("0.#") + " cm");
		AdjustSlider("fit-tilt", 664, 314, L.T("X · Inclinaison", "X · Pitch"), p.Pitch, -180, 180, 3,
			v => p.Pitch = v, p.Pitch.ToString("+0;-0;0") + "°");
		AdjustSlider("fit-yaw", 664, 375, L.T("Y · Lacet", "Y · Yaw"), p.Yaw, -180, 180, 3,
			v => p.Yaw = v, p.Yaw.ToString("+0;-0;0") + "°");
		AdjustSlider("fit-roll", 664, 436, L.T("Z · Rotation", "Z · Roll"), p.Roll, -180, 180, 3,
			v => p.Roll = v, p.Roll.ToString("+0;-0;0") + "°");
		Button("fit-reset", new RectangleF(664, 503, 554, 40), L.T("Réinitialiser ce poignet", "Reset this wrist"),
			() => EditPlacement(() =>
			{
				WristPlacement defaults = WristPlacement.Default;
				p.X = defaults.X; p.Y = defaults.Y; p.Z = defaults.Z;
				p.Pitch = defaults.Pitch; p.Yaw = defaults.Yaw; p.Roll = defaults.Roll; p.Scale = defaults.Scale;
			}), persist: !preview);

		string status = alignment switch
		{
			WristAlignment.Waiting => L.T("Gardez le poignet immobile dans la position de lecture.", "Hold your wrist steady in a reading position."),
			WristAlignment.Aligned => L.T("Orientation alignée. Vérifiez le cadran en VR avant d’enregistrer.", "Orientation aligned. Check the watch in VR before saving."),
			WristAlignment.Unavailable => L.T("Suivi introuvable. Vérifiez le casque et la manette de ce côté.", "Tracking unavailable. Check your headset and the selected controller."),
			WristAlignment.Moving => L.T("Pour changer la taille, maintenez aussi la gâchette.", "Hold the trigger as well to resize."),
			WristAlignment.Scaling => L.T("Avancez pour agrandir, reculez pour réduire.", "Push forward to enlarge, pull back to shrink."),
			_ when preview => L.T("Fermez le tableau de bord SteamVR, visez la montre et serrez le grip.", "Close the SteamVR dashboard, aim at the watch and squeeze the grip."),
			_ when !vr.Connected => L.T("Démarrez SteamVR pour essayer le placement en VR.", "Start SteamVR to preview the placement in VR."),
			_ => L.T("Les réglages sont propres à chaque poignet.", "Each wrist has its own settings.")
		};
		Color statusInk = alignment == WristAlignment.Unavailable ? Theme.Warning : preview ? Theme.Alternate : Theme.Muted;
		Text(status, new RectangleF(57, 564, 770, 36), 17, statusInk);
		if (!preview) return;
		Button("fit-cancel", new RectangleF(848, 561, 170, 42), L.T("Annuler", "Cancel"),
			() => FinishWristPlacement?.Invoke(hand, false), enabled: FinishWristPlacement != null, persist: false);
		Button("fit-save", new RectangleF(1026, 561, 192, 42), L.T("Enregistrer", "Save"),
			() => FinishWristPlacement?.Invoke(hand, true), filled: true, glyph: "check",
			enabled: FinishWristPlacement != null && !busy, persist: false);
	}

	private void DrawLanguage()
	{
		DrawSettingsHeader(L.T("Langue", "Language"));
		Card(new RectangleF(32, 192, 1216, 421), Theme.SurfaceLow, 36);
		int rows = (L.Codes.Length + 3) / 3;
		for (int i = 0; i <= L.Codes.Length; i++)
		{
			string code = i == 0 ? "" : L.Codes[i - 1];
			int column = i / rows;
			int row = i % rows;
			int count = Math.Min(rows, L.Codes.Length + 1 - column * rows);
			SettingsListRow(i == 0 ? "lang-system" : "language-" + code,
				new RectangleF(55 + 390 * column, 212 + row * 64, 388, 60), row, count,
				i == 0 ? L.T("Langue de Windows", "Windows language") : L.Name(code), null, null,
				() => SetLanguage?.Invoke(code), choice: true, selected: Settings.Lang == code);
		}
	}

	private void DrawAbout()
	{
		DrawSettingsTabs();
		Card(new RectangleF(32, 193, 704, 410), Theme.SurfaceLow, 36);
		Card(new RectangleF(756, 193, 492, 410), Theme.PrimaryContainer, 36);
		Text(L.T("Mises à jour", "Updates"), new RectangleF(64, 213, 615, 66), 40, Theme.Text, true);
		string state = Updater?.State switch
		{
			Updater.Checking => L.T("Vérification en cours", "Checking for updates"),
			Updater.Available => L.F("Version {0} disponible", "Version {0} available", Updater.Latest),
			Updater.Downloading => L.T("Téléchargement de la mise à jour", "Downloading update"),
			Updater.Ready => L.T("Installation de la mise à jour", "Installing update"),
			Updater.Failed => L.T("Échec de la mise à jour", "Update failed"),
			Updater.UpToDate => L.T("MixMic est à jour", "MixMic is up to date"),
			_ => L.T("Vérifier la dernière version", "Check for the latest version")
		};
		Card(new RectangleF(64, 285, 640, 115), Theme.Container, 26);
		Text(state, new RectangleF(84, 300, 600, 43), 23, Theme.Text, true);
		if (Updater?.State == Updater.Downloading)
			Bar(new RectangleF(84, 363, 600, 12), Updater.Progress, Theme.Accent);
		else if (Updater?.State == Updater.Failed)
			Text(Updater.Error, new RectangleF(84, 346, 600, 44), 17, Theme.Warning, wrap: true);
		string button = Updater?.State == Updater.Available ? L.T("Installer", "Install") : L.T("Vérifier", "Check");
		bool busy = Updater?.State == Updater.Checking || Updater?.State == Updater.Downloading || Updater?.State == Updater.Ready;
		Button("update", new RectangleF(64, 423, 630, 56), button, () =>
		{
			if (Updater?.State == Updater.Available) Updater.Download();
			else Updater?.Check();
		}, filled: true, glyph: "check", enabled: Updater != null && !busy);
		SettingsToggleRow("updates-auto", new RectangleF(64, 500, 640, 72), 0, 1,
			L.T("Vérifications automatiques", "Check automatically"),
			L.T("Vérifier les nouvelles versions sur GitHub", "Check for new releases on GitHub"),
			Settings.Updates, () => Settings.Updates = !Settings.Updates);

		Card(new RectangleF(788, 225, 58, 58), Theme.Accent, 21);
		Glyph(g, "wave", 817, 254, 31, Theme.OnAccent);
		Text("MixMic", new RectangleF(861, 216, 352, 69), 46, Theme.OnPrimaryContainer, true);
		Text(L.F("Version {0} · Licence MIT", "Version {0} · MIT License", Net.Version),
			new RectangleF(788, 311, 421, 34), 21, Theme.OnPrimaryContainer, true);
		Text("LRCLIB  ·  FastEnhancer  ·  OpenVR", new RectangleF(788, 359, 415, 44), 18, Theme.OnPrimaryContainer);
		Button("project", new RectangleF(788, 480, 425, 69), L.T("Voir sur GitHub", "View on GitHub"),
			() => OpenProject(Net.Home), glyph: "arrow");
	}

	private static void OpenProject(string url)
	{
		try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
		catch (System.ComponentModel.Win32Exception) { }
	}

	private void DrawStartup()
	{
		targets.Clear();
		Card(Canvas, Color.FromArgb(188, Color.Black), 0);
		Card(new RectangleF(338, 199, 604, 327), Theme.SurfaceHigh, 35);
		Card(new RectangleF(615, 224, 50, 50), Theme.PrimaryContainer, 18);
		Glyph(g, "wave", 640, 249, 30, Theme.OnPrimaryContainer);
		Text(L.T("Ouvrir MixMic avec Windows ?", "Open MixMic with Windows?"), new RectangleF(374, 284, 532, 50),
			31, Theme.Text, true, StringAlignment.Center);
		Text(L.T("MixMic restera près de l’horloge, prêt pour SteamVR.", "MixMic stays in the notification area, ready for SteamVR."),
			new RectangleF(393, 345, 494, 67), 19, Theme.Muted, false, StringAlignment.Center, true);
		Button("startup-no", new RectangleF(390, 433, 233, 59), L.T("Plus tard", "Later"),
			() => AnswerStartup(false), restRadius: 30);
		Button("startup-yes", new RectangleF(637, 433, 255, 59), L.T("Activer", "Turn on"), () => AnswerStartup(true), filled: true);
	}

	private void AnswerStartup(bool enabled)
	{
		AskStartup = false;
		Settings.StartupAsked = true;
		if (enabled) SetStartup?.Invoke(true);
	}
}
