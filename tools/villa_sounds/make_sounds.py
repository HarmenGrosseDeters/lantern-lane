#!/usr/bin/env python3
"""Makes the villa's own sounds (22050 Hz, mono, 16 bit) from nothing but numbers.

    python3 tools/villa_sounds/make_sounds.py [output folder] [name ...]

Needs numpy. The result is the same on every run. Loops are built on a circle, so
they have no seam. The melodies are old and in the public domain, the arrangements
are our own: "Stille Nacht" (Gruber, 1818), "Jingle Bells" (Pierpont, 1857) and
"In der Halle des Bergkoenigs" (Grieg, 1875).
"""
import os
import sys
import wave
import zlib

import numpy as np

SR = 22050
TAU = 2 * np.pi


# ---------------------------------------------------------------- building blocks

def times(sec):
    return np.arange(int(round(sec * SR))) / SR


def ramp(x, points):
    """Curve through (time, value) points."""
    return np.interp(x, [p[0] for p in points], [p[1] for p in points])


def shaped_noise(rng, n, shape):
    """Noise with the loudness shape(frequency). Its end fits its start."""
    spec = np.fft.rfft(rng.standard_normal(n)) * shape(np.fft.rfftfreq(n, 1 / SR))
    out = np.fft.irfft(spec, n)
    return out / (np.std(out) + 1e-12)


def band(lo, hi, order=2):
    def shape(f):
        f = np.maximum(f, 1e-3)
        return 1 / np.sqrt(1 + (lo / f) ** (2 * order)) / np.sqrt(1 + (f / hi) ** (2 * order))
    return shape


def filtered(x, shape):
    return np.fft.irfft(np.fft.rfft(x) * shape(np.fft.rfftfreq(len(x), 1 / SR)), len(x))


def slow(rng, n, cycles, low=0.0, high=1.0):
    """A slow random curve between low and high that fits together at the ends."""
    x = np.arange(n) / n
    y = sum(rng.uniform(0.4, 1) / k ** 0.5 * np.sin(TAU * (k * x + rng.uniform())) for k in range(1, cycles + 1))
    y = (y - y.min()) / (np.ptp(y) + 1e-12)
    return low + (high - low) * y


def room(rng, x, sec, wet, dark=3500.0, circle=False):
    """Adds the echo of a room. On a circle the tail runs into the start of the loop."""
    tail = int(sec * SR)
    ir = rng.standard_normal(tail) * np.exp(-6.9 * np.arange(tail) / tail)
    ir[: int(0.012 * SR)] *= np.linspace(0, 1, int(0.012 * SR))
    ir = filtered(ir, band(150, dark))
    ir /= np.sqrt(np.sum(ir ** 2))
    n = len(x) if circle else len(x) + tail
    if circle and tail > n:
        raise ValueError("echo is longer than the loop")
    y = np.fft.irfft(np.fft.rfft(x, n) * np.fft.rfft(ir, n), n)
    dry = x if circle else np.concatenate([x, np.zeros(tail)])
    return dry + wet * y


def put(buf, clip, at, gain=1.0):
    """Adds a clip to a loop; what runs over the end goes to the start."""
    np.add.at(buf, (int(round(at * SR)) + np.arange(len(clip))) % len(buf), clip * gain)


def modes(sec, parts):
    """Struck object: parts are (frequency, loudness, time to fade away)."""
    t = times(sec)
    return sum(a * np.sin(TAU * f * t) * np.exp(-t * 5 / d) for f, a, d in parts) * np.minimum(1, t / 0.0015)


def voice(rng, sec, pitch, vowel, breath=0.12, tilt=1.3, vibrato=0.012, vib_hz=5.0):
    """A sung sound: harmonics of pitch(t) through the moving vowel [(time, f1, f2)]."""
    t = times(sec)
    f0 = ramp(t, pitch) * (1 + vibrato * np.sin(TAU * vib_hz * t) * np.minimum(1, t / 0.35))
    phase = TAU * np.cumsum(f0) / SR
    f1 = ramp(t, [(p[0], p[1]) for p in vowel])
    f2 = ramp(t, [(p[0], p[2]) for p in vowel])
    out = np.zeros_like(t)
    for k in range(1, 40):
        fk = f0 * k
        if fk.min() > 6500:
            break
        env = 1 / (1 + ((fk - f1) / 90) ** 2) + 0.55 / (1 + ((fk - f2) / 130) ** 2) + 0.12 / (1 + ((fk - 2700) / 260) ** 2) + 0.012
        out += np.where(fk < 9000, env, 0) * np.sin(k * phase) / k ** (tilt - 1)
    out /= np.max(np.abs(out)) + 1e-12
    air = shaped_noise(rng, len(t), band(f1.mean() * 0.8, f2.mean() * 1.6))
    return out + breath * air


def envelope(sec, points):
    return ramp(times(sec), points)


def finish(x, peak_db, fade=0.004):
    x = x - np.mean(x)
    n = int(fade * SR)
    if n:
        x[:n] *= np.linspace(0, 1, n)
        x[-n * 4:] *= np.linspace(1, 0, n * 4)
    return x / np.max(np.abs(x)) * 10 ** (peak_db / 20)


def loop(x, rms_db, peak_db=-3.0):
    x = x - np.mean(x)
    x = x / np.std(x) * 10 ** (rms_db / 20)
    top = 10 ** (peak_db / 20)
    return top * np.tanh(x / top)


# ---------------------------------------------------------------- ghosts

def ghost_sigh(rng, k):
    sec = [1.7, 1.9, 1.5][k]
    hi = [330, 300, 370][k]
    pitch = [(0, hi * 0.86), (sec * 0.25, hi), (sec * 0.6, hi * 0.88), (sec, hi * 0.66)]
    if k == 2:  # asks a question
        pitch = [(0, hi * 0.80), (sec * 0.4, hi * 0.84), (sec * 0.75, hi * 1.12), (sec, hi * 1.06)]
    v = voice(rng, sec, pitch, [(0, 330, 760), (sec * 0.4, 420, 900), (sec, 300, 700)], breath=0.16, vibrato=0.022, vib_hz=5.4)
    v *= envelope(sec, [(0, 0), (sec * 0.22, 1), (sec * 0.6, 0.8), (sec, 0)])
    return finish(room(rng, v, 0.9, 0.55, 2600), -4)


def ghost_fright(rng):
    sec = 0.75
    v = voice(rng, sec, [(0, 420), (0.10, 560), (0.42, 1050), (0.6, 980), (sec, 760)], [(0, 380, 1300), (0.3, 420, 2100), (sec, 360, 1700)],
              breath=0.08, vibrato=0.035, vib_hz=11)
    v *= envelope(sec, [(0, 0), (0.03, 1), (0.5, 0.9), (sec, 0)])
    return finish(room(rng, v, 0.6, 0.4), -4)


def ghost_hunt_over(rng):
    sec = 2.2
    v = voice(rng, sec, [(0, 430), (0.3, 470), (1.2, 300), (sec, 190)], [(0, 560, 980), (0.8, 470, 860), (sec, 300, 680)], breath=0.14, vibrato=0.025, vib_hz=4.6)
    v *= envelope(sec, [(0, 0), (0.18, 1), (1.3, 0.75), (sec, 0)])
    return finish(room(rng, v, 1.0, 0.55, 2600), -4)


def ghost_breath(rng):
    n = int(3.2 * SR)
    x = np.arange(n) / n
    inn = np.clip(np.sin(TAU * x), 0, 1) ** 1.3
    out = np.clip(-np.sin(TAU * x), 0, 1) ** 0.9
    air = shaped_noise(rng, n, band(700, 1900)) * inn * 0.55 + shaped_noise(rng, n, band(320, 1000)) * out
    f = np.round(210 * 3.2) / 3.2
    hum = sum(np.sin(TAU * f * k * x * 3.2 + 0.6 * np.sin(TAU * 13 * x)) / k ** 2 for k in (1, 2, 3)) * out
    return loop(room(rng, air + 0.75 * hum, 0.7, 0.3, 2200, circle=True), -17)


# The ghosts' many moods. Each has several takes; k is the number of the take, the rest comes from the seed.

def haunt(rng, v, sec=0.8, wet=0.45, dark=3000, peak=-4):
    """Doubles the voice with a wandering echo (two throats at once), then puts it into an old house."""
    n = np.arange(len(v))
    lag = (0.013 + 0.004 * np.sin(TAU * (rng.uniform(0.5, 1.1) * n / SR + rng.uniform()))) * SR
    return finish(room(rng, 0.72 * v + 0.5 * np.interp(n - lag, n, v, left=0), sec, wet, dark), peak)


def syllables(rng, parts, vowel, breath=0.14, vibrato=0.01, gap=0.02):
    """Short sung syllables: parts are (length, start pitch, end pitch, loudness)."""
    out = []
    for sec, a, b, loud in parts:
        f1, f2 = (q * rng.uniform(0.94, 1.06) for q in vowel)
        v = voice(rng, sec, [(0, a * 0.92), (sec * 0.25, a), (sec, b)], [(0, f1 * 0.9, f2), (sec, f1, f2 * 0.96)], breath=breath, vibrato=vibrato, vib_hz=6)
        out += [v * loud * envelope(sec, [(0, 0), (sec * 0.18, 1), (sec * 0.55, 0.75), (sec, 0)]), np.zeros(int(gap * SR))]
    return np.concatenate(out)


def ghost_giggle(rng, k):
    n = [3, 4, 5, 6, 4, 7][k]
    base, slope = [(560, 0.95), (640, 0.93), (520, 1.05), (690, 0.95), (430, 0.94), (600, 1.03)][k]
    vowel = [(320, 2250), (300, 2400), (480, 1750), (310, 2300), (480, 900), (340, 2100)][k]
    parts = []
    for i in range(n):
        f = base * slope ** i * rng.uniform(0.97, 1.03)
        parts.append((rng.uniform(0.10, 0.13) * (1.25 if i == n - 1 else 1), f * 1.10, f * 0.90, 1 - 0.09 * i))
    return haunt(rng, syllables(rng, parts, vowel, breath=0.26, gap=rng.uniform(0.02, 0.05)), 0.6, 0.38, 3800)


def ghost_hum(rng, k):  # hums a little tune with a closed mouth
    tune = [(0, 3, 5, 3), (7, 5, 3, 0), (0, 3, 7, 5, 3), (5, 3, 5, 0), (3, 7, 10, 7)][k]
    base, step = [300, 280, 320, 340, 260][k], [0.42, 0.5, 0.34, 0.46, 0.4][k]
    sec = step * len(tune) + 0.5
    pitch = []
    for i, q in enumerate(tune):
        f = base * 2 ** (q / 12)
        pitch += [(i * step + 0.07, f), ((i + 1) * step - 0.05, f * 0.995)]
    v = voice(rng, sec, pitch, [(0, 270, 780), (sec, 290, 700)], breath=0.05, tilt=2.0, vibrato=0.014, vib_hz=5.2)
    loud = np.minimum(1, 0.55 + 0.45 * np.abs(np.sin(np.pi * times(sec) / step)) ** 0.5)
    return haunt(rng, v * loud * envelope(sec, [(0, 0), (0.12, 1), (sec - 0.6, 0.9), (sec, 0)]), 0.9, 0.5, 2600)


def ghost_curious(rng, k):  # "hm?", "oh?"
    a, b, sec = [(300, 470, 0.42), (350, 600, 0.36), (260, 430, 0.55), (390, 560, 0.5)][k]
    vowel = [[(0, 280, 900), (sec, 300, 1000)], [(0, 500, 950), (sec, 420, 1200)], [(0, 290, 800), (sec, 300, 900)], [(0, 600, 1300), (sec, 380, 1900)]][k]
    v = voice(rng, sec, [(0, a), (sec * 0.45, a * 0.96), (sec, b)], vowel, breath=0.14, vibrato=0.006)
    return haunt(rng, v * envelope(sec, [(0, 0), (0.05, 0.9), (sec * 0.8, 1), (sec, 0)]), 0.6, 0.38)


def ghost_startled(rng, k):  # a gasp and a tiny "ih!"
    gasp = shaped_noise(rng, int(0.16 * SR), band(1100, 3600)) * np.linspace(0, 1, int(0.16 * SR)) ** 2 * 0.22
    f, sec = [(620, 0.20), (740, 0.16), (540, 0.28), (680, 0.24)][k]
    v = voice(rng, sec, [(0, f * 0.8), (sec * 0.35, f * 1.25), (sec, f)], [(0, 330, 2100), (sec, 340, 2300)], breath=0.12, vibrato=0.03, vib_hz=14)
    return haunt(rng, np.concatenate([gasp, v * envelope(sec, [(0, 0), (0.015, 1), (sec * 0.6, 0.8), (sec, 0)])]), 0.5, 0.36, 3800)


def ghost_whisper(rng, k):  # no voice, only air: "psst", "huuu", "kommt her"
    parts = [[(0.05, 1800, 0.7), (0.34, 5200, 1.0)], [(0.75, 620, 1.0)], [(0.13, 900, 1), (0.05, 0, 0), (0.12, 1500, 0.8), (0.05, 0, 0), (0.30, 1900, 0.9)],
             [(0.30, 760, 0.9), (0.07, 0, 0), (0.42, 1250, 1.0)]][k]
    out = []
    for sec, f, loud in parts:
        n = int(sec * SR)
        out.append(np.zeros(n) if f == 0 else shaped_noise(rng, n, band(f * 0.75, f * 1.35)) * loud * np.sin(np.pi * np.arange(n) / n) ** 0.7)
    return haunt(rng, np.concatenate(out), 0.8, 0.5, 4500, -6)


def ghost_tease(rng, k):  # the "nae nae nae nae nae" that every child knows
    tune = [(7, 4, 9, 7, 4), (7, 7, 4, 9, 7, 4), (4, 4, 0), (7, 4, 7, 4)][k]
    base = [330, 360, 420, 390][k]
    parts = [(0.19 if i < len(tune) - 1 else 0.34, base * 2 ** (q / 12), base * 2 ** (q / 12) * 0.98, 1) for i, q in enumerate(tune)]
    return haunt(rng, syllables(rng, parts, (640, 1750), breath=0.08, vibrato=0.012, gap=0.03), 0.6, 0.4, 3600)


def ghost_yawn(rng, k):
    sec, f = [(1.7, 300), (2.1, 260), (1.4, 340)][k]
    v = voice(rng, sec, [(0, f), (sec * 0.35, f * 1.45), (sec, f * 0.62)], [(0, 320, 900), (sec * 0.4, 720, 1150), (sec, 330, 760)], breath=0.26, vibrato=0.014)
    return haunt(rng, v * envelope(sec, [(0, 0), (sec * 0.3, 0.9), (sec * 0.7, 0.8), (sec, 0)]), 0.9, 0.5)


def ghost_sneeze(rng, k):
    f = [430, 500, 380][k]
    ha = [syllables(rng, [(0.20 + 0.05 * i, f * (1 + 0.12 * i), f * (1.15 + 0.12 * i), 0.4 + 0.15 * i)], (640, 1300), breath=0.5, gap=0.10) for i in range([2, 3, 1][k])]
    n = int(0.16 * SR)
    burst = shaped_noise(rng, n, band(2300, 6000)) * np.exp(-np.arange(n) / SR * 22) * 0.5
    tschi = syllables(rng, [(0.26, f * 1.7, f * 1.1, 1.0)], (310, 2300), breath=0.3)
    tschi[:n] += burst[: len(tschi)]
    return haunt(rng, np.concatenate(ha + [tschi]), 0.7, 0.42, 4200)


def ghost_knock(rng, k):  # knuckles on old wood
    beats = [(0, 0.22, 0.44), (0, 0.30, 0.45), (0, 0.2, 0.32, 0.44, 0.75, 0.97), (0, 0.5)][k]
    out = np.zeros(int((beats[-1] + 0.5) * SR))
    f = [190, 160, 230, 130][k]
    for i, b in enumerate(beats):
        g = f * rng.uniform(0.97, 1.03)
        put(out, modes(0.3, [(g, 1, 0.16), (g * 2.3, 0.5, 0.09), (g * 4.1, 0.3, 0.05), (g * 7.3, 0.2, 0.03)]), b, rng.uniform(0.8, 1))
    return finish(room(rng, out, 0.7, 0.4, 2600), -4)


def ghost_grumble(rng, k):  # cross, but like a cross cat
    sec, f = [(0.8, 170), (1.0, 150), (0.7, 200), (1.2, 165)][k]
    v = voice(rng, sec, [(0, f), (sec * 0.3, f * 1.25), (sec, f * 0.8)], [(0, 380, 850), (sec * 0.5, 520, 980), (sec, 360, 760)], breath=0.2, vibrato=0.03, vib_hz=9)
    rough = 0.62 + 0.38 * np.sin(TAU * rng.uniform(24, 34) * times(sec))
    return haunt(rng, v * rough * envelope(sec, [(0, 0), (0.08, 1), (sec * 0.7, 0.85), (sec, 0)]), 0.6, 0.35, 2400)


def ghost_struggle(rng, k):  # pulls on the rope of light: "nnngh"
    sec, f = [(0.7, 420), (0.9, 380), (0.55, 520), (0.8, 460)][k]
    v = voice(rng, sec, [(0, f * 0.85), (sec * 0.6, f * 1.2), (sec, f * 1.05)], [(0, 300, 1200), (sec, 360, 1500)], breath=0.12, vibrato=0.045, vib_hz=rng.uniform(10, 15))
    return haunt(rng, v * envelope(sec, [(0, 0), (0.06, 0.8), (sec * 0.7, 1), (sec, 0)]), 0.4, 0.3, 3400)


def ghost_fright_more(rng, k):
    sec, f = [(0.62, 520), (0.9, 470), (0.7, 640)][k]
    v = voice(rng, sec, [(0, f), (0.12, f * 1.3), (sec * 0.6, f * [2.0, 1.6, 1.35][k]), (sec, f * 1.3)], [(0, 520, 1500), (sec * 0.4, 420, 2100), (sec, 360, 1800)],
              breath=0.08, vibrato=0.04, vib_hz=[12, 9, 15][k])
    return haunt(rng, v * envelope(sec, [(0, 0), (0.03, 1), (sec * 0.7, 0.85), (sec, 0)]), 0.6, 0.4, 3800)


def ghost_aww(rng, k):  # what a pity
    sec, f = [(0.9, 440), (1.2, 390), (0.75, 480)][k]
    v = voice(rng, sec, [(0, f), (sec * 0.2, f * 1.08), (sec, f * 0.55)], [(0, 640, 1080), (sec, 420, 800)], breath=0.13, vibrato=0.018)
    return haunt(rng, v * envelope(sec, [(0, 0), (0.08, 1), (sec * 0.6, 0.8), (sec, 0)]), 0.7, 0.42)


def ghost_boo(rng, k):
    sec, f = [(0.6, 330), (0.8, 290), (0.5, 380)][k]
    v = voice(rng, sec, [(0, f * 0.7), (0.08, f * 1.15), (sec, f * 0.8)], [(0, 260, 600), (0.1, 330, 760), (sec, 310, 700)], breath=0.1, vibrato=0.02)
    return haunt(rng, v * envelope(sec, [(0, 0), (0.02, 1), (sec * 0.6, 0.85), (sec, 0)]), 0.7, 0.42)


def ghost_tiptoe(rng, k):  # bare feet on tiptoe, close by
    out = np.zeros(int(0.5 * SR))
    for i in range(2):
        n = int(0.09 * SR)
        pat = shaped_noise(rng, n, band(180, 900 + 150 * k)) * np.exp(-np.arange(n) / SR * 55)
        put(out, pat, i * rng.uniform(0.17, 0.22), 1 - 0.25 * i)
    return finish(room(rng, out, 0.3, 0.2, 2500), -7)


# The witch of the sixth night.

def witch_cackle(rng, k):  # an old throat, but friendly: "hihihihi-hiii"
    n = [4, 5, 6, 3][k]
    base, slope = [(400, 1.05), (460, 0.95), (370, 1.07), (430, 1.10)][k]
    parts = [(rng.uniform(0.09, 0.12), base * slope ** i * 1.15, base * slope ** i * 0.88, 0.7 + 0.06 * i) for i in range(n)]
    end = base * slope ** n
    parts.append((0.42, end * 1.2, end * 0.72, 1.0))
    v = syllables(rng, parts, (430, 1950), breath=0.22, vibrato=0.035, gap=0.03)
    creak = 0.68 + 0.32 * np.sin(TAU * rng.uniform(38, 50) * np.arange(len(v)) / SR)  # the crackle of an old voice
    return haunt(rng, v * creak, 0.7, 0.4, 3400)


def witch_sweep(rng, k):  # straw over floorboards: schrupp, schrupp, schrupp
    gaps = [(0, 0.55, 1.10), (0, 0.42, 0.84, 1.45), (0, 0.70)][k]
    out = np.zeros(int((gaps[-1] + 0.6) * SR))
    for i, at in enumerate(gaps):
        n = int(rng.uniform(0.30, 0.38) * SR)
        x = np.arange(n) / n
        straw = shaped_noise(rng, n, band(1500, 5200)) * (0.7 + 0.3 * np.sign(np.sin(TAU * rng.uniform(55, 75) * x * n / SR)))
        put(out, (straw + 0.5 * shaped_noise(rng, n, band(300, 900))) * np.sin(np.pi * x ** 0.7) ** 1.4, at, rng.uniform(0.8, 1) * (1 if i % 2 == 0 else 0.75))
    return finish(room(rng, out, 0.5, 0.3, 4200), -5)


def witch_swish(rng, k):  # up and away on the broom, with a small "hii!"
    sec = [0.9, 1.1, 0.75][k]
    n = int(sec * SR)
    x = np.arange(n) / n
    low, high = shaped_noise(rng, n, band(300, 1000)), shaped_noise(rng, n, band(1400, 4600))
    wind = (low * (1 - x) + high * x) * np.sin(np.pi * x ** 0.6) ** 1.6
    f = [520, 470, 580][k]
    v = voice(rng, 0.34, [(0, f), (0.12, f * 1.5), (0.34, f * 1.25)], [(0, 320, 2000), (0.34, 350, 2300)], breath=0.2, vibrato=0.04, vib_hz=13)
    out = wind.copy()
    put(out, v * envelope(0.34, [(0, 0), (0.03, 1), (0.34, 0)]), 0.16, 0.42 * np.max(np.abs(wind)))
    return finish(room(rng, out, 0.7, 0.4, 4200), -4)


def witch_doll(rng, k):  # the light finds her: stuffed cloth plops down, three notes of an old musical box
    out = np.zeros(int(2.0 * SR))
    n = int(0.12 * SR)
    put(out, shaped_noise(rng, n, band(90, 480)) * np.exp(-np.arange(n) / SR * 42), 0.0, 1.0)
    for i, m in enumerate([(76, 72, 67), (79, 74, 71)][k]):
        f = 440 * 2 ** ((m - 69) / 12)
        put(out, modes(0.9, [(f, 1, 0.8), (f * 2.01, 0.35, 0.5), (f * 5.4, 0.18, 0.12)]), 0.24 + i * 0.23, 0.5 - 0.08 * i)
    return finish(room(rng, out, 0.9, 0.4, 4500), -6)


# What he touches in his hiding place.

def touch_pans(rng, k):
    out = np.zeros(int(0.9 * SR))
    for b in np.sort(rng.uniform(0, 0.4, 3 + k)):
        f = rng.uniform(520, 1150)
        put(out, modes(0.45, [(f, 1, 0.42), (f * 2.76, 0.5, 0.25), (f * 5.4, 0.25, 0.12)]), b, rng.uniform(0.4, 1))
    return finish(room(rng, out, 0.5, 0.25, 4500), -6)


def touch_glass(rng, k):
    out = np.zeros(int(0.8 * SR))
    for b in np.sort(rng.uniform(0, 0.35, 4 + k)):
        f = rng.uniform(1900, 3600)
        put(out, modes(0.4, [(f, 1, 0.3), (f * 1.52, 0.4, 0.18), (f * 2.4, 0.2, 0.1)]), b, rng.uniform(0.4, 1))
    return finish(room(rng, out, 0.5, 0.22, 6000), -8)


def touch_book(rng, k):
    n = int(0.28 * SR)
    pages = shaped_noise(rng, n, band(1500, 5200)) * (0.4 + 0.6 * slow(rng, n, 9)) * np.sin(np.pi * np.arange(n) / n) * 0.16
    thud = modes(0.3, [(95 + 20 * k, 1, 0.16), (210, 0.5, 0.1), (430, 0.25, 0.05)])
    return finish(room(rng, np.concatenate([pages, thud] if k == 0 else [thud, pages]), 0.5, 0.25, 3000), -6)


def touch_chain(rng, k):
    out = np.zeros(int(0.9 * SR))
    for b in np.sort(rng.uniform(0, 0.55, 11)):
        f = rng.uniform(1300, 2900)
        put(out, modes(0.14, [(f, 1, 0.09), (f * 1.83, 0.6, 0.06), (f * 2.9, 0.4, 0.04)]), b, rng.uniform(0.3, 1))
    return finish(room(rng, out, 0.6, 0.3, 5000), -7)


def rustle(rng, sec, lo, hi, grain):
    n = int(sec * SR)
    return shaped_noise(rng, n, band(lo, hi)) * slow(rng, n, grain, 0.05, 1) ** 2 * np.sin(np.pi * np.arange(n) / n)


def touch_leaves(rng, k):
    return finish(room(rng, rustle(rng, 0.8 + 0.2 * k, 1900, 6500, 26), 0.4, 0.2, 5500), -8)


def touch_cloth(rng, k):
    return finish(room(rng, rustle(rng, 0.7 + 0.25 * k, 350, 1900, 7), 0.4, 0.2, 2600), -7)


def touch_steam(rng, k):
    n = int((0.7 + 0.3 * k) * SR)
    return finish(room(rng, shaped_noise(rng, n, band(2600, 7500)) * np.minimum(1, np.arange(n) / 900) * np.exp(-np.arange(n) / n * 4), 0.5, 0.3, 6000), -9)


def touch_gears(rng, k):
    out = np.zeros(int(0.9 * SR))
    for i in range(5 + 2 * k):
        put(out, modes(0.1, [(820, 1, 0.05), (1730, 0.7, 0.035), (3100, 0.4, 0.02)]), i * (0.11 - 0.02 * k), 1 if i % 2 == 0 else 0.6)
    return finish(room(rng, out, 0.6, 0.3, 4000), -7)


def touch_wood(rng, k):  # a lid, a wardrobe door, a chair
    n = int((0.45 + 0.2 * k) * SR)
    f = 95 + 60 * slow(rng, n, 4)
    slips = np.maximum(0, np.sin(np.cumsum(TAU * f / SR))) ** 14
    creak = filtered(slips * (0.5 + rng.standard_normal(n) * 0.2), band(380, 1500)) * np.sin(np.pi * np.arange(n) / n)
    knock = modes(0.25, [(170, 1, 0.12), (390, 0.5, 0.07), (800, 0.25, 0.04)]) * np.max(np.abs(creak)) * 1.6
    return finish(room(rng, np.concatenate([creak, knock]), 0.5, 0.28, 2800), -6)


def touch_metal(rng, k):
    f = [240, 310][k]
    return finish(room(rng, modes(0.9, [(f, 1, 0.7), (f * 2.4, 0.6, 0.45), (f * 4.6, 0.35, 0.25), (f * 7.1, 0.2, 0.12)]), 0.6, 0.3, 4000), -6)


# ---------------------------------------------------------------- things in the house

def lamp_out_puff(rng):
    t = times(0.5)
    p = shaped_noise(rng, len(t), band(180, 1500)) * np.exp(-t * 9) * np.minimum(1, t / 0.02)
    p += 0.35 * shaped_noise(rng, len(t), band(1800, 5000)) * np.exp(-t * 22) * np.minimum(1, t / 0.01)
    return finish(p, -5)


def lamp_lit(rng):
    t = times(0.95)
    strike = shaped_noise(rng, len(t), band(2200, 8000)) * ramp(t, [(0, 0), (0.02, 0.9), (0.10, 0.6), (0.16, 0.1), (0.3, 0)])
    glow = shaped_noise(rng, len(t), band(120, 700)) * ramp(t, [(0, 0), (0.13, 0), (0.22, 1.2), (0.45, 0.45), (0.95, 0)])
    out = strike + glow
    bell = modes(0.7, [(1318.5, 0.5, 0.5), (1975.5, 0.35, 0.4), (2637, 0.15, 0.3)])
    out[int(0.24 * SR): int(0.24 * SR) + len(bell)] += bell[: len(out) - int(0.24 * SR)] * 1.1
    return finish(out, -5)


def flame_lost(rng):
    t = times(1.1)
    thud = np.sin(TAU * np.cumsum(ramp(t, [(0, 130), (0.15, 62), (1.1, 50)])) / SR) * np.exp(-t * 7)
    hiss = shaped_noise(rng, len(t), band(1500, 6000)) * ramp(t, [(0, 0), (0.05, 0.35), (0.3, 0.16), (1.1, 0)])
    low = modes(1.1, [(233, 0.5, 0.9), (185, 0.5, 1.1)])
    return finish(thud * 1.4 + hiss * 0.5 + low * 0.6, -3)


def bookcase_scrape(rng):
    sec = 1.5
    t = times(sec)
    speed = ramp(t, [(0, 0), (0.12, 1), (1.2, 0.8), (1.42, 0)])
    grains = np.zeros(len(t))
    at = 0.03
    while at < 1.4:
        g = modes(0.09, [(rng.uniform(110, 210), 1, 0.07), (rng.uniform(300, 700), 0.5, 0.04)])
        i = int(at * SR)
        grains[i: i + len(g)] += g[: len(grains) - i] * rng.uniform(0.3, 1)
        at += rng.uniform(0.012, 0.03)
    rub = shaped_noise(rng, len(t), band(140, 900)) * (0.6 + 0.4 * slow(rng, len(t), 30))
    out = (grains * 0.7 + rub * 0.5) * speed
    knock = modes(0.3, [(92, 1.6, 0.22), (171, 0.8, 0.15), (388, 0.3, 0.08)])
    i = int(1.18 * SR)
    out[i: i + len(knock)] += knock[: len(out) - i] * 1.5
    return finish(room(rng, out, 0.5, 0.3, 2000), -3)


def partner_hop(rng):
    t = times(0.24)
    f = ramp(t, [(0, 300), (0.09, 640), (0.24, 820)])
    return finish(np.sin(TAU * np.cumsum(f) / SR) * np.exp(-t * 13) + 0.12 * shaped_noise(rng, len(t), band(600, 2500)) * np.exp(-t * 40), -6)


def page_turn(rng):
    t = times(0.42)
    crackle = slow(rng, len(t), 60, 0.2, 1)
    return finish(shaped_noise(rng, len(t), band(900, 6000)) * crackle * ramp(t, [(0, 0), (0.06, 0.5), (0.2, 1), (0.27, 0.35), (0.42, 0)]), -8)


def note_bell(freq, sec=1.6):
    """Music box tooth."""
    return modes(sec, [(freq, 1, sec), (freq * 2.0, 0.25, sec * 0.6), (freq * 3.01, 0.12, sec * 0.35), (freq * 5.4, 0.10, 0.12)])


def star_chime(rng):
    out = np.zeros(int(1.6 * SR))
    for i, m in enumerate([76, 80, 83, 88]):
        c = note_bell(hz(m), 1.1)
        at = int(i * 0.075 * SR)
        out[at: at + len(c)] += c
    return finish(room(rng, out, 0.8, 0.35, 6000), -6)


def catch_fanfare(rng):
    out = np.zeros(int(2.9 * SR))
    for beat, ms, length in [(0, [67, 72], 0.5), (1, [72, 76], 0.5), (2, [76, 79], 0.5), (3, [79, 84], 1.6), (5, [76, 81], 0.6), (6, [79, 84, 88, 91], 2.0)]:
        for m in ms:
            c = note_bell(hz(m), length) + 0.5 * pluck(rng, hz(m - 12), length)
            at = int(beat * 0.145 * SR)
            out[at: at + len(c)] += c[: len(out) - at]
    return finish(room(rng, out, 1.0, 0.35, 6000), -4)


# ---------------------------------------------------------------- animals

def firework(rng, k):  # far away over the town: a soft thump, then crackling
    n = int(2.4 * SR)
    t = times(2.4)
    out = np.zeros(n)
    f = (74, 62, 86, 68)[k]
    out += np.sin(2 * np.pi * (f * t + 26 * (1 - np.exp(-t * 14)) / 14)) * np.exp(-t * 9) * np.minimum(1, t / 0.004)
    out += 0.55 * shaped_noise(rng, n, band(90, 900)) * np.exp(-t * 11)
    for _ in range((30, 46, 16, 60)[k]):
        at = 0.25 + 1.3 * rng.beta(1.4, 2.4)
        m = int(0.02 * SR)
        put(out, shaped_noise(rng, m, band(900, 4200)) * np.exp(-np.arange(m) / (0.0035 * SR)), at, rng.uniform(0.08, 0.26) * (1.7 - at))
    return finish(room(rng, out, 1.6, 0.55, 1800), -5)


def critter_cat(rng):
    sec = 0.85
    v = voice(rng, sec, [(0, 480), (0.18, 640), (0.45, 610), (sec, 400)], [(0, 380, 2100), (0.2, 850, 1700), (0.5, 820, 1350), (sec, 420, 950)],
              breath=0.03, tilt=1.15, vibrato=0.008, vib_hz=7)
    v *= envelope(sec, [(0, 0), (0.08, 0.6), (0.25, 1), (0.6, 0.7), (sec, 0)])
    return finish(room(rng, v, 0.4, 0.2), -6)


def critter_mouse(rng):
    out = np.zeros(int(0.62 * SR))
    for at, f, d in [(0.0, 3300, 0.07), (0.12, 3700, 0.06), (0.21, 3450, 0.09), (0.42, 3900, 0.06)]:
        t = times(d)
        c = np.sin(TAU * np.cumsum(f * (1 + 0.16 * np.sin(np.pi * t / d))) / SR) * np.sin(np.pi * t / d) ** 0.7
        i = int(at * SR)
        out[i: i + len(c)] += c * rng.uniform(0.7, 1)
    return finish(out, -10)


def critter_owl(rng):
    out = np.zeros(int(2.0 * SR))
    for at, d, f in [(0.0, 0.42, 352), (0.68, 0.16, 335), (0.92, 0.75, 347)]:
        t = times(d)
        f0 = f * ramp(t, [(0, 0.94), (d * 0.3, 1), (d, 0.93)]) * (1 + (0.014 * np.sin(TAU * 13 * t) if d > 0.5 else 0))
        ph = TAU * np.cumsum(f0) / SR
        c = (np.sin(ph) + 0.16 * np.sin(2 * ph) + 0.05 * np.sin(3 * ph) + 0.05 * shaped_noise(rng, len(t), band(300, 900))) * np.sin(np.pi * np.minimum(1, t / d)) ** 0.6
        i = int(at * SR)
        out[i: i + len(c)] += c
    return finish(room(rng, out, 1.2, 0.45, 1800), -6)


# ---------------------------------------------------------------- rooms (loops)

def wind(rng, n, lo, hi, gusts, whistle=0.0):
    soft = shaped_noise(rng, n, band(lo, lo * 3)) * slow(rng, n, gusts, 0.35, 1)
    high = shaped_noise(rng, n, band(hi * 0.6, hi * 1.3)) * slow(rng, n, gusts + 1, 0, 1) ** 2
    out = soft + 0.45 * high
    for f in (hi * 0.93, hi * 1.21):  # draught that sings in a gap
        if whistle:
            out += whistle * shaped_noise(rng, n, band(f * 0.985, f * 1.015, 5)) * slow(rng, n, gusts, 0, 1) ** 3
    return out


def tick(pitch, wood=1.0):
    return modes(0.16, [(pitch, 1, 0.05), (pitch * 2.37, 0.6, 0.03), (pitch * 5.1, 0.35, 0.012), (165, wood, 0.12)])


def amb_room1_clock(rng):
    n = 16 * SR
    hits = np.zeros(n)
    for i in range(16):
        put(hits, tick(900 if i % 2 == 0 else 740), i + (0.0 if i % 2 == 0 else 0.015), rng.uniform(0.85, 1))
    hits = room(rng, hits, 1.1, 0.35, 2600, circle=True)
    air = shaped_noise(rng, n, band(60, 260)) * slow(rng, n, 3, 0.6, 1)
    return loop(hits / np.max(np.abs(hits)) + 0.035 * air + 0.012 * wind(rng, n, 250, 700, 3), -28, -5)


def amb_room2_wind(rng):
    n = 20 * SR
    return loop(wind(rng, n, 130, 620, 4, 0.25), -23)


def drip(rng, f):
    t = times(0.12)
    return np.sin(TAU * np.cumsum(f * (1 + 1.1 * t / 0.12)) / SR) * np.exp(-t * 45) * np.minimum(1, t / 0.002)


def amb_room3_rain(rng):  # winter garden: melting snow drips from the glass roof
    n = 18 * SR
    wet = np.zeros(n)
    for _ in range(42):
        put(wet, drip(rng, rng.choice([620, 760, 900, 1180, 1500]) * rng.uniform(0.95, 1.05)), rng.uniform(0, 18), rng.uniform(0.15, 1) ** 1.5)
    for i in range(12):  # one steady drop into a bucket
        put(wet, drip(rng, 520), i * 1.5 + 0.2, 0.8)
    wet = room(rng, wet, 1.4, 0.6, 5000, circle=True)
    ticks = shaped_noise(rng, n, band(2500, 7000)) * (rng.random(n) < 0.0009) * 6
    return loop(wet / np.max(np.abs(wet)) + 0.10 * filtered(ticks, band(1200, 6000)) + 0.05 * wind(rng, n, 170, 800, 3, 0.2), -26)


def amb_hearth(rng):
    n = 18 * SR
    roar = shaped_noise(rng, n, band(70, 420)) * slow(rng, n, 24, 0.55, 1)
    snaps = np.zeros(n)
    at = 0.0
    while at < 18:
        d = rng.uniform(0.004, 0.02)
        t = times(d * 3)
        c = shaped_noise(rng, len(t), band(rng.uniform(700, 2000), rng.uniform(3000, 8000))) * np.exp(-t / d * 2.4)
        put(snaps, c, at, rng.uniform(0.05, 1) ** 2.6)
        at += rng.exponential(0.075) if rng.random() < 0.75 else rng.exponential(0.4)
    return loop(0.09 * roar + 0.5 * room(rng, snaps, 0.35, 0.25, 3000, circle=True), -24)


def amb_boiler(rng):
    n = 18 * SR
    x = np.arange(n) / SR
    hum = sum(a * np.sin(TAU * np.round(f * 18) / 18 * x) for f, a in [(49, 1), (98, 0.6), (147, 0.25), (196.5, 0.12)]) * slow(rng, n, 5, 0.7, 1)
    steam = shaped_noise(rng, n, band(1800, 6500))
    puffs = np.zeros(n)
    for at in (1.0, 5.2, 9.6, 14.1):
        put(puffs, ramp(times(1.6), [(0, 0), (0.15, 1), (0.6, 0.4), (1.6, 0)]), at, rng.uniform(0.6, 1))
    pings = np.zeros(n)
    for at in (3.1, 3.5, 7.9, 12.2, 12.75, 16.6):
        f = rng.uniform(420, 700)
        put(pings, modes(0.9, [(f, 1, 0.5), (f * 2.76, 0.5, 0.3), (f * 5.4, 0.2, 0.12)]), at, rng.uniform(0.3, 1))
    pings = room(rng, pings, 1.6, 0.8, 2400, circle=True)
    fire = shaped_noise(rng, n, band(80, 500)) * slow(rng, n, 30, 0.5, 1)
    return loop(0.32 * hum + 0.10 * steam * puffs + 0.6 * pings / np.max(np.abs(pings)) + 0.12 * fire, -25)


def amb_library(rng):
    n = 20 * SR
    out = 0.05 * shaped_noise(rng, n, band(70, 300)) * slow(rng, n, 3, 0.6, 1) + 0.02 * wind(rng, n, 300, 900, 4, 0.3)
    small = np.zeros(n)
    for at in (2.7, 9.1, 15.8):  # a page moves by itself
        put(small, page_turn(rng), at, rng.uniform(0.25, 0.5))
    for at in (5.6, 12.4, 18.2):  # old wood
        t = times(0.5)
        f = rng.uniform(170, 240) * ramp(t, [(0, 1), (0.5, 1.25)])
        saw = np.sign(np.sin(TAU * np.cumsum(f) / SR)) * (0.5 + 0.5 * slow(rng, len(t), 20))
        put(small, filtered(saw, band(350, 1200)) * np.sin(np.pi * t / 0.5), at, 0.22)
    return loop(out + 0.5 * room(rng, small, 1.5, 0.6, 2500, circle=True), -31, -8)


def amb_clockloft(rng):
    n = 16 * SR
    hits = np.zeros(n)
    for i in range(8):
        put(hits, modes(0.5, [(208, 1, 0.3), (497, 0.7, 0.16), (1130, 0.4, 0.06), (88, 1, 0.3)]), i * 2.0, 1)
        put(hits, modes(0.4, [(262, 0.9, 0.2), (640, 0.6, 0.1), (98, 0.8, 0.2)]), i * 2.0 + 1.0, 0.8)
    for i in range(64):  # small wheels
        put(hits, tick(1700 + 130 * (i % 3), 0.1), i * 0.25, 0.10)
    hits = room(rng, hits, 1.5, 0.45, 2800, circle=True)
    return loop(hits / np.max(np.abs(hits)) + 0.05 * wind(rng, n, 150, 560, 3, 0.3), -26, -4)


def amb_tower(rng):
    n = 20 * SR
    out = wind(rng, n, 160, 760, 5, 0.55)
    bell = np.zeros(n)
    for at in (4.0, 13.5):  # the big bell hums in the wind
        put(bell, modes(4.0, [(196, 1, 4), (392.6, 0.5, 3), (470, 0.35, 2.6), (587, 0.25, 2)]) * np.minimum(1, times(4.0) / 0.3), at, 0.8)
    return loop(out + 0.9 * bell, -22)


# ---------------------------------------------------------------- music

def hz(midi):
    return 440 * 2 ** ((midi - 69) / 12)


def pluck(rng, freq, sec):
    """Plucked string: high harmonics fade first."""
    t = times(sec)
    out = np.zeros_like(t)
    for k in range(1, 12):
        if freq * k > 7000:
            break
        out += np.sin(TAU * freq * k * t + rng.uniform(0, 0.4)) * np.sin(np.pi * k * 0.23) / k * np.exp(-t * (5 + 2.2 * k))
    return out * np.minimum(1, t / 0.002)


NAMES = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}


def notes(text):
    """'G4:1.5 A4:.5 -:1' to [(start, length, midi)] and the full length."""
    at, out = 0.0, []
    for word in text.split():
        name, length = word.split(":")
        length = float(length)
        if name != "-":
            out.append((at, length, 12 * (int(name[-1]) + 1) + NAMES[name[0]] + name.count("#")))
        at += length
    return out, at


def play(buf, text, beat, sound, gain, shift=0):
    parts, total = notes(text)
    for at, length, midi in parts:
        put(buf, sound(hz(midi + shift), length * beat), at * beat, gain)
    return total * beat


def music_menu(rng):  # Stille Nacht on a music box, 6/8, one beat = one eighth
    beat = 0.36
    song = ("G4:1.5 A4:.5 G4:1 E4:3 G4:1.5 A4:.5 G4:1 E4:3 D5:2 D5:1 B4:3 C5:2 C5:1 G4:3 "
            "A4:2 A4:1 C5:1.5 B4:.5 A4:1 G4:1.5 A4:.5 G4:1 E4:3 A4:2 A4:1 C5:1.5 B4:.5 A4:1 G4:1.5 A4:.5 G4:1 E4:3 "
            "D5:2 D5:1 F5:1.5 D5:.5 B4:1 C5:3 E5:3 C5:1 G4:1 E4:1 G4:1.5 F4:.5 D4:1 C4:6")
    chords = "C C C C G G C C F F C C F F C C G G C C C G C C".split()
    low = {"C": (48, 55, 64), "F": (53, 60, 69), "G": (43, 55, 65)}
    n = int(round(72 * beat * SR))
    buf = np.zeros(n)
    play(buf, song, beat, lambda f, s: note_bell(f, 1.9), 0.9, 12)
    for i, c in enumerate(chords):
        for j, m in enumerate(low[c]):
            put(buf, note_bell(hz(m + 12), 1.6), (i * 3 + j) * beat, 0.30 if j else 0.42)
    return loop(room(rng, buf, 1.8, 0.35, 5000, circle=True), -21)


def music_catch(rng):  # Hall of the Mountain King, plucked; one beat = one eighth
    beat = 0.185
    a = "B3:1 C#4:1 D4:1 E4:1 F#4:1 D4:1 F#4:2 F4:1 C#4:1 F4:2 E4:1 C4:1 E4:2 B3:1 C#4:1 D4:1 E4:1 F#4:1 D4:1 F#4:1 B4:1 A4:1 F#4:1 D4:1 F#4:1 A4:4 "
    b = "F#4:1 G#4:1 A#4:1 B4:1 C#5:1 A#4:1 C#5:2 D5:1 A#4:1 D5:2 C#5:1 A#4:1 C#5:2 F#4:1 G#4:1 A#4:1 B4:1 C#5:1 A#4:1 C#5:2 D5:1 A#4:1 D5:2 C#5:4 "
    n = int(round(128 * beat * SR))
    buf = np.zeros(n)
    for start, text in ((0, a + a), (64, b + a)):
        parts, _ = notes(text)
        for at, length, midi in parts:
            put(buf, pluck(rng, hz(midi), 0.7), (start + at) * beat, 1.0)
            if start:  # second time with bells on top
                put(buf, note_bell(hz(midi + 24), 0.35), (start + at) * beat, 0.16)
    for i in range(64):
        root = 54 if 32 <= i < 48 else 47
        put(buf, pluck(rng, hz(root - 12 if i % 2 == 0 else root - 5), 0.5), i * 2 * beat, 1.1)
        if i % 2:
            t = times(0.06)
            put(buf, shaped_noise(rng, len(t), band(3000, 8000)) * np.exp(-t * 70), i * 2 * beat, 0.12)
    return loop(room(rng, buf, 0.7, 0.3, 4500, circle=True), -19)


def music_ending(rng):  # Jingle Bells, one beat = one quarter
    beat = 0.31
    first = "E4:1 E4:1 E4:2 E4:1 E4:1 E4:2 E4:1 G4:1 C4:1.5 D4:.5 E4:4 F4:1 F4:1 F4:1.5 F4:.5 F4:1 E4:1 E4:1 E4:.5 E4:.5 "
    song = first + "E4:1 D4:1 D4:1 E4:1 D4:2 G4:2 " + first + "G4:1 G4:1 F4:1 D4:1 C4:4"
    chords = "C C C C F C G G C C C C F C G C".split()
    tri = {"C": (48, 64, 67), "F": (53, 65, 69), "G": (43, 62, 71)}
    n = int(round(64 * beat * SR))
    buf = np.zeros(n)
    play(buf, song, beat, lambda f, s: note_bell(f, 1.2), 0.9, 24)
    play(buf, song, beat, lambda f, s: pluck(rng, f, 0.8), 0.7, 12)
    for i, c in enumerate(chords):
        bass, x, y = tri[c]
        for b in range(4):
            if b % 2 == 0:
                put(buf, pluck(rng, hz(bass if b == 0 else bass + 7), 0.6), (i * 4 + b) * beat, 1.2)
            else:
                for m in (x, y):
                    put(buf, pluck(rng, hz(m), 0.4), (i * 4 + b) * beat, 0.5)
            for half in (0, 0.5):  # sleigh bells
                t = times(0.14)
                j = shaped_noise(rng, len(t), band(5200, 8200)) * np.exp(-t * 34)
                put(buf, j, (i * 4 + b + half) * beat, 0.16 if half == 0 else 0.08)
    return loop(room(rng, buf, 1.0, 0.3, 5500, circle=True), -20)


SOUNDS = {
    "ghost_sigh_1": lambda r: ghost_sigh(r, 0), "ghost_sigh_2": lambda r: ghost_sigh(r, 1), "ghost_sigh_3": lambda r: ghost_sigh(r, 2),
    **{f"{f.__name__}_{k + 1}": (lambda r, f=f, k=k: f(r, k)) for f, takes in (
        (ghost_giggle, 6), (ghost_hum, 5), (ghost_curious, 4), (ghost_startled, 4), (ghost_whisper, 4), (ghost_tease, 4), (ghost_yawn, 3), (ghost_sneeze, 3),
        (ghost_knock, 4), (ghost_grumble, 4), (ghost_struggle, 4), (ghost_fright_more, 3), (ghost_aww, 3), (ghost_boo, 3), (ghost_tiptoe, 4),
        (witch_cackle, 4), (witch_sweep, 3), (witch_swish, 3), (witch_doll, 2),
        (touch_pans, 2), (touch_glass, 2), (touch_book, 2), (touch_chain, 2), (touch_leaves, 2), (touch_cloth, 2), (touch_steam, 2), (touch_gears, 2),
        (touch_wood, 2), (touch_metal, 2), (firework, 4)) for k in range(takes)},
    **{f.__name__: f for f in (
        ghost_fright, ghost_hunt_over, ghost_breath, lamp_out_puff, lamp_lit, flame_lost, bookcase_scrape, partner_hop, page_turn, star_chime,
        catch_fanfare, critter_cat, critter_mouse, critter_owl, amb_room1_clock, amb_room2_wind, amb_room3_rain, amb_hearth, amb_boiler,
        amb_library, amb_clockloft, amb_tower, music_menu, music_catch, music_ending)},
}


def main():
    folder = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "../../src/LanternLane.Hunt.Godot/Sounds")
    for name in sys.argv[2:] or SOUNDS:
        x = SOUNDS[name](np.random.default_rng(zlib.crc32(name.encode())))
        with wave.open(os.path.join(folder, name + ".wav"), "wb") as w:
            w.setnchannels(1)
            w.setsampwidth(2)
            w.setframerate(SR)
            w.writeframes(np.round(np.clip(x, -1, 1) * 32767).astype("<i2").tobytes())
        print(f"{name:18s} {len(x) / SR:6.2f} s  peak {20 * np.log10(np.max(np.abs(x))):6.1f} dB  rms {20 * np.log10(np.std(x)):6.1f} dB")


if __name__ == "__main__":
    main()
