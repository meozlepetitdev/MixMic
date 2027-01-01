<h1 align="center">MixMic</h1>

<p align="center"><b>Play music from any app into your VRChat microphone, mixed with your voice.</b><br>
No mic switching, nothing injected into the game. Runs in the SteamVR dashboard or as a desktop window.</p>

<p align="center"><a href="https://github.com/meozlepetitdev/MixMic/releases/latest"><b>Download</b></a> · <a href="README.fr.md">Français</a></p>

![MixMic music panel](docs/screenshots/en/ecran0.png)

**New in 1.18** — Lyrics › Sources › Timing adjusts caption timing on both displays by up to five seconds. Positive values advance the text. TTML voice tags distinguish singers. Three dots mark known instrumental gaps. Online lookup reuses up to 32 synchronized documents in `%APPDATA%\MixMic\lyrics-cache`, ignoring entries older than seven days and pruning on write. Local imports take priority.

Smart Island animates art changes, grouped messages and charging. The microphone dot follows input level. Mic studio offers optional voice leveling, noise attenuation between phrases and per-input profiles. Processing needs a mic routed through MixMic. Performance shows slow MixMic cycles over the past 30 seconds.

The desktop and SteamVR dashboard share a [Material 3 Expressive](https://m3.material.io/) interface with bottom navigation, shape-changing controls, and Roboto Flex typography. Choose a palette or reduce motion under **Settings › Appearance**. MixMic also follows the Windows animation setting. [Motion and spring settings](docs/MOTION.md)

## Watch faces and widgets

The [MixMic release](https://github.com/meozlepetitdev/MixMic/releases/latest) includes the SteamVR watch. Wrist Lab is for local development only.

Under **Watch › Placement**, select **Free** for manual placement on any avatar. To use a compatible 4-bit or 10-bit Auto profile, enable OSC in VRChat and **OSC connection** in MixMic. The download contains the Windows app and its runtime files only.

**Stereo avatar** requires a watch with compatible OSC markers. After calibration, auto tracking adjusts delay and smoothing. MixMic processes small regions of both SteamVR views in memory to locate the case rim. Switch to manual tuning under **OSC diagnostics**.

With an Auto v3 profile, the case and dial share one SteamVR texture. Mirrors and other players retain the avatar's 3D watch. Auto v2 profiles keep their separate case. To adjust either profile, aim at the dial and hold the opposite grip. Move or turn your hand, add the trigger to resize, then release and save. Adjustments stay local to the profile and controller model.

Other players can see wake, mute, a message indicator and charging. The 10-bit variant also shares the accent color and visualizer level. These parameters carry no message text, images or audio. The option is off by default.

Aim at the watch with your other controller, hold the grip to move it and use the trigger while holding to resize. Save to keep the result for this controller model and wrist.

**Signal VR** is optional. Under **Watch › Filters › Signal VR**, preview the headset banner and the Céleste alert. MixMic checks arrivals locally against a signed list. Targeted hiding takes effect next session if MixMic stays open while VRChat exits.

Paste your VRCX friend export (CSV or JSON) under **Watch › Filters** for join and leave alerts. This page also controls Discord grouping and optional Smart DND while sending music in VRChat. The Discord client controls which messages reach XSOverlay. Server mute state is absent from the message payload. [Setup and limitations](dev/equicord/README.md)

Under **Settings › Faces and widgets**, choose Music (default), Analog, Digital or Minimal. Each face remembers either lyrics or a pair of widgets. Choose from VR session, Trackers, Controllers and Track. Picking a widget already in use swaps their positions. [Preview all four faces](docs/screenshots/fr/cadrans.png)

Tap **Trackers** to see remaining time and estimated local end time. Initial learning requires ten minutes, two drops and three percentage points of loss. MixMic stores separate charge and discharge rates per device serial in `%APPDATA%\MixMic\tracker-rates.txt`. Battery alerts can warn at about 20 minutes remaining. During charging, the watch estimates time to full when data is available. To reset learning, close MixMic and remove this file.

Open **Smart Island › Preferences › Smart Island 3.0** to scale the island from 100 to 145%, show the running timer or music on wake, and enable the optional sleep clock after 45 seconds of sustained headset tilt. Tap the clock or sit upright to wake.

Tap the tracking warning to locate the affected tracker. Disconnected devices remain visible briefly. Enable **Tools › Alerts › Tracking loss** for a vibration when tracking drops for two seconds after a stable signal.

**Smart wake and sleep** uses headset direction and wrist position. Raise your wrist and face the dial to wake it. Lower your hand or turn away to hide it. Turn this option off to restore the previous visibility thresholds.

## Watch startup

The first VRChat wake plays a **10-second** intro. On later wakes **Smart Glance** starts as a centered capsule. Face it for **0.7 seconds** or tap to expand. The clock opens Tools. The capsule only returns on wake.

Under **Settings › Faces and widgets › Display and visualizer**, choose a wrist, set night mode and select [Wave, Spectrum or Orbit](docs/screenshots/fr/smart-glance.png). Auto uses a warm palette from 10 PM to 7 AM local PC time. Day and Night override the schedule.

The Music face analyzes the selected app locally on Windows 11 even when mic send is off. VB-Cable requires mic send. Analysis pauses in sleep. Select Off for a simple progress bar. The settings preview uses sample values. Reduce motion freezes the visualizer and skips transitions. Also disable Smart Glance for immediate access.

Choose **Settings › Appearance › AMOLED watch** for a pure black background on your wrist. Your palette stays active. Turn it off to restore your previous background.

## Background image

Choose **Settings › Appearance › Background image** to pick a local JPG, PNG, BMP or GIF (first frame only, up to 32 MB, 36 megapixels and 16,384 pixels per side). The desktop, SteamVR dashboard and watch can use colors from the picture. Turn off **Image colors** to restore your palette. Adjust background dimming and card opacity, or turn off **Watch background** for a solid dial. **Remove** deletes only the local JPEG copy in %APPDATA%\MixMic\background.jpg.

[Player preview](docs/screenshots/fr/lecteur-fond.png) · [Watch preview](docs/screenshots/fr/poignet-fond.png)

Under **Appearance**, select a three-tone disc to change palettes. The **Image** disc restores the wallpaper palette. When an update is available, click the banner, Windows notification or watch badge to open **Settings › About**. Choose **Install** to proceed. Dismiss the banner to silence reminders for that release.

While connected to SteamVR, MixMic raises its process priority from Normal to Above Normal and limits background PC repaints. It respects an existing custom priority. To refine wrist pointing, aim the opposite controller at the watch with the dashboard open and hold both hands steady briefly. MixMic uses the [driver tip pose](https://github.com/ValveSoftware/openvr/wiki/Input-Profiles) where available and compares it with dashboard laser samples for the session. Accuracy depends on tracking and driver support.

## Features

- **Any app as the source**: Spotify, a browser, a media player… Only that app is captured, never VRChat or the rest of your PC. The VB-Cable input works too.
- **Voice and music mixed** in the mic VRChat already uses, with a music volume and automatic lowering while you speak.
- **10-band equalizer with 8 presets** for the music you send.
- **Microphone noise suppression** on CPU with [FastEnhancer Base 48 kHz](https://github.com/aask1357/fastenhancer), applied before music is mixed in. MixMic adds about 21 ms for filtering, excluding the Windows and device audio path.
- **SteamVR dashboard panel** and a watch face with controller input.
- **Synced lyrics** with local TTML/LRC, Windows playback timing, optional AMLL and [LRCLIB](https://lrclib.net). Off until you turn them on.
- **Mixer › Dynamics** offers adjustable speech ducking and optional music leveling before the music fader. Smart Gain targets −18 dBFS RMS with a −12 to +6 dB range at full strength. Direct Steam Link uses mic peak levels. The final limiter remains active.
- **Portrait wrist watch** in VR with local time, song and artist, playback progress, active lyrics, and quick controls for playback, microphone mute, and music sending.
- **SteamVR batteries** for headsets, controllers, and trackers when reported by their drivers, with charging and low-battery indicators.
- **Appearance** with four palettes, a custom color, and a reduce-motion setting shared by the desktop and wrist interfaces.
- **Playback controls**, cover art and progress for apps that publish them to Windows.
- **Updates from GitHub**: MixMic checks once a day and installs a new version only when you click Install.
- **Notification area icon**, optional start with Windows, CPU/GPU/memory monitor.
- **14 languages**: English, French, German, Spanish, Italian, Portuguese (Brazil), Polish, Dutch, Turkish, Russian, Ukrainian, Japanese, Korean and Chinese (simplified). It follows the language of Windows; change it in the About tab.
- **Local audio processing**, with no account or telemetry. See [Privacy](#privacy).

## Requirements

- Windows 11, 64-bit. Capturing a single app needs Windows 11; on Windows 10 only the VB-Cable input works.
- Steam, which installs the *Steam Streaming Microphone* device. [VB-Cable](https://vb-audio.com/Cable/) works instead or in addition.
- Optional: SteamVR for the dashboard panel. Noise suppression needs Windows 11 24H2 or later.

## Install

1. Download `MixMic-<version>.zip` from the [latest release](https://github.com/meozlepetitdev/MixMic/releases/latest).
2. Extract it to a folder you will keep, for example `Documents\MixMic`. *Start with Windows* points to that folder.
3. Run `MixMic.exe`. The app is not code-signed, so Windows SmartScreen may warn you: **More info → Run anyway**.
4. On first launch, MixMic asks whether it should start with Windows.

## Set up

Pick the line that matches your setup:

| Your setup | MixMic, Microphone tab | VRChat microphone |
|---|---|---|
| Quest with Steam Link | **Steam Link mic (Quest)** | Steam Streaming Microphone |
| Quest with Steam Link, with noise suppression | **Steam Link mic (Quest)** + **Virtual cable output** (needs VB-Cable) | CABLE Output |
| Any other headset (Index, Vive, Pico, Quest over Air Link or Virtual Desktop…) or a desk mic | **your microphone** | Steam Streaming Microphone, or CABLE Output with *Virtual cable output* |

Then:

1. In VRChat, turn off **Noise Suppression**. Otherwise VRChat filters the music out.
2. In MixMic, open **Mixer › Source** and choose the app to send.
3. In **Player**, turn on **Send music**. Its status explains what is happening.

The **Settings** tab always shows which microphone to pick in VRChat.

## Using MixMic

| Tab | What it does |
|---|---|
| Player | Playback, Spotify volume in Windows, sending on/off, music sent to the mic and lowering while you speak |
| Lyrics | Synced lyrics, wrist player |
| Source | The app to capture, or the VB-Cable input |
| Equalizer | 10 bands and 8 presets for the music others hear |
| Microphone | Your mic, its volume, noise suppression, virtual cable output, voice path and latency |
| Latency | Low-latency output, Bluetooth warning, VB-Cable buffer |
| Performance | CPU, GPU, memory, and the apps that matter in VR |
| Settings | Start with Windows, close to the notification area, launch with SteamVR, VRChat checklist |
| About | Language, updates, project page |

Closing or minimizing the window keeps MixMic running next to the clock. Click the icon to open it; right-click for quick toggles and **Quit**.

<p align="center">
<img src="docs/screenshots/en/ecran1.png" width="49%" alt="Source tab">
<img src="docs/screenshots/en/ecran2.png" width="49%" alt="Equalizer tab">
<img src="docs/screenshots/en/ecran4.png" width="49%" alt="Microphone tab">
</p>

### Voice changer

Choose **Mic › Voice**, select a profile and turn on the switch. Try **Velvet** for a subtle lower register or **Clear** for a slight lift. Select **Tone only** to keep your pitch and adjust warmth or brightness. If you hear metallic speech, try one noise suppressor at a time in MixMic and VRChat. **Reset** returns both controls to zero. Turning the effect off keeps your settings.

Select a physical microphone or, for the Steam Link mic, enable VB-Cable output and select **CABLE Output** in VRChat. Direct Steam Link audio bypasses the app. Processing runs locally on the CPU and adds 16 ms for pitch shifts. Tone only adds no buffering delay. Only the microphone path is affected. See **Mic › Latency** for the estimated total and [Voice processing](docs/VOICE.md) for limitations.

### Lyrics and the wrist player

![MixMic watch-style wrist player](docs/screenshots/en/poignet.png)

- **Lyrics › Sources** lets you import a synced LRC or TTML file for the current song. Local imports take priority and remain under `%APPDATA%\MixMic\lyrics` until removed. The wrist follows line, word or syllable timing when present. For line-only tracks, the estimated word animation is optional. Disable it in Sources to keep only real timing. Reduce motion disables the sweep. Plain lyrics can be scrolled on the desktop.
- **Wrist player**: choose *Left* or *Right* under Watch › Placement, then look at that wrist in VR. The watch shows the local time, track, progress, current and next lyric, microphone state, and send state. With the SteamVR dashboard closed, aim the opposite controller at the watch. Press the trigger when the dot reaches a button, then release before the next click. VRChat may also receive the trigger. Direct touch works without the trigger. Select synced lyrics for the expanded view. It hides when you look away.
- **Wrist tools** — Select the four dots by the date. [Volume](docs/screenshots/en/poignet-volume.png) lets you choose **Mic send** or **Spotify**. Drag the slider or adjust in 5% steps. [Alerts](docs/screenshots/en/poignet-alerts.png) sends two pulses to the watch controller when a device reports low battery while unplugged. Choose 10%, 15% (default), 20%, or 25%, or switch alerts off. [Timer](docs/screenshots/en/poignet-chrono.png) shows the time since MixMic connected to SteamVR and a separate stopwatch that keeps running across tabs. Pause before resetting.
- **Spotify · Windows** — Play a track in the Spotify desktop app to use the Windows mixer slider on the Player screen or wrist. It works with mic sending off and preserves mute. No account linking is needed. It leaves the system volume, other apps, web player and remote Spotify Connect devices alone.
- **Music levels** — Since 1.9.3, Spotify and Mic send use a logarithmic scale on desktop and wrist. Five points correspond to 2 dB between 1% and 100%. Zero is silent. The update keeps existing gains, so displayed percentages can change and may differ from the Windows mixer.
- **Body** maps battery percentages to SteamVR roles. Your left side appears on the left. Open **List** and select a tracker to override its position locally. **Use SteamVR role** restores automatic assignment. Unmapped devices remain in the list. Shared positions show the lowest known charge. [See the body view](docs/screenshots/en/poignet-corps.png)
- **VR batteries**: select the battery ring to see connected headsets, controllers, and trackers. A dash means SteamVR did not report a level.
- Open **Wrist placement** from the top-right button on the watch or *Settings › Watch placement*. Select *Fit to wrist* and raise your hand as if checking the time. With the SteamVR dashboard closed, aim at the dial and hold the opposite grip to move it. Also hold the trigger to resize it. Release and save. [SteamVR placement guide](docs/WRIST-PLACEMENT.md)

Choose one of four clock styles under **Watch faces and widgets**. In **Smart Island › Sounds and vibration**, select an output, preview the 16 built-in Céleste sounds across five families or replace individual cues with short PCM WAV files. Streamer mode partially hides usernames and mentions and hides avatars. Message text remains visible. [Smart Island and VRChat setup (French)](docs/SMART-ISLAND.md)

[Battery view](docs/screenshots/en/poignet-batteries.png) · [Wrist placement](docs/screenshots/en/poignet-recalage.png) · [Appearance](docs/screenshots/en/apparence.png)

With the SteamVR dashboard closed, point the opposite controller at the dial or bring it close. Squeeze the grip for 0.16 seconds and move or rotate that hand. The initial movement counts even if the ray leaves the dial. Hold the trigger as well to resize. Release grip to inspect the result, then choose **Save** or close the placement screen to discard. Tracking loss cancels the current drag.

### Updates

Once a day, MixMic asks GitHub whether a new version exists. If so, a notification appears and the About tab shows **Install**. MixMic downloads the ZIP and checks its SHA-256 and version. An installer waits for MixMic to close, then replaces its files and restarts it. Your settings stay. If the updater in an older version fails, close MixMic and extract the newer archive into its installation folder once. Nothing installs without your click. Turn off *Check automatically* in the About tab to stop the daily check.

### Languages

The interface follows the language of Windows; choose another one in the About tab. Additional translations are stored in `lang/<code>.po` files in gettext format. English and French use source strings in the app.

### VB-Cable as the source

In Windows Settings › System › Sound › Volume mixer, set the output of the app you want to **CABLE Input**, then choose **VB-Cable input** in the Source tab.
One VB-Cable cannot be the source and the mic output at the same time: MixMic tells you if you try.

### Lower latency

1. Avoid Bluetooth headphones: they delay everything you hear by about 200 ms.
2. Without noise suppression or cable, your voice does not go through MixMic at all.
3. With the cable: keep **Low-latency output** on and set VB-Cable's buffer to 1024 (VB-Cable control panel, as administrator, then restart).
4. Steam Link: PC on Ethernet, headset on 5 GHz Wi-Fi near the router.

## Troubleshooting

**Others can't hear the music.** Check the VRChat microphone against the Settings tab, that *Send music* is on, and that the source app is playing. The status line under *Send music* says what is missing.

**The music sounds muffled or cuts out.** Turn off Noise Suppression in VRChat.

**An app stays at 1% volume after an older MixMic session.** Open that app and restart MixMic to restore volumes saved by the old monitoring feature.

**My Steam Link mic is muted in Windows.** While you use another mic, MixMic mutes the Steam Link mic so your voice isn't sent twice. It undoes this when it quits or when SteamVR closes. If it crashed, start MixMic and choose *Steam Link mic (Quest)*.

**No lyrics for a song.** LRCLIB is a community database, and not every song is in it. Titles with extras such as *(Official Video)* are cleaned before the search. Lyrics need an app that publishes the song to Windows (the cover art shows in the Music tab).

**I don't see the wrist player.** It only shows in VR with SteamVR running, on the wrist chosen under Watch › Placement, when the back of that wrist faces your eyes.

**An update failed.** The About tab says why. Your current version keeps working; click **Retry**, or download the zip by hand from the [releases](https://github.com/meozlepetitdev/MixMic/releases).

**My antivirus or SmartScreen warns about MixMic.** The executable is not code-signed. The source is all here, and you can build it yourself (see below).

**Uninstall.** In Settings, set *Start with Windows* and *Launch with SteamVR* to No, quit from the tray icon, then delete the MixMic folder and `%APPDATA%\MixMic`.

## Privacy

MixMic processes the sound of the app and the microphone you choose on your PC only: no audio ever leaves it. There is no account and no telemetry. Settings are stored in `%APPDATA%\MixMic`.

Optional network features include the following.

- **Lyrics**, off by default. MixMic prefers LRCLIB word timings and can search [lrc.red](https://lrc.red/api) by title and artist when these are unavailable. Online lookup can send the title, artist, album and length to [LRCLIB](https://lrclib.net). Paste a Spotify track link in Sources to look up that ID on AMLL via GitHub. Disable online lookup for local imports only.
- **Signal VR** fetches a signed feed about once an hour when enabled. The last 32 arrivals in the instance and 24 alerts in the session stay in memory. Trusted profiles are stored locally. The wrist can open a prefilled form on the PC. You review and submit it yourself.
- **Update check**, on by default. Once a day, and when you click Check, MixMic reads the latest release of this repository from the GitHub API; when you click Install, it downloads the zip from GitHub. Turn off *Check automatically* in the About tab to stop it.

Like any web request, these reveal your IP address to the server. See [LRCLIB](https://lrclib.net) and [GitHub](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement).

## How it works

MixMic captures the chosen app with the Windows per-process loopback API, mixes it with your voice, and plays the result into *Steam Streaming Microphone*, a loopback device where Steam Link already sends a Quest's voice, or into VB-Cable. VRChat only sees an ordinary microphone, so nothing touches the game. The SteamVR panel is an OpenVR dashboard overlay drawn with GDI+.

## Build from source

```
build.cmd
```

Run `build.cmd` on Windows 11. It downloads the pinned Microsoft C# compiler from NuGet, checks its SHA-256, and builds the app with the Windows metadata already installed on Windows. The app lands in `out\MixMic\`.

- `build.cmd release` also creates `dist\MixMic-<version>.zip` and its SHA-256.
- `MixMic.exe --shots <folder> --lang fr` exports the UI and wrist-player screenshots.
- `MixMic.exe --selftest` plays short tones into the Steam Streaming Microphone: don't run it while you are in VRChat.
- The translations in `lang\` are built into the exe. Tagging a commit `v<version>` builds and publishes a GitHub release.

The MIT-licensed C# source is available for local builds. Issues and pull requests are welcome in English or French.

## License

MixMic is released under the [MIT License](LICENSE). The noise suppression model is FastEnhancer by AHN Sung Hwan, also MIT; see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

MixMic is not affiliated with VRChat, Valve, Meta, Spotify or VB-Audio.
