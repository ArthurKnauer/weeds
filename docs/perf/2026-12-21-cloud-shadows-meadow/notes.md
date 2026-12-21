# Cloud shadows on the meadow (2026-12-21)

SunshineClouds3's own sun-space shadow map, handed to our shaders (Meadow
patch "meadow shadows"), dims only the sun term of the terrain, grass and
flowers; the addon's screen-space shadows (whole pixel darkened, weakly) are
off while ours are on. Design and tunables: `docs/volumetric-clouds.md` →
"Cloud shadows on the meadow".

## Bench

RX 6800, Linux Vulkan, 1600x900, `--fixed-fps 60 --disable-vsync -- --windowed
--background --bench=5 --bench-quick` (and `--clouds=on`), GPU medians ms,
two runs each. No shader errors.

| | before | after |
|---|---|---|
| clouds off: frame with grass | 1.530 / 1.530 | 1.540 / 1.540 |
| clouds off: frame without grass | 1.044 / 1.045 | 1.048 / 1.048 |
| clouds off: grass cost | 0.486 / 0.485 | 0.492 / 0.492 |
| clouds on: frame with grass | 4.086 / 4.086 | 4.086 / 4.078 |
| clouds on: frame without grass | 3.579 / 3.579 | 3.551 / 3.544 |
| clouds on: grass cost | 0.507 / 0.507 | 0.535 / 0.534 |

Noise: 0.000-0.008 ms between runs. Budget (0.53 ms, clear-sky bench): OK
(0.492). With clouds on the grass cost now reads 0.535, over the clear-sky
budget the bench checks against (exit 1); the frame is unchanged, as the
resolve saves what the grass adds.

- Clouds off: `cloud_shadow_on` is 0 and the shaders take a uniform branch
  past the read: +0.006 ms grass, +0.004 ms terrain.
- Clouds on: +0.028 ms grass (one map read per grass fragment), −0.03 ms in
  the clouds' resolve (no screen-space shadows): the frame costs the same.

## Images

`default-*` at the default view (golden hour, `--screenshot` shows the
clouds), `meadow-*` at noon looking away from the sun
(`--sun=13,6,48 --yaw=180 --pitch=-12`). The JPEGs are committed.

| view | pixels differing | RMSE |
|---|---|---|
| default | 2.5 % | 0.048 |
| meadow | 7.5 % | 0.112 |

Meant to change: at noon the foreground lies in a cloud's shadow (sun term
dimmed, sky light kept) and a hill top in the sun stands out; before, the
screen-space shadows were hardly visible. At the default golden-hour view
the addon's horizon fade (45°) leaves the shadows faint: slightly darker
grass. The map itself (read back once for a check): about half the ground
under some cloud, cloud shadows 2-4 km across at 156 m texels.
