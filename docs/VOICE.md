# Voice processing

The voice changer runs on microphone capture at 48 kHz, after optional FastEnhancer processing and before the microphone ring buffer. The music stream takes a separate path. The voice switch defaults to off. A bypassed or neutral effect does not buffer the signal. The switch and the two signed settings are saved locally.

| Profile | Pitch in semitones | Tone (−8 to +8) |
| --- | ---: | ---: |
| Deep | −3 | −6 |
| Velvet | −1.5 | −3 |
| Clear | +1.5 | +3 |
| Airy | +3 | +6 |
| Tone only | 0 | Current setting or −4 if neutral |

## How it works

The pitch estimator uses a low-pass mono analysis stream at 6 kHz. Every 4 ms it searches for repeated waveforms with a cumulative normalized difference inspired by [de Cheveigné and Kawahara’s YIN estimator](https://pubmed.ncbi.nlm.nih.gov/12002874/). It covers approximately 71–400 Hz. The original stereo samples stay at 48 kHz.

For voiced speech, a continuously moving read position follows the requested pitch ratio. When that position drifts by about half a period, the processor searches for a similar waveform one period away. A short crossfade joins those two positions. A single position is read between splices, reducing the overlap of out-of-phase copies. Cubic interpolation maintains detail at fractional sample positions. Two different voicing thresholds avoid switching repeatedly near the decision boundary. Unvoiced sounds return to the delayed input.

Tone adjusts a broad balance between lower and middle frequencies. With pitch centered, the tone filters operate directly on each microphone sample. This path preserves the pitch contour and skips pitch detection, resampling and the delay line. With pitch shifting enabled, the tone control acts mainly on voiced sounds. Pitch changes may also change vowel color.

This design uses about 35 KiB of preallocated sample buffers, CPU arithmetic and no additional model, GPU compute or network request. Pitch shifting adds a nominal **16 ms** (768 frames) to the microphone path. The exact read position varies around this point. Windows audio, device buffering and optional noise suppression add separate delays.

## Practical limits and tests

The best results are expected with a single close microphone and modest shifts. Whispers, overlapping voices, strong background music and pitches outside the analysis range may pass through or fluctuate. Noise suppression can help with noisy input. This effect is not intended for anonymity.

Run tools/test-voice.ps1 on Windows to check pitch accuracy, unvoiced transients, stereo alignment, packet boundaries, mute and bypass transitions, routing controls and saved settings. The tests use generated audio and a simulated panel. A headset check with natural speech is still needed for subjective quality, end-to-end delay and compatibility with VRChat processing.


## Listening checks

For French speech comparisons, use the public LibriVox readings of *Le Corbeau et le Renard* by [Jean Lambert](https://librivox.org/fables-de-jean-la-fontaine-livre-01-jl/) and [Ezwa](https://librivox.org/fables_la_fontaine_01/), track 02. Use 48 kHz mono input duplicated to both channels and 480-frame packets. Compare bypass, Velvet, Clear and Tone only at matched levels. Listen for vowel doubling, consonant clarity and transitions in and out of silence. Test again with FastEnhancer. The app does not download the recordings or include them in the Windows package.

If the saved VRChat noise suppression setting and the active MixMic denoiser suggest two filters, the voice page displays a hint. MixMic does not change VRChat settings. A saved preference may differ from the live session.
