#!/usr/bin/env python3
"""Brings recordings to the form the fight rooms use: mono, 44.1 kHz, no silence in front, equally loud.

    prepare_sounds.py list.txt out-folder

Each line of the list: name_take | source file | optional ffmpeg filters. The loudest twentieth of a second gets -14 dB, peaks stay below
-1 dB, the same as DuelSounds.Level does for the computed layers. Needs ffmpeg.
"""
import array
import math
import subprocess
import sys
import wave

RATE = 44100


def read(path, filters):
    chain = ",".join(filter(None, [filters, "silenceremove=start_periods=1:start_threshold=-45dB"]))
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", path, "-af", chain, "-ac", "1", "-ar", str(RATE), "-f", "f32le", "-"],
                         check=True, capture_output=True).stdout
    return array.array("f", raw)


def level(v):
    window, total, loudest = RATE // 20, 0.0, 1e-9
    for i, x in enumerate(v):
        total += x * x - (v[i - window] ** 2 if i >= window else 0)
        loudest = max(loudest, total / window)
    return min(0.2 / math.sqrt(loudest), 0.89 / max(1e-9, max(abs(x) for x in v)))


def main():
    for line in open(sys.argv[1], encoding="utf-8"):
        line = line.split("#")[0].strip()
        if not line:
            continue
        name, path, *filters = [p.strip() for p in line.split("|")]
        v = read(path, filters[0] if filters else "")
        factor, fade = level(v), min(len(v), RATE // 50)
        out = array.array("h", (int(x * factor * 32767 * min(1, (len(v) - i) / fade)) for i, x in enumerate(v)))
        with wave.open(f"{sys.argv[2]}/{name}.wav", "wb") as w:
            w.setparams((1, 2, RATE, 0, "NONE", ""))
            w.writeframes(out.tobytes())
        print(f"{name}: {len(v) / RATE:.2f} s, {20 * math.log10(factor):+.1f} dB")


if __name__ == "__main__":
    main()
