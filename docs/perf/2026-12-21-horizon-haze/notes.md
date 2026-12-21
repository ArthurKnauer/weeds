# Horizon haze shared by the ground, the plants and the clouds; 4x terrain (2026-12-21)

Meant to change the image. From `docs/clouds3-tailfin-comparison.md` item 1
(Tailfin `cloud-raymarch-shader.ts:440-488`): far clouds melt into the
horizon instead of keeping overhead contrast; and the ground now reaches
far enough for the haze to show.

## What changed

- **One haze function**, `haze_of()` in `shaders/sky_haze.gdshaderinc`: pure
  functions in the GLSL subset Godot's shader language shares, so the same
  file is included by the scene shaders (through `haze.gdshaderinc`, which
  passes global shader parameters) and by SunshineClouds3's resolve
  (`#include "../../../shaders/sky_haze.gdshaderinc"`, Meadow patch). The
  sky's own gradient maths moved into it too (`sky_horizon_of`,
  `sky_gradient_of`, `sky_glow_lobes`, `sky_glow_warm`); `sky_common` and
  `sky.gdshader` call them, so the haze colour is the sky's colour by
  construction.
- **The haze**: density falls off with height,
  `density · exp(-h/H)`, integrated analytically along the ray
  (`haze_optical_depth`). At ground level it equals Godot's exponential fog
  (same `fog_density`, 0.0016-0.002/m from the lighting preset); the valley
  mist is Godot's height fog formula with the environment's
  `fog_height`/`fog_height_density`. Colour: the clear sky in that direction
  (the horizon's below it) plus the sky's sun-glow lobes, so far ground fades
  into exactly the sky behind it. Scalar extinction (Godot's `FOG` alpha is
  one channel), not Tailfin's per-channel.
- **Parameters in one place**: `scripts/Haze.cs` (node `Haze` in main.tscn)
  publishes `haze_params` (density, scale height `ScaleHeight` = 60 m,
  base height 0, on = env fog enabled), `haze_mist`, `haze_glow`,
  `haze_sun` each frame; density/mist/switch are read from the environment's
  fog, so presets, tuning panel and perf panel still drive them.
  `VolumetricClouds3.UpdateHaze()` copies the same globals into the addon's
  `meadow_haze` (Params 512-607).
- **Who writes it**: `FOG = scene_haze(...)` in terrain, grass blades, grass
  cards and boulders (replaces Godot's fog for those materials; not in the
  shading debug views). The cloud resolve hazes the cloud light at the
  opacity-weighted cloud distance: `mix(cloud, haze·α, amount)`.
- **Terrain 4x**: the fine grid (1200 m, 3 m step) ended at 600 m and the
  camera far plane at 900 m; from the spawn valley the hills within ~300 m
  hide everything farther, which is why it looked short. Now a coarse ring
  (`Terrain.FarSize` 4800 m, `FarStep` 24 m, no shadows) reaches 2.4 km,
  the camera far is 3600 m, and both meshes follow the player on 24 m so the
  ring's inner edge meets the grid edge node for node; the grid's edge
  vertices between ring nodes take the straight line (`terrain_stitch`
  instance uniform), so no cracks. Grass `MaxDistance` unchanged.
- Scale height chosen from screenshots of 40 / 60 / 80 / 150 m: 150 washed
  the overhead cloud base towards blue, 40 left near-horizon clouds crisp.

## Bench

`--bench=5 --bench-quick`, RX 6800, spawn pose, two runs each, GPU idle
before (gpu_busy 0-8 %), no shader errors.

| clouds | | before | after |
|---|---|---|---|
| off | frame with grass | 1.531 / 1.535 | 1.558 / 1.555 |
| off | frame without grass | 1.046 / 1.048 | 1.096 / 1.092 |
| off | grass | 0.485 / 0.487 | 0.462 / 0.463 |
| on | frame with grass | 4.061 / 4.061 | 4.109 / 4.109 |
| on | frame without grass | 3.543 / 3.546 | 3.612 / 3.609 |
| on | grass | 0.517 / 0.515 | 0.496 / 0.500 |

Noise ~0.003 ms. Frame +0.024 ms (clouds off), +0.048 ms (clouds on).
The grass got ~0.02 ms cheaper: its own haze replaces Godot's fog (no
radiance-map fetch). With a 12 m ring step the frame was 1.604 (ring
vertex work ~0.05 ms more), hence 24 m. The spawn pose hardly sees the
ring's pixels (hills); the hilltop pose shows them but isn't benched.

## Images (1600x900, `--clouds=on`)

| pair | pose | RMSE | pixels > 1 % |
|---|---|---|---|
| default | spawn, towards the sun | 0.058 | 2.9 % |
| lowsun | `--sun=19.5,6,52` | 0.078 | 4.2 % |
| horizon | `--yaw=270 --pitch=-2` | 0.080 | 5.2 % |
| hilltop | `--pos=1300,1100 --pitch=-3` | 0.066 | 3.1 % |
| hilltop-away | same, `--yaw=270` | 0.083 | 4.3 % |

All differences are meant: the cloud deck near the horizon fades into
the horizon colour (its aliasing goes with it), clouds overhead stay nearly
as they were; the far hills fade into the sky; from the hilltop the ground
now runs out to 2.4 km instead of ending at a hard edge at 600 m; near grass
lost a little of Godot's warm `fog_sun_scatter` (the sky glow lobes stand
in for it).

## Open

- Per-channel (Rayleigh-like) extinction: Godot's `FOG` takes one alpha.
- The addon's skybox/reflection clouds and Godot's own fog on motes and the
  fade ball are not hazed by `haze_of()`.
- Clouds behind the far ground are hazed by the ground's pixel, not again.

## Addendum: the far ring's real cost

The numbers above were taken while the far ring was culled as back faces
(fixed in e89779b). New bench step `ring` (`--bench-steps=ring`, hides the
Terrain's FarRing node), `--bench=5`, RX 6800, two runs each:

| pose | frame with ring | frame without | ring cost | grass |
|------|-----------------|---------------|-----------|-------|
| spawn | 1.552 / 1.552 | 1.534 / 1.534 | 0.018 / 0.017 | 0.462 / 0.462 |
| `--height=40` | 1.574 / 1.573 | 1.461 / 1.461 | 0.112 / 0.112 | 0.212 / 0.213 |

Noise ~0.001 ms. At the spawn the grass hides most of it; from 40 m up the
ring covers much of the screen and costs 0.11 ms, just over the 0.1 ms mark.
Not optimised (report first); candidates: a cheaper ring shader variant
(far pixels are mostly haze) or a coarser FarStep.
