# Forward-scattering glow toward the sun

**Change:** light through the plants gets brighter when the viewer looks
toward the light, a forward-scattering lobe (GodotGrass, EricHu33):

```
glow = 1 + forward_scatter × max(−v·l, 0)^forward_scatter_power
```

`canopy_forward_scatter` in `grass_canopy.gdshaderinc` multiplies
`grass_transmission` (blades and flower cards, `grass_shading.gdshaderinc`)
and the far ground's `BACKLIGHT` (`terrain.gdshader` `light()`), so there is
no seam where the blades end. It only scales the existing light through the
back side: 0 on the lit side, and the canopy attenuation already keeps the
roots dark. Two new canopy globals in `project.godot`, `forward_scatter` 0
(off) and `forward_scatter_power` 8, F7 → Light → "Blade surface".

## Bench

`--bench=5`, `--fixed-fps 60 --disable-vsync`, RX 6800, glow off (the cost is
the same on: `pow` runs either way).

| | grass | frame with grass | frame without grass |
|---|---|---|---|
| before (2 runs) | 0.665 / 0.666 | 2.077 / 2.078 | 1.412 / 1.412 |
| after (2 runs) | 0.671 / 0.671 | 2.086 / 2.088 | 1.415 / 1.417 |

About +0.005 ms on the grass and +0.004 ms on the terrain; noise between
runs ≤ 0.002 ms. Budget 0.70 ms: OK.

## Images

Golden hour, spawn. `horizon`: `--yaw=-28 --pitch=-8` (toward the sun);
`toward-sun`: `--yaw=-28 --pitch=-35`; `spawn`: default pose.

- before / after (glow off): identical, 0 pixels differ in all three.
- `*-glow2.png`: `forward_scatter` 2, power 8 (a trial value, not the
  default). Mean grey of rows 400–700 at `horizon`: 0.461 → 0.496 (+7.5 %),
  rows 650–950: 0.363 → 0.373; the sky is unchanged. At `toward-sun` the
  near grass (looking down, 35° off the sun) barely changes, the far rows
  0.466 → 0.509. No brightness step where the blades end.

To tune by eye in F7.

## Tuned defaults (by eye, in the grass toward the sun)

`forward_scatter` 3 (power 8), with the light through the blades and the
highlights retuned around it: `Mat_grass` `translucency` 1.0 → 0.33,
`blade_specular` 0.2 → 0.15, and `Env_main` `glow_blend_mode` additive →
soft light (2). `horizon-tuned.jpg` (committed): `--yaw=-28 --pitch=-8`.
Bench: grass 0.668 ms, budget OK.
