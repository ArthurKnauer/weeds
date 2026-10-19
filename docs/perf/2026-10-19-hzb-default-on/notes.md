# Occlusion culling (HZB) on by default

Follow-up to `docs/perf/2026-10-19-hzb-post-transparent`, which made the
HZB win with MSAA. The user walked and turned fast at a large rock
(`tools/hzb_rock.sh`) and saw no holes, so it is now on by default.

## What changed

- `GrassGpuField.Occlusion` starts as `Cull`. `--no-occlusion` starts with
  it off (O still toggles); `--hzb-probe` still only counts. `--occlusion`
  is gone (it is the default).
- `--bench` measures it as a step: 5 s without occlusion culling
  ("occlusion culling: … (frame without it …)").

## Bench (`--bench=5`, RX 6800, MSAA 2× = project default, spawn)

The whole frame ran ~0.03 ms slower in this session than in the one
before, also for the committed code (`HEAD`, 2.123 / 2.127, against
2.101 / 2.092 earlier), so only runs from this session are compared.

| run | frame | without grass | grass |
|---|---|---|---|
| `HEAD` (occlusion off by default) | 2.123 / 2.127 | 1.449 / 1.451 | 0.674 / 0.676 |
| `--no-occlusion` | 2.122 / 2.127 | 1.449 / 1.452 | 0.673 / 0.675 |
| default (on) | 2.108 / 2.116 / 2.110 / 2.112 | 1.449 / 1.456 / 1.453 / 1.453 | 0.659 / 0.660 / 0.657 / 0.659 |

The bench's own step: occlusion culling −0.017 / −0.015 / −0.015 / −0.015 ms
of frame. Noise ~0.005 ms. Pyramid build 0.030 ms (included). Blades
drawn 102 k, 23.9 k behind last frame's depth. Budget (0.70 ms) OK; the
grass at 0.66 ms is within 10 % of it, so the budget stays.

Other poses, see `docs/perf/2026-10-19-hzb-post-transparent`: −0.08 to
−0.32 ms of frame.

## Screenshots

`spawn-before.png` / `spawn-after.png`, `large-rock-before.png` /
`large-rock-after.png` (default flags; before = occlusion off).

- Large rock: identical.
- Spawn: 76 pixels differ (of 2.07 M), at most 21/255, scattered over
  far grass between rows 494 and 655 (near the horizon). Side by side at
  8× they can't be told apart. Cause: Godot's MSAA depth resolve averages
  the samples, so where a far blade covers part of a pixel the pyramid
  holds a depth nearer than the farthest sample; a blade just behind it is
  culled although it showed in some samples. Making that exact would mean
  reading the MSAA samples ourselves (0.28 ms, tried before).

Screenshot runs crash at exit (segfault or abort after the image is
written), with occlusion off as well; not caused by this change.
