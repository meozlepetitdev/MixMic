<p align="center"><img src="docs/icon.png" width="96" alt=""></p>

<h1 align="center">MixMic</h1>

<p align="center"><b>Play music from any app into your VRChat microphone, mixed with your voice.</b><br>
No mic switching, nothing injected into the game. Runs in the SteamVR dashboard or as a desktop window.</p>

<p align="center"><a href="../../releases/latest"><b>Download</b></a> · <a href="README.fr.md">Français</a></p>

![MixMic in the SteamVR dashboard](docs/screenshots/en/music.png)

## Features

- **Any app as the source**: Spotify, a browser, a media player… Only that app is captured, never VRChat or the rest of your PC. The VB-Cable input works too.
- **Voice and music mixed** in the mic VRChat already uses, with a music volume and automatic lowering while you speak.
- **Two 10-band equalizers with 8 presets**: one for what others hear, one for what you hear. Your voice is never equalized.
- **Listen through MixMic** on the output of your choice, with its own equalizer.
- **Noise suppression** for your mic (FastEnhancer model, 21 ms, runs locally).
- **SteamVR dashboard panel** that looks and feels like SteamVR, with controller haptics.
- **Synced lyrics** that scroll with the song, from the free [LRCLIB](https://lrclib.net) database. Off until you turn them on.
- **Karaoke mode**: removes the singer's voice, in the mic and in your ears, so you can sing over the music.
- **Wrist player** in VR: look at your wrist to see the song, its lyrics and four buttons you tap with your other hand.
- **Playback controls**, cover art and progress for apps that publish them to Windows.
- **Updates from GitHub**: MixMic checks once a day and installs a new version only when you click Install.
- **Notification area icon**, optional start with Windows, CPU/GPU/memory monitor.
- **14 languages**: English, French, German, Spanish, Italian, Portuguese (Brazil), Polish, Dutch, Turkish, Russian, Ukrainian, Japanese, Korean and Chinese (simplified). It follows the language of Windows; change it in the About tab.
- **Light and private**: about 25 MB of RAM, no account, no telemetry. See [Privacy](#privacy).

## Requirements

- Windows 11, 64-bit. Capturing a single app needs Windows 11; on Windows 10 only the VB-Cable input works.
- Steam, which installs the *Steam Streaming Microphone* device. [VB-Cable](https://vb-audio.com/Cable/) works instead or in addition.
- Optional: SteamVR for the dashboard panel. Noise suppression needs Windows 11 24H2 or later.

## Install

1. Download `MixMic-<version>.zip` from the [latest release](../../releases/latest).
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
2. In MixMic, **Source** tab: choose the app to send.
3. **Music** tab: **Send music → Yes**. The line under it tells you what is happening.

The **Settings** tab always shows which microphone to pick in VRChat.

## Using MixMic

| Tab | What it does |
|---|---|
| Music | Playback, sending on/off, music volume, lowering while you speak, mic equalizer on/off |
| Lyrics | Synced lyrics, karaoke mode, wrist player |
| Source | The app to capture, or the VB-Cable input |
| Equalizer | 10 bands, 8 presets. **Mic** changes what others hear, **Listen** changes what you hear |
| Listen | Hear the source through MixMic, with its own volume, equalizer and output |
| Microphone | Your mic, its volume, noise suppression, virtual cable output, voice path and latency |
| Latency | Low-latency output, Bluetooth warning, VB-Cable buffer |
| Performance | CPU, GPU, memory, and the apps that matter in VR |
| Settings | Start with Windows, close to the notification area, launch with SteamVR, VRChat checklist |
| About | Language, updates, project page |

Closing or minimizing the window keeps MixMic running next to the clock. Click the icon to open it; right-click for quick toggles and **Quit**.

<p align="center">
<img src="docs/screenshots/en/source.png" width="49%" alt="Source tab">
<img src="docs/screenshots/en/equalizer.png" width="49%" alt="Equalizer tab">
<img src="docs/screenshots/en/listen.png" width="49%" alt="Listen tab">
<img src="docs/screenshots/en/microphone.png" width="49%" alt="Microphone tab">
</p>

### Lyrics, karaoke and the wrist player

<p align="center">
<img src="docs/screenshots/en/lyrics.png" width="62%" alt="Lyrics tab">
<img src="docs/screenshots/en/wrist.png" width="36%" alt="Wrist player">
</p>

- **Lyrics**: turn on *Look up lyrics online* in the Lyrics tab. MixMic sends the song's title, artist, album and length to lrclib.net, nothing else. Synced lyrics scroll with the song; songs without timing show plain text.
- **Karaoke mode**: removes what sits in the middle of the stereo mix, usually the lead voice, and keeps the bass and kick drum. It works best on studio recordings; live or mono songs keep some of the voice. Your own voice is never touched.
- **Wrist player**: choose *Left* or *Right* in the Lyrics tab, then look at that wrist in VR. Touch a button with the tip of your other controller: previous, play/pause, next, karaoke. It hides when you look away.

### Updates

Once a day, MixMic asks GitHub whether a new version exists. If so, a notification appears and the About tab shows **Install**. MixMic downloads the zip, checks its SHA-256 checksum and version, replaces itself and restarts; your settings stay. Nothing installs without your click. Turn off *Check automatically* in the About tab to stop the daily check.

### Languages

The interface follows the language of Windows; choose another one in the About tab. Translations other than English and French were made by an AI: corrections are welcome. Each language is a `lang/<code>.po` file (gettext format); see [Translating](#translating).

### VB-Cable as the source

In Windows Settings › System › Sound › Volume mixer, set the output of the app you want to **CABLE Input**, then choose **VB-Cable input** in the Source tab.
One VB-Cable cannot be the source and the mic output at the same time: MixMic tells you if you try.

### Listen through MixMic

The source app drops to 1% in the Windows volume mixer and MixMic plays it for you, equalized, on the output you choose. Moving the app's slider in the mixer still sets its level: MixMic follows it, then puts it back to 1%. The original volume comes back when you stop listening, change source or quit, and even after a crash (on the next launch).

### Lower latency

1. Avoid Bluetooth headphones: they delay everything you hear by about 200 ms.
2. Without noise suppression or cable, your voice does not go through MixMic at all.
3. With the cable: keep **Low-latency output** on and set VB-Cable's buffer to 1024 (VB-Cable control panel, as administrator, then restart).
4. Steam Link: PC on Ethernet, headset on 5 GHz Wi-Fi near the router.

## Troubleshooting

**Others can't hear the music.** Check the VRChat microphone against the Settings tab, that *Send music* is on, and that the source app is playing. The status line under *Send music* says what is missing.

**The music sounds muffled or cuts out.** Turn off Noise Suppression in VRChat.

**An app stays at 1% volume.** That is the *Listen* feature: MixMic plays the app itself, so set the level with *Listening volume*. Turn Listen off or quit MixMic to get the app's volume back; after a crash, start MixMic again and it restores the volume.

**My Steam Link mic is muted in Windows.** While you use another mic, MixMic mutes the Steam Link mic so your voice isn't sent twice. It undoes this when it quits or when SteamVR closes. If it crashed, start MixMic and choose *Steam Link mic (Quest)*.

**No lyrics for a song.** LRCLIB is a community database, and not every song is in it. Titles with extras such as *(Official Video)* are cleaned before the search. Lyrics need an app that publishes the song to Windows (the cover art shows in the Music tab).

**The singer is still audible in karaoke mode.** Karaoke mode can only remove a voice mixed in the middle. Live recordings, mono songs and voices with wide effects keep part of it.

**I don't see the wrist player.** It only shows in VR with SteamVR running, on the wrist chosen in the Lyrics tab, when the back of that wrist faces your eyes.

**An update failed.** The About tab says why. Your current version keeps working; click **Retry**, or download the zip by hand from the [releases](../../releases).

**My antivirus or SmartScreen warns about MixMic.** The executable is not code-signed. The source is all here, and you can build it yourself (see below).

**Uninstall.** In Settings, set *Start with Windows* and *Launch with SteamVR* to No, quit from the tray icon, then delete the MixMic folder and `%APPDATA%\MixMic`.

## Privacy

MixMic processes the sound of the app and the microphone you choose on your PC only: no audio ever leaves it. There is no account and no telemetry. Settings are stored in `%APPDATA%\MixMic`.

MixMic goes online in two cases only:

- **Lyrics**, off by default. When you turn them on, the title, artist, album and length of the song playing are sent to [lrclib.net](https://lrclib.net) to find its lyrics. Nothing else is sent.
- **Update check**, on by default. Once a day, and when you click Check, MixMic reads the latest release of this repository from the GitHub API; when you click Install, it downloads the zip from GitHub. Turn off *Check automatically* in the About tab to stop it.

Like any web request, these reveal your IP address to the server. Both requests identify themselves as MixMic with its version number. See the [LRCLIB](https://lrclib.net) and [GitHub](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement) privacy policies.

## How it works

MixMic captures the chosen app with the Windows per-process loopback API, mixes it with your voice, and plays the result into *Steam Streaming Microphone*, a loopback device where Steam Link already sends a Quest's voice, or into VB-Cable. VRChat only sees an ordinary microphone, so nothing touches the game. The SteamVR panel is an OpenVR dashboard overlay drawn with GDI+.

## Build from source

```
build.cmd
```

This uses the C# compiler that ships with Windows (.NET Framework 4.8), so there is nothing to install. The app lands in `out\MixMic\`.

- `build.cmd release` also creates `dist\MixMic-<version>.zip` and its SHA-256.
- `MixMic.exe --shots <folder> --lang en` exports the screenshots in this page.
- `MixMic.exe --selftest` plays short tones into the Steam Streaming Microphone: don't run it while you are in VRChat.
- The translations in `lang\` are built into the exe. Releases built by GitHub Actions can be code-signed, see [docs/SIGNING.md](docs/SIGNING.md).

Code comments are in French. Issues and pull requests are welcome in English or French.

## Translating

Each language is a [gettext](https://www.gnu.org/software/gettext/manual/html_node/PO-Files.html) file in `lang\`, editable with any text editor or with [Poedit](https://poedit.net). The `msgid` is the English text; in `lang\mixmic.pot`, the `#. fr:` line above it gives the French one for context. Keep placeholders such as `{0}` as they are.

1. To test a change without building, create a `lang` folder next to `MixMic.exe`, copy your `.po` file into it, and pick the language in the About tab. That file wins over the built-in one.
2. `powershell -ExecutionPolicy Bypass -File tools\i18n.ps1` regenerates `lang\mixmic.pot`, the list of all texts, after a code change.
3. `powershell -ExecutionPolicy Bypass -File tools\i18n.ps1 -Check` lists missing texts and broken placeholders in each language. Missing texts show in English.

A new language also needs its code in `src\Lang.cs`.

## License

MixMic is released under the [MIT License](LICENSE). The noise suppression model is FastEnhancer by AHN Sung Hwan, also MIT; see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

MixMic is not affiliated with VRChat, Valve, Meta, Spotify or VB-Audio.
