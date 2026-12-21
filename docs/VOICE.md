# Voice processing

The voice changer runs on microphone capture at 48 kHz, after optional FastEnhancer processing and before the microphone ring buffer. The music stream takes a separate path. The voice switch defaults to off. A bypassed or neutral effect does not buffer the signal. The switch and the two signed settings are saved locally.

| Profile | Pitch in semitones | Resonance |
| --- | ---: | ---: |
| Deep | −3 | −6% |
| Velvet | −1.5 | −3% |
| Clear | +1.5 | +3% |
| Airy | +3 | +6% |

## How it works

The pitch estimator uses a low-pass mono analysis stream at 6 kHz. Every 4 ms it searches for repeated waveforms with a cumulative normalized difference inspired by [de Cheveigné and Kawahara’s YIN estimator](https://pubmed.ncbi.nlm.nih.gov/12002874/). It covers approximately 71–400 Hz. The original stereo samples stay at 48 kHz.

For voiced sounds, the implementation estimates pulse locations and blends nearby waveform segments in the time domain, following the [pitch-synchronous overlap-add principle described in the Praat manual](https://www.fon.hum.uva.nl/praat/manual/overlap-add.html). Pitch changes the spacing of output pulses. Resonance changes local playback speed inside each segment. This approximates a change in vocal tract resonance. It does not measure individual formants. When periodicity is uncertain, the output fades back to the delayed original, preserving consonants and breath sounds.

This design uses about 35 KiB of preallocated sample buffers, CPU arithmetic and no additional model, GPU compute or network request. A 768-frame look-ahead adds **16 ms** to the microphone path. The total delay also includes Windows audio, device buffering and any denoiser. The delay of individual pulses varies around the center of the synthesis window.

## Practical limits and tests

The best results are expected with a single close microphone and modest shifts. Whispers, overlapping voices, strong background music and pitches outside the analysis range may pass through or fluctuate. Noise suppression can help with noisy input. This effect is not intended for anonymity.

Run tools/test-voice.ps1 on Windows to check pitch accuracy, unvoiced transients, stereo alignment, packet boundaries, mute and bypass transitions, routing controls and saved settings. The tests use generated audio and a simulated panel. A headset check with natural speech is still needed for subjective quality, end-to-end delay and compatibility with VRChat processing.
