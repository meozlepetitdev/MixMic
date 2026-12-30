"""Céleste. Render the watch's original instrumental cues with Python + NumPy."""
import base64
import io
import json
from pathlib import Path
import wave

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "out"
BANK = ROOT / "assets" / "chimes"
SR = 24000

# Time (ms), MIDI note, touch, sustain (ms). Reuse phrases, not audio files.
# Common openings are identical, including the transients and room response.
lost = [(0, 76, .83, 106), (116, 73, .94, 151), (122, 57, .33, 161)]
power = [(0, 62, .62, 115), (45, 69, .88, 161)]
ping = [(0, 79, .84, 168), (5, 64, .37, 168)]
message = ping + [(136, 83, .96, 188), (143, 71, .31, 202)]
tap = [(0, 74, .83, 77), (76, 81, .78, 123)]
arrival = [(0, 69, .74, 140), (97, 73, .78, 153), (104, 57, .31, 194)]

# Heading, voice, cues. The darker voicings are reserved for faults.
GROUPS = [
    ("Connexion", "felt", [
        ("lost", "Suivi perdu", lost),
        ("network", "Déconnexion", lost + [
            (338, 69, .92, 238), (346, 62, .49, 225), (357, 65, .35, 223)]),
        ("back", "Suivi rétabli", [
            (0, 73, .79, 104), (116, 76, .93, 164), (122, 57, .32, 174),
            (243, 81, .92, 225), (251, 73, .33, 219)]),
    ]),
    ("Énergie", "wood", [
        ("charge", "Mise en charge", power),
        ("full", "Charge complète", power + [
            (146, 78, .8, 177), (275, 81, .92, 258), (281, 74, .54, 236)]),
        ("unplug", "Débranchement", [(0, 62, .62, 115), (45, 69, .88, 78),
            (151, 69, .47, 80)]),
        ("low", "Batterie faible", [(0, 74, .76, 128), (45, 69, .88, 143),
            (259, 65, .83, 218), (265, 50, .47, 230)]),
    ]),
    ("Messages", "keys", [
        ("notice", "Notification", ping),
        ("discord", "Message Discord", message),
        ("call", "Appel Discord", message + [
            (324, 86, .86, 193), (332, 74, .37, 187),
            (627, 79, .72, 131), (763, 83, .82, 155),
            (935, 88, .8, 255), (942, 79, .55, 246), (951, 72, .34, 239)]),
    ]),
    ("Invitations VRChat", "pluck", [
        ("boop", "Boop", tap),
        ("invite", "Invitation ou demande", tap + [
            (223, 78, .83, 120), (323, 83, .87, 199), (328, 74, .37, 200)]),
    ]),
    ("Présence VRChat", "silk", [
        ("join", "Arrivée d’un ami", arrival),
        ("leave", "Départ d’un ami", [(0, 69, .74, 118), (97, 69, .67, 144),
            (104, 76, .38, 163)]),
        ("world", "Nouveau monde", arrival + [
            (184, 76, .84, 183), (335, 83, .64, 210),
            (489, 85, .79, 267), (493, 76, .49, 244), (509, 69, .34, 294)]),
        # Same first touch as a friend joining. Descend on the second beat
        # so the warning is recognizable before the last note rings out.
        ("signal", "Signal VR", arrival[:1] + [
            (97, 67, .67, 131), (104, 55, .24, 161),
            (252, 62, .64, 241), (260, 57, .29, 210)]),
    ]),
]

# Each voice has its own resonant modes, hammer hardness and damping.
# Modal ratios and relative levels are constant across the keyboard.
VOICES = {
    "felt":  (6, [(1, 1, 1), (2.002, .33, .71), (3.007, .13, .39), (4.013, .058, .29)]),
    "wood":  (3, [(1, 1, .84), (2, .145, .48), (3.97, .29, .23), (8.48, .07, .165)]),
    "keys":  (5, [(1, 1, 1), (2, .22, .61), (3.02, .087, .4), (5.09, .11, .26)]),
    "pluck": (3, [(1, 1, .91), (2.001, .39, .59), (3.002, .23, .42), (5.006, .087, .25)]),
    "silk":  (9, [(1, 1, 1.24), (2, .29, .82), (3.001, .12, .59), (4.01, .043, .21)]),
}


def note(voice, key, velocity, length):
    attack, modes = VOICES[voice]
    hz = 440 * 2 ** ((key - 69) / 12)
    t = np.arange(round(SR * (length / 1000 + .48))) / SR
    rng = np.random.default_rng(1801 * key + length)
    phase = 2 * np.pi * hz * t
    y = np.zeros_like(t)
    for i, (ratio, level, ring) in enumerate(modes):
        frequency = hz * ratio
        if frequency >= SR * .46:
            continue
        onset = np.sin(np.minimum(1, t * 1000 * (1 + i * .38) / attack) * np.pi / 2) ** 2
        env = onset * np.exp(-t / (.001 * length * ring))
        env *= np.exp(-np.maximum(0, t - length / 1000) / .064)
        env *= level / np.sqrt(1 + (frequency / 3450) ** 4)
        angle = ratio * phase + rng.uniform(-.6, .6)
        y += env * np.sin(angle)
        if i < 2 and voice in ("silk", "keys", "felt"):
            # Sympathetic strings. Slowly open the beat after the hammer.
            y += env * .23 * (1 - np.exp(-t / .029)) * np.sin(angle * 1.0036 + .3)
    # A quiet, damped key mechanism and the wooden soundboard.
    hammer = np.convolve(rng.normal(size=len(t)), np.hanning(12), "same")
    y += .014 * hammer * (1 - np.exp(-t / .0018)) * np.exp(-t / .014)
    for f, amp in [(221, .095), (368, .072), (1136, .03)]:
        y += amp * np.sin(2 * np.pi * f * t) * (1 - np.exp(-t / .002)) * np.exp(-t / .023)
    return y * velocity


def room_response():
    rng = np.random.default_rng(661)
    h = np.zeros(round(.36 * SR))
    for delay, gain in [(13, .062), (19, -.04), (31, .038), (47, .024)]:
        h[round(delay * SR / 1000)] = gain
    # Diffuse reflections from a short wooden room, darker at the end.
    for ms, duration, level, width in [(22, .058, .075, 8), (51, .092, .053, 17)]:
        p = round(SR * ms / 1000)
        t = np.arange(len(h) - p) / SR
        noise = np.convolve(rng.normal(size=len(t)), np.hanning(width), "same")
        tail = noise * np.exp(-t / duration) * (1 - np.exp(-t / .014))
        h[p:] += level * tail / np.linalg.norm(tail)
    h[0] = 1
    return h


ROOM = room_response()


def render(voice, score):
    x = np.zeros(2 * SR)
    for ms, key, velocity, length in score:
        y = note(voice, key, velocity, length)
        start = round(ms * SR / 1000)
        x[start:start + len(y)] += y
    n = 65536
    y = np.fft.irfft(np.fft.rfft(x, n) * np.fft.rfft(ROOM, n))
    end = np.flatnonzero(abs(y) > .0008)[-1] + round(.031 * SR)
    y = y[:end]
    y[-720:] *= np.linspace(1, 0, 720)
    return y


def encode(samples):
    buf = io.BytesIO()
    with wave.open(buf, "wb") as w:
        w.setparams((1, 2, SR, 0, "NONE", "NONE"))
        w.writeframes(samples.astype("<i2").tobytes())
    return buf.getvalue()


def series(parts):
    gap = np.zeros(round(.27 * SR), dtype="<i2")
    return encode(np.concatenate([v for part in parts for v in (part, gap)][:-1]))


def main():
    BANK.mkdir(exist_ok=True, parents=True)
    OUT.mkdir(exist_ok=True)
    groups, clips = [], {}
    for family, voice, cues in GROUPS:
        group = []
        sounds = [render(voice, score) for _, _, score in cues]
        # Single gain per family keeps the common notes sample-identical.
        peak = max(np.max(abs(x)) for x in sounds)
        loudest = max(np.sqrt(np.mean(x[i:i+2400]**2)) for x in sounds
                      for i in range(0, len(x)-2400, 480))
        gain = min(.57 / peak, .143 / loudest)
        for (key, title, _), y in zip(cues, sounds):
            pcm = np.rint(y * gain * 32767).astype("<i2")
            raw = encode(pcm)
            (BANK / (key + ".wav")).write_bytes(raw)
            clips[key] = pcm
            bars = [round(100 * max(abs(a)) / 32767) for a in np.array_split(pcm.astype(float), 48)]
            group.append([title, round(len(pcm)/SR, 2), bars, base64.b64encode(raw).decode("ascii")])
            print(key, len(pcm)/SR, int(max(abs(pcm))))
        groups.append([family, group])
    for short, long, ms in [("lost", "network", 338), ("charge", "full", 146),
                            ("notice", "discord", 136), ("discord", "call", 324),
                            ("boop", "invite", 223), ("join", "world", 184),
                            ("join", "signal", 97)]:
        n = ms * SR // 1000
        assert np.array_equal(clips[short][:n], clips[long][:n])
    (OUT / "Celeste.wav").write_bytes(series([clips[k] for k in ("lost","network","back")]))
    (OUT / "Celeste-messages.wav").write_bytes(series([clips[k] for k in ("notice","discord","call")]))
    (OUT / "MixMic-sons.wav").write_bytes(series(clips.values()))
    template = (ROOT / "tools" / "celeste.html").read_text(encoding="utf8")
    page = template.replace("/*SOUNDS*/", json.dumps(groups, ensure_ascii=False))
    for path in ["Celeste.html", "Sons.html"]:
        (OUT / path).write_text(page, encoding="utf8")


if __name__ == "__main__":
    main()
