#!/usr/bin/env python3
"""GPU times of a `--bench` run on Metal, from an Instruments trace.

Godot's Metal driver has no GPU timestamps, so the bench prints 0.000 ms
there (docs/perf/2026-10-22-metal-gpu-timing). Instruments' Metal System
Trace still sees every GPU interval: this reads them back, adds up each
frame's GPU busy time (the union of its vertex, fragment and compute
intervals, so overlapping work counts once) and splits the frames into the
bench's steps.

The steps are found from the frames, not the clock: the second step hides
the grass, and its drop in GPU time anchors the rest, which follow every
`30 + seconds * 60` frames (`GrassBench.Probe`). Each step's first 30
frames are warm-up and are skipped, as the bench does.

Usage: metal_bench.py <export.xml> <bench.log> <seconds> [--process=Godot]
  export.xml: `xctrace export` of the `metal-gpu-intervals` table
  bench.log:  the game's output, for the step list and the budget line
"""
import re
import statistics
import sys
import xml.etree.ElementTree as ET
from collections import defaultdict
from pathlib import Path

WARMUP_FRAMES = 30
FPS = 60
# GrassBench.cs, in the order GrassBench.FromCommandLine adds them, with
# the bench output line that shows each one was measured.
FEATURES = [
    ("grass shadows", "grass shadows:"),
    ("canopy shadow", "canopy shadow:"),
    ("wind simulation", "wind simulation:"),
    ("near fade mode", "near fade as"),
    ("tufts", "tufts:"),
    ("occlusion culling", "occlusion culling:"),
    ("sun shafts", "sun shafts:"),
    # --bench-breakdown (GrassBench.AddBreakdown)
    ("half render scale", "grass at half render scale:"),
    ("half render scale without grass", "grass at half render scale:"),
    ("blade shading (unshaded blades)", "blade shading (unshaded blades):"),
    ("blade anisotropy", "blade anisotropy:"),
    ("blade transmission", "blade transmission:"),
    ("blade fuzz and rim", "blade fuzz and rim:"),
    ("blade glints", "blade glints:"),
    ("blade received shadows", "blade received shadows:"),
    ("flowers", "flowers:"),
    ("terrain shading (unshaded terrain)", "terrain shading (unshaded terrain):"),
    ("soft shadow filter over SoftVeryLow", "soft shadow filter over"),
    # only with --bench-steps=mobs
    ("mobs", "mobs (not part of the grass cost):"),
]
BUDGET_KEY = "Apple M5 (Apple9)"


def frame_busy_ns(path, process):
    """{frame number: GPU busy ns} for the process's top-level GPU intervals."""
    columns, ids, intervals = [], {}, defaultdict(list)

    def value(el):
        if el.get("ref") is not None:
            return ids[el.get("ref")]
        for sub in el.iter():
            if sub.get("id") is not None:
                ids.setdefault(sub.get("id"), (sub.get("fmt"), sub.text))
        return ids.get(el.get("id"), (el.get("fmt"), el.text))

    for _, el in ET.iterparse(path, events=("end",)):
        if el.tag == "mnemonic":
            columns.append(el.text)
        elif el.tag == "row":
            row = dict(zip(columns, (value(c) for c in el)))
            el.clear()
            proc = row.get("process")
            if not proc or not (proc[0] or "").startswith(process + " ("):
                continue
            if row["event-depth"][1] != "0" or not row.get("frame-number"):
                continue
            start, duration = int(row["start"][1]), int(row["duration"][1])
            intervals[int(row["frame-number"][1])].append((start, start + duration))

    busy = {}
    for frame, spans in intervals.items():
        spans.sort()
        total, (cur_start, cur_end) = 0, spans[0]
        for start, end in spans[1:]:
            if start > cur_end:
                total += cur_end - cur_start
                cur_start, cur_end = start, end
            else:
                cur_end = max(cur_end, end)
        busy[frame] = total + cur_end - cur_start
    return busy


def find_grass_off(busy, step_frames):
    """First frame of the step without the grass: where the frame stays well below the one before."""
    frames = sorted(busy)
    for i in range(60, len(frames) - 30):
        before = statistics.median(busy[f] for f in frames[i - 60:i])
        after = statistics.median(busy[f] for f in frames[i:i + 30])
        if busy[frames[i]] < 0.85 * before and after < 0.85 * before:
            return frames[i]
    sys.exit("metal_bench: no drop where the grass is hidden; did the bench run?")


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    process = next((a.split("=", 1)[1] for a in sys.argv[1:] if a.startswith("--process=")), "Godot")
    if len(args) != 3:
        sys.exit(__doc__)
    export, log_path, seconds = args[0], args[1], float(args[2])
    log = Path(log_path).read_text(errors="replace")
    sample_frames = round(seconds * FPS)
    step_frames = WARMUP_FRAMES + sample_frames

    # The steps that ran (--bench-quick: none, --bench-steps: a few) print their line.
    names = ["with grass", "without grass"]
    names += [n for n, line in FEATURES if "\n" + line in log]
    names.append("with grass again")

    busy = frame_busy_ns(export, process)
    anchor = find_grass_off(busy, step_frames)
    medians = []
    for step in range(len(names)):
        first = anchor + (step - 1) * step_frames + WARMUP_FRAMES
        samples = [busy[f] / 1e6 for f in range(first, first + sample_frames) if f in busy]
        if len(samples) < 0.9 * sample_frames:
            sys.exit(f"metal_bench: step '{names[step]}' has only {len(samples)} of {sample_frames} frames in the trace")
        medians.append(statistics.median(samples))

    base = (medians[0] + medians[-1]) / 2
    grass = base - medians[1]
    print(f"--- metal bench ({sample_frames} frames per step, GPU busy median ms, from Instruments) ---")
    print(f"with grass:    {base:.3f} (before {medians[0]:.3f}, after {medians[-1]:.3f})")
    print(f"without grass: {medians[1]:.3f}")
    print(f"grass:         {grass:.3f}")
    frames = dict(zip(names[2:-1], medians[2:-1]))
    for name, frame_ms in frames.items():
        print(f"{name}: {base - frame_ms:.3f} (frame without it {frame_ms:.3f})")
    if "half render scale" in frames:
        # As GrassBench.BreakdownText: a quarter of the pixels at half scale.
        half_grass = frames["half render scale"] - frames["half render scale without grass"]
        print(f"grass at half render scale: {half_grass:.3f}, {100 * half_grass / grass:.0f} % of the full "
              "(25 % if all of it scales with the pixels)")

    budget = budget_ms()
    if budget is None:
        print(f"budget: none for {BUDGET_KEY}")
        return 0
    within = grass <= budget
    print(f"budget: grass <= {budget:.2f} ms on {BUDGET_KEY}: {'OK' if within else 'OVER BUDGET'}")
    return 0 if within else 1


def budget_ms():
    """The M5's entry in GrassBench.GrassBudgetMs, so both benches share one budget."""
    source = (Path(__file__).resolve().parent.parent / "scripts" / "GrassBench.cs").read_text()
    match = re.search(r'\["' + re.escape(BUDGET_KEY) + r'"\]\s*=\s*([0-9.]+)', source)
    return float(match.group(1)) if match else None


if __name__ == "__main__":
    sys.exit(main())
