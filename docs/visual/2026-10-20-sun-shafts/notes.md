# Sun shafts (screen-space light rays), 2026-10-20

`SunShafts.cs` / `SunShaftsEffect.cs`, shaders `sun_shafts_emission.glsl`,
`sun_shafts_gather.glsl`, `sun_shafts_composite.glsl`. Off by default
(Esc → Graphics → Sun shafts, F7 → Image → Sun shafts, `-- --sun-shafts=on`).

## How it works

A compositor effect after the transparent pass, first in the camera's list
(before the motion blur), on the HDR image before glow and tonemapping:

1. **Emission** (compute, half resolution): each texel averages its 2×2
   pixels, keeping only sky pixels (depth 0, reverse Z) and only their
   luminance above `Threshold` (capped at `MaxEmission`), weighted by
   `cos(angle to the sun)^k`, half at `GlowDegrees`. Ground, boulders and
   grass are the occluders however bright they are lit; clouds hide the sun
   because the sky shader darkens it behind them.
2. **Gather** (compute, half resolution): `Samples` taps along the line to
   the sun's screen position, covering `Reach` of the way, each tap weighing
   `Decay` times less, normalised by the weights and scaled by `Strength`. A
   fixed per-texel offset (interleaved gradient noise) turns banding into
   grain; it doesn't change over time.
3. **Composite** (raster, full resolution): bilinear upsample, added by the
   blend state (one + one, alpha kept).

The strength fades with the sun's elevation (full below 20°, gone above 45°:
golden hour ≈ 13° full, morning ≈ 37° about a quarter) and as the sun
leaves the screen (gone half a screen width outside). With the sun behind
the camera the effect is disabled, so Godot doesn't call it.

Tuning found on the way (pose below): without the angle weight, a threshold
of 0.6 let the whole lavender sky emit, which added an even haze over the
grass instead of rays. Strength 1 with the weight read as glare; 0.35 with
8° keeps visible rays through the cloud gaps without washing out the grass.

## Bench

`--fixed-fps 60 --disable-vsync -- --bench=5`, RX 6800, 1080p, default
spawn (the sun is ahead and on screen there). The new bench step switches
the shafts the other way (on, since they are off by default).

| | run 1 | run 2 |
|---|---|---|
| frame before the change (grass on) | 2.058 | 2.087 |
| frame after the change (grass on, shafts off) | 2.092 | 2.088 |
| grass before / after | 0.647 / 0.641 | 0.636 / 0.637 |
| **sun shafts** | **0.141** | **0.141** |
| frame with the shafts | 2.233 | 2.229 |

Noise: ~0.03 ms between runs on the whole frame, 0.000 on the shafts step.
Grass budget (0.70 ms): OK.

## Images

- `default-before.png` / `default-after.png`: default spawn, old and new
  code, shafts off: **identical** (AE 0).
- `sun-off.png` / `sun-on.png` (`--yaw=-28 --pitch=8`, toward the golden-hour
  sun): RMSE 0.028. `sun-diff-x4.jpg` is the difference ×4: the light around
  the sun, rays from the cloud gaps (upper left), and the added light over
  the grass. JPEGs of both are committed (`sun-off.jpg`, `sun-on.jpg`).

How the rays look while moving is left to the eye (toggle in Esc →
Graphics); try crouching (Ctrl) toward the sun so grass tips stand in front of it.
