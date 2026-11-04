"""Splits a recording of several sounds into one trimmed WAV each.

    python3 tools/split_sounds.py in.wav assets/sounds/ball_hit [--gap 0.3] [--floor -60] [--peak -3]

Each sound is a run of 10 ms windows louder than --floor dBFS (RMS), the runs
apart by at least --gap s of quieter windows; runs shorter than 50 ms are
dropped as clicks. A sound starts 10 ms before its first window above
--floor + 15 dB (the attack, not the hiss before it) and ends where its tail
falls under --floor; it fades in over 2 ms and out over its last 30 ms, and
is scaled to a peak of --peak dBFS, so the variants play equally loud (the
game sets the volume). Written as <prefix>_01.wav, _02.wav ..., 16-bit, at
the input's rate and channels (mixed to mono for the analysis only).
"""
import argparse
import wave

import numpy as np

WINDOW = 0.01


def read(path):
    with wave.open(path) as w:
        if w.getsampwidth() != 2:
            raise SystemExit(f"{path}: {8 * w.getsampwidth()}-bit, expected 16-bit")
        data = np.frombuffer(w.readframes(w.getnframes()), dtype=np.int16).astype(np.float64) / 32768
        return data.reshape(-1, w.getnchannels()), w.getframerate()


def write(path, samples, rate):
    with wave.open(path, "wb") as w:
        w.setnchannels(samples.shape[1])
        w.setsampwidth(2)
        w.setframerate(rate)
        w.writeframes((np.clip(samples, -1, 1) * 32767).astype(np.int16).tobytes())


def loudness(samples, rate):
    """RMS dBFS of each WINDOW of the mono mix."""
    mono = samples.mean(axis=1)
    step = int(rate * WINDOW)
    count = len(mono) // step
    rms = np.sqrt((mono[:count * step].reshape(count, step) ** 2).mean(axis=1))
    return 20 * np.log10(rms + 1e-9), step


def runs(db, floor, gap_windows, min_windows):
    """(first, last) window of each sound: loud windows joined across gaps shorter than gap_windows."""
    loud = np.flatnonzero(db > floor)
    found = []
    if len(loud) == 0:
        return found
    start = prev = loud[0]
    for i in loud[1:]:
        if i - prev > gap_windows:
            found.append((start, prev))
            start = i
        prev = i
    found.append((start, prev))
    return [(a, b) for a, b in found if b - a + 1 >= min_windows]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("input")
    parser.add_argument("prefix")
    parser.add_argument("--gap", type=float, default=0.3)
    parser.add_argument("--floor", type=float, default=-60.0)
    parser.add_argument("--peak", type=float, default=-3.0)
    args = parser.parse_args()
    samples, rate = read(args.input)
    db, step = loudness(samples, rate)
    sounds = runs(db, args.floor, int(args.gap / WINDOW), int(0.05 / WINDOW))
    for n, (first, last) in enumerate(sounds, 1):
        attack = first + int(np.argmax(db[first:last + 1] > args.floor + 15))
        begin = max(0, (attack - 1) * step)
        end = min(len(samples), (last + 1) * step)
        part = samples[begin:end].copy()
        fade_in, fade_out = int(0.002 * rate), min(int(0.03 * rate), len(part) // 2)
        part[:fade_in] *= np.linspace(0, 1, fade_in)[:, None]
        part[-fade_out:] *= np.linspace(1, 0, fade_out)[:, None]
        part *= 10 ** (args.peak / 20) / max(np.abs(part).max(), 1e-9)
        path = f"{args.prefix}_{n:02d}.wav"
        write(path, part, rate)
        print(f"{path}: {begin / rate:.2f}-{end / rate:.2f} s ({(end - begin) / rate:.2f} s)")


main()
