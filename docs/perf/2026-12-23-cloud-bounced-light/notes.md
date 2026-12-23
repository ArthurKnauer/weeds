# Bounced light inside the clouds, 2026-12-23

Steps B1 and B4 of `docs/tasks-2026-12-23.md`. RX 6800, Linux, Vulkan, Godot 4.8, 1600x900, from 3c14551.
F7 "bounced light in the clouds" (Clouds: look), `--cloud-bounced-light=`, `bounced_light` in `--volumetric3=`.
**Default 0 (off): the user picks the strength.** Suggested: 0.5.

## What it does

Lit parts of the clouds scatter sunlight (at night moonlight) onto shaded parts near them.

- **Source:** the light grid (256 x 256 x 64, 82 km) is baked for this alone, along the march's 2 km, 6 steps, over 16
  frames. It now also holds the local density. The direct light keeps its own march; `light_cache`, the long sun path, is
  a separate switch and stays off.
- **Gathering** (`SunshineClouds3BouncedLight.glsl`): a 128 x 128 x 32 grid takes, per voxel, the light of the cloud at 6
  points 500 m away and 8 points 1500 m away. Light fades as 1 / (1 + 0.11 tau), the two-stream law for thick cloud,
  both on the way to the neighbour and from there to here.
- **Reading:** once per pixel, at the cloud's opacity-weighted distance, as light going evenly in all directions.
- **Off (0):** the plain raymarch shader runs, no grid exists.

It is an empirical fill (one bounce, a few directions). The idea is Tailfin's and Cloud Lab's, the code is ours.

**B1 (gentler fade) is not needed as a step of its own:** the 1/depth fade is in the gathering. In the march it would only
follow the path to the sun, and so lift the same parts a second time without light from the side.

## Cost

`--bench=5 --bench-steps=bounced --clouds=on --disable-vsync`, GPU median ms, two runs. The new step switches strength 0 to 1.
Low sun: `--sun=19.4,6,48 --pitch=25 --yaw=180`.

| | default pose | low sun |
|---|---|---|
| frame, old code | 4.024 / 4.032 | 4.007 / 4.002 |
| frame, new code, strength 0 | 4.024 / 4.026 | 3.999 / 4.002 |
| frame, strength 1 | 4.099 / 4.097 | 4.069 / 4.069 |
| **bounced light, one read per pixel** | **0.074 / 0.071** | **0.070 / 0.067** |
| bounced light, read per march step (tried) | 0.103 / 0.092 | 0.261 / 0.262 |
| grass (budget 0.52) | 0.490 / 0.496 | 0.479 / 0.481 |

Noise about 0.01. Noon 0.061 (one run). Nearly all of it is the bake; the read alone was 0.005 (low sun, one run).

- **Whole bake in one frame:** 1.1 ms, after a sun jump, a teleport or switching it on.
- **A trap:** summing the weights in the march loop for an exact mean distance cost 0.15 ms at the low sun, probably
  through the registers it took. The sum is now taken from the opacity: at most 1 % off, only in opaque cloud.
- Memory while on: 2 x 16.8 MB and 2 x 1 MB.
- Runs without `--disable-vsync` were thrown away: the GPU clocks down and the numbers wander by 0.2 ms.

## Images

`<view>-before.png`, `-after-0.5.png`, `-after-1.0.png`, `-after-1.5.png`; `low-sun-golden-hour.jpg` (before, 0.5, 1.0).
**Strength 0 against the old code: 0 px different in all five views.** The long sun path is 0 px different too.

| view | MAE at 0.5 / 1.0 / 1.5 | shaded part, RGB before | at 0.5 | at 1.0 | contrast of the sky before / 0.5 / 1.0 / 1.5 |
|---|---|---|---|---|---|
| low-sun | 4.1 / 7.3 / 9.9 % | 20 30 49 | 62 51 54 | 88 67 60 | 45.8 / 40.7 / 37.9 / 36.1 |
| golden-hour | 4.2 / 7.4 / 10.1 % | 53 73 103 | 87 95 114 | 110 113 125 | 45.5 / 40.1 / 36.5 / 33.9 |
| noon | 2.9 / 5.1 / 7.0 % | 85 108 133 | 105 123 143 | 121 135 152 | 43.2 / 38.1 / 34.7 / 32.2 |
| low-sun-ahead | 3.1 / 5.7 / 7.9 % | | | | |
| moon-night | 0.5 / 1.2 / 1.9 % | | | | |

- **0.5:** undersides at the low sun go from navy, nearly black, to a dark mauve; lit parts stand out, relief stays.
- **1.0:** warmer and lighter, mauve-brown; the big cloud overhead gets flatter.
- **1.5:** brown and flat, too much. Golden hour turns neutral grey from 1.0 on; at 0.5 it is blue-grey.
- **Night:** barely visible at the default night brightness.
- **Per step or per pixel:** 0.10 to 0.17 % MAE apart, not visible, so the cheap one.

## Motion

Recordings of 230 frames, the last 128 compared over the sky (rows 152 to 600, 8 px blocks, grey levels of 255), strength 1
against 0 and against a grid baked whole every frame.

| | fast wind: drift 100 m/s, morphing 20 | running day, 10 min |
|---|---|---|
| change per frame, off / on / baked every frame | 0.088 / 0.081 / 0.080 | 0.064 / 0.062 / 0.062 |
| on, by position in the 16-frame cycle | 0.079 to 0.084 (off: 0.086 to 0.090) | 0.061 to 0.063 |
| on against baked every frame, mean / worst block | 0.14 / 1.7 | 0.11 / 1.3 |

No step where the grids swap, no extra flicker, and a lag of under 2 grey levels.
**Origin shift:** smoke step `origin` with strength 1 passes: 0.47 to 0.57 per frame over a shift, 0.47 to 0.59 without.
As the camera moves, the grids move by whole voxels of the coarser one, so the light stays put in the world.

## Limits

- Fades out over the outer 15 % of the grid: from about 29 km, gone at 41 km.
- Only the first light (sun or moon). Sky light and ground light do not bounce. The cloud panorama does not have it (off in the game).
- Not watched live by a person, and not recorded with the player flying.

Tests: 194 unit tests pass (block layouts now include the push constants of both bakes), smoke step `origin`.
