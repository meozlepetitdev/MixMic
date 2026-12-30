MixMic - music in your VR microphone
====================================

Extract this folder somewhere permanent, then run MixMic.exe.

1. In Microphone > Input, choose your headset mic (or keep Steam Link mic for Quest with Steam Link).
2. In VRChat, choose Steam Streaming Microphone, or CABLE Output if Virtual cable output is on.
3. In Mixer > Source, choose the app to send.
4. In Player, turn Send music on.
5. In Watch > Placement, choose Left or Right. Use Free for manual placement.

Mixer > Dynamics controls Smart Ducking 2.0 and optional Smart Gain.
Smart Gain adjusts the incoming music before the music fader. The limiter
protects the final mix. Direct Steam Link uses mic peak levels for ducking.
Lyrics > Sources accepts locally supplied timed TTML and LRC files.
Local imports take priority. Disable online lookup for local files only.
Online lookup can send track metadata to LRCLIB. The playback clock comes
from Windows. Paste a Spotify track link in Sources to try AMLL on GitHub.
For line-only timing, Estimated timing animates the words approximately.
You can disable this under Lyrics > Sources without affecting real timings.

For an avatar already equipped with a compatible Auto profile, enable OSC
in VRChat and OSC connection under Watch > Placement.
Stereo calibration requires a compatible avatar with OSC markers.
After calibration, automatic tracking adjusts delay and smoothing locally.
Watch > OSC diagnostics lets you switch back to manual settings.
MixMic estimates wrist placement using SteamVR and the local OSCQuery profile.
Auto v3 draws the case and dial together. Auto v2 keeps its separate case.
Aim and hold the opposite grip to adjust the watch, then release and save.
Other players may see wake, mute, a message indicator and charging. The 10-bit
version also shares accent color and music level. Profiles are optional.
In Watch > Filters, paste a complete VRCX friend export (CSV or JSON)
for join and leave alerts, or load a CSV, JSON or TXT file.
Reimport after changing your friends list. New VRCX imports store IDs only.
Watch > Filters also controls message grouping and Smart DND.
Smart Island 3.0 groups bursts into one banner with a count and one sound.
Optional Signal VR checks new arrivals against a signed hourly list on this PC.
The headset banner lasts six seconds. Test it under Watch > Filters > Signal VR.
This page also lists recent arrivals, alerts and trusted profiles. The wrist
can open a report form on the PC. Verify the profile before submitting.
Targeted hiding is separate and off by default. Keep MixMic open when exiting
VRChat so it can apply changes for the next session. Use Hide Avatar in VRChat
for an immediate effect. Manual visibility preferences take priority.
Optional Smart DND quiets routine sounds while sending music in VRChat.
XSOverlay filters messages in Discord. MixMic cannot read server mute settings.

Choose Music, Analog, Digital or Minimal under Settings > Faces and widgets.
Each face remembers lyrics or two widgets. Tap Trackers for estimated time
remaining and local end time. MixMic learns discharge rates across sessions.
Close MixMic and remove %APPDATA%\MixMic\tracker-rates.txt to reset learning.
Tools > Alerts > Tracking loss enables a vibration after two seconds of lost
tracking. Tap the tracking warning to find the affected tracker.
Raise your wrist and look at the dial to wake it. Smart wake and sleep
uses headset direction. You can turn it off in the same settings page.
Use the other controller for playback, microphone mute, and music sending.
With the SteamVR dashboard closed, point the other controller at the watch
and press the trigger. VRChat may also receive the trigger. Direct touch is available.
Select the four dots to open Volume, Alerts, and Timer.
Volume lets you select Mic send or Spotify. Drag or tap the 5% buttons.
Play a song in Spotify on this PC to adjust its Windows mixer volume
from the Player screen or watch. No account linking is needed.
Spotify and Mic send use a logarithmic scale. Each 5-point step above zero
changes the gain by 2 dB. Zero is silent. Updates keep existing sound levels
even if the displayed percentages change.
Alerts use two pulses at 15% by default.
Timer shows the SteamVR connection duration and a separate stopwatch.
Select the battery ring to see the levels supported by your SteamVR devices.
Open the top-right watch button or Settings > Watch placement for a live preview.
Select Fit to wrist, raise your hand and look at it briefly. Face me adjusts
only the angle. To fine-tune, close the SteamVR dashboard in placement mode.
Aim the opposite controller at the dial and hold grip to move or rotate it.
Also hold the trigger and push forward to enlarge or pull back to shrink.
VRChat may receive these inputs. Release grip, then select Save on the watch.
Use the desktop sliders if the controller does not report grip.
Settings > Appearance lets you choose colors and reduce motion.
The first watch view in VRChat plays a 10-second intro. On later wakes tap
the Smart Glance capsule or face it for 0.7 seconds. Tap the Music clock to fold.
Under Settings > Faces and widgets > Display and visualizer, choose your wrist,
night mode (Auto from 10 PM to 7 AM local time), and Wave, Spectrum, Orbit or Off.
On Windows 11 the Music face can analyze the selected app with mic send off.
VB-Cable requires sending. Analysis pauses in sleep. Reduce motion skips transitions
and freezes the visualizer. AMOLED watch uses a black background
and keeps your chosen colors. Turn it off to restore the previous background.
Choose Background image there to match colors to a local picture.
Adjust dimming and card opacity, or turn off Watch background for a solid dial.
Remove deletes the saved copy and leaves the original picture intact.
Choose the Image disc in Appearance to restore colors from the picture.
With the SteamVR dashboard open, aim at the watch and hold both hands steady
briefly to refine pointing for this session. Tracking depends on the driver.
Open the update banner or watch badge to see Settings > About on the PC.
Choose Install to proceed. Dismiss the banner to hide this version's reminder.

Mic > Voice offers optional local pitch and tone controls.
Start with Velvet or Clear. Enable the switch to apply the selected profile.
Select a physical mic or route the Steam Link mic through VB-Cable.
Pitch changes add 16 ms. Tone only keeps the original pitch and adds no buffering delay. Reset restores the original voice.

FastEnhancer noise suppression runs on the mic before music is mixed in.
Voice filtering needs Windows 11 24H2 or later. Leave VRChat's own
noise suppression off when sending music.

MixMic is MIT licensed. See LICENSE.txt and THIRD-PARTY-NOTICES.txt.
Full guide: https://github.com/meozlepetitdev/MixMic
