# Hillaire loose ends (docs/sky-todo.md 1b item 5), 2026-12-22

## What changed

- **Clouds read the aerial-perspective froxels** (SunshineClouds3 resolve, Meadow patch "aerial froxels",
  VENDOR.md). The froxels' 3D texture is bound at resolve binding 38, their view-projection, range and the
  extinction at the camera go into Params at 640-735 (`PARAMS_BYTES` 640 -> 736), set by
  `VolumetricClouds3.SetAerial` from `AtmosphereLuts.AerialFramePublished` (raised right after the froxels'
  view-projection is published, so build and lookup are the same frame). Within the froxels the cloud is
  hazed by them (`cloud * T_rgb + in-scatter * opacity`); past 90 % of their range it blends into the
  analytic `haze_of()` fallback, used alone past 32 km and off-view. The lookup is shared with the scene
  shaders: `aerial_froxel_uvw`, `aerial_froxel_near_fade`, `aerial_channel_transmittance` in
  `shaders/sky_haze.gdshaderinc` (plain GLSL), used by `aerial.gdshaderinc` and the resolve.
- **Per-channel extinction on surfaces.** The froxels store one (mean) transmittance; the per-channel one
  is spread from it by the extinction at the camera (`aerial_channel_transmittance`: optical depth split by
  the channels' extinction, rescaled so the mean is unchanged). Godot's FOG still applies the mean
  (`a = 1 - mean T`); the new `SCENE_HAZE_OUTPUT` macro (haze.gdshaderinc) also multiplies ALBEDO and
  EMISSION by `T_rgb / mean T`, so the diffuse light (BACKLIGHT and custom light() are relative to albedo)
  ends up times `T_rgb`. Specular keeps the mean. Terrain, grass, cards, boulders, the fade ball and the
  sky's ground plane past the ring use it; one source (aerial.gdshaderinc `aerial_perspective_rgb`).
  Approximation: the spread uses the camera's extinction ratio (the froxels' mist is grey, so far mist is
  slightly too coloured).
- **Haze on the fade ball** (SCENE_HAZE_OUTPUT). Motes: not done (StandardMaterial3D, additive, within
  50 m: the air's transmittance there is > 99.5 %, so the haze would not show). Reflection clouds: the
  addon's reflection output is not used by this project (no reflection global), nothing to haze.
- Moonlit haze / sky light: not done, still listed (sky-todo "Night sky, rest").

## Cost (RX 6800, `--bench=5 --bench-steps=aerial`, far-noon spawn pose, two runs each)

| | before | after |
|---|---|---|
| grass | 0.469 / 0.469 | 0.474 / 0.477 |
| frame without grass | 1.169 / 1.169 | 1.178 / 1.178 |
| aerial perspective (over none) | 0.068 | 0.079 / 0.079 |
| aerial compute | 0.034 | 0.034 |

Noise ~0.002 ms. Grass +0.006 ms (per-channel tint in the blade/card fragment), under the 0.52 budget;
the AP path +0.011 ms (lookups in the clouds' resolve and the tint), frame without grass +0.009 ms.

## Screenshots (1600x900, `--fixed-fps 60 -- --windowed --background`)

| pose | flags | pixels > 1 % | RMSE |
|---|---|---|---|
| far-noon | `--clouds=on --sun=13,6,48 --height=60 --pitch=-4` | 1.0 % | 0.025 |
| height150-golden | `--clouds=on --height=150 --sun=19,6,48` | 0.46 % | 0.016 |
| golden | `--clouds=on --sun=19,6,48` | 0.50 % | 0.017 |
| night-fullmoon | `--sun=19,0,52 --yaw=-86.5 --pitch=18` | 0.25 % | 0.010 |

Intended change: far clouds now take the froxels' haze (with their light shafts and mist) instead of the
analytic one, and far ground loses more blue than red. Small, as the mean transmittance is unchanged.
`*-before-vs-after.jpg` are the committed side-by-sides (left before). Fade ball (`--fade-ball`, golden):
6 pixels differ (the ball is a few metres away).
