# E0: how often the blade lighting runs per pixel (M5)

Experiment E0 of `docs/grass-shading-cost.md`: measure before changing.
No look change, so no screenshots; the only code change is a new
`--bench-breakdown` step.

## Setup

Apple M5 (Apple9), 1600x900 window, default spawn (golden hour, facing the
sun), time frozen. `tools/metal_bench.sh 5 --bench-breakdown [flags]`
(Instruments, GPU busy medians, 300 frames a step). AC power, thermal state
nominal at the start of every run.

New step, last in the breakdown: **soft shadow filter over SoftVeryLow**.
It switches the directional soft-shadow filter from the project's quality 3
(soft medium) to 1 (soft very low) through
`RenderingServer.DirectionalSoftShadowFilterSetQuality`, then back
(`GrassBench.AddBreakdown`; `tools/metal_bench.py` FEATURES and the step
count in `tools/metal_bench.sh`, now 20, follow it). It is a frame cost:
every lit pixel samples the shadow, not only the grass.

## Runs

`frame w/o` is the frame without the term, `before/after` the with-grass
frame at the start and end of the run. A run whose two drift apart by more
than ~0.2 ms heated up during the run: its terms (baseline minus a frame
from the middle of the run) are off by up to that drift, so only its totals
are used.

| run | thermal | with grass (before / after) | without grass | grass | unshaded blades | anisotropy | transmission | fuzz and rim | soft shadow filter |
|---|---|---|---|---|---|---|---|---|---|
| 4x (project), 1 | nominal | 11.59 (11.56 / 11.63) | 6.45 | **5.14** | 4.88 | 1.14 | 0.86 | 0.96 | 0.61 |
| 4x (project), 2 | nominal, drift 1.4 | 11.37 (10.68 / 12.06) | 6.34 | **5.03** | (4.60) | (0.87) | (0.35) | (0.38) | (0.00) |
| 4x `--fade-dither`, 1 | fair, drift 1.5 | 11.41 (10.66 / 12.16) | 6.48 | **4.93** | (4.16) | | | | |
| 4x `--fade-dither`, 2 | fair, drift 0.6 | 11.83 (11.52 / 12.14) | 6.46 | **5.38** | (4.63) | | | | |
| `--msaa=off`, 1 | fair, drift 0.8 | 8.96 (8.55 / 9.37) | 6.35 | (2.61) | (2.35) | | | | |
| `--msaa=off`, 2 | nominal | 8.16 (8.11 / 8.21) | 6.32 | **1.84** | 1.56 | 0.65 | 0.15 | 0.24 | 0.47 |
| `--msaa=off`, 3 | fair | 8.31 (8.36 / 8.27) | 6.31 | **2.01** | 1.80 | 0.78 | 0.41 | 0.40 | 0.56 |

Without MSAA the near fade can't use coverage and falls back to the pixel
dither (`AppCommands.NearFadeCoverage`), so `--msaa=off` also leaves the
alpha pass. The `--fade-dither` runs separate the two: at 4x the grass costs
the same in either near fade mode (4.9–5.4 vs 5.0–5.1).

Shader errors: none in any run.

## Results

- **MSAA multiplies the lighting by ~3.** At the same pixel count the grass
  costs ~1.8–2.0 ms without MSAA and ~5.0–5.1 ms with 4x. The frame without
  grass is the same (6.3–6.5 ms), and so is the unshaded grass, about
  0.25 ms either way (grass minus the unshaded-blade term). All of the
  difference is the blade lighting: ~4.7 ms at 4x, ~1.6 ms without. The
  terrain, mostly flat triangles, does not pay that (its shading step is no
  larger at 4x).
  Each term grows by about as much: anisotropy 0.65–0.78 → 1.14, fuzz and
  rim 0.24–0.40 → 0.96, transmission 0.15–0.41 → 0.86 (from the clean runs).
- **Why:** with 4x MSAA a pixel shades once per triangle that covers any of
  its samples. Blades are a pixel or two wide, so almost every grass pixel
  is an edge where two to four blades meet, and each one runs the full
  lighting there. Quad overdraw (2x2 helper lanes) comes on top in both
  modes and is not measured here. ~3 invocations per pixel is the
  redundancy the research suspected.
- **Soft shadow filter:** 0.47–0.61 ms for the whole frame (clean runs),
  about the same with and without MSAA. Real but not the lever: dropping it
  to very low would also show in every shadow edge.
- **Half render scale** keeps 12–15 % of the grass at 4x (25 % if all of it
  went with the pixels), as in the bench-breakdown notes.

## What it means for screen space (E4)

A screen-space pass shades each pixel once, so it would remove the MSAA
redundancy, but only for the fuzz (emission; the shine and the transmission
need the shadow, see the research). The fuzz and rim cost ~1.0 ms at 4x and
~0.25–0.4 ms without MSAA. A screen-space fuzz could save at most the
difference, ~0.6 ms, before paying for the pass itself, the normal buffer
reads, and the MSAA-resolved normals at blade edges (where the fuzz lives).
E1 does not change this (see `docs/perf/2026-10-22-fuzz-linear-sky`).

The bigger lever E0 points at is the MSAA multiplier on the whole lighting
(~3 ms), not the fuzz alone: e.g. shading the grass at pixel rate
(MSAA 2x, or screen-space AA instead of MSAA for the grass), or making the
expensive terms per vertex (E3), so their cost no longer scales with the
invocations. Those change the look or the antialiasing and are the user's
call.

## Not measured

Fragment invocations per draw from an Xcode GPU frame capture: the totals
above already give the ratio, and Godot's Metal capture needs the game
built for capture. Left out.

## Thermal note

Six benches back to back left the Mac in "fair" for the later runs. Those
runs drifted (the with-grass frame rose 0.6–1.5 ms between the start and
the end) and read higher: MSAA off 2.61 and 2.01 ms in fair vs 1.84 ms in
nominal. `metal_bench.sh` rejects them for that reason. Leave a few minutes
between runs.
