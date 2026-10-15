# Light through the blades: same hue from both sides of the sun

**Problem:** grass looked yellow with the sun behind the viewer and
blue-green looking toward the sun. Each blade's shading normal is flipped
toward the viewer (correct for a double-sided surface), so looking toward the
sun you see the faces turned away from it. Those got almost no sun:

- Godot's `BACKLIGHT` adds a flat `1/π × backlight`, regardless of the sun
  angle;
- the backlight was `translucency (0.55, 0.65, 0.25) × albedo × 2.5`, and
  Godot multiplies by the albedo again: a dark green squared;
- it was dimmed by the canopy twice (`canopy_sun` in the attenuation, then
  `sun_through` again).

So the blue sky ambient (zenith 0.16, 0.38, 0.78) lit those faces, while the
warm sun (1, 0.84, 0.64) lit the others. With every blade grey (albedo 0.4),
the faces away from the sun came out blue (saturation 0.25), the sunlit ones
neutral (0.03). Turning off fuzz, rim, specular or backlight, or making
`translucency` grey, moved the hue by 2–4° at most; turning off the sky
ambient brought the shaded side to the sunlit side's hue (63.5° vs 64°).

**Change:** the plants' light() replaces Godot's backlight with light through
the blade, Lambert on the side away from the sun by the plant's own normal
(`grass_transmission` in `grass_shading.gdshaderinc`):

```
transmitted = sun × attenuation × max(−n_plant·l, 0) / π × translucency
```

and Godot multiplies by the albedo as for the lit side. A blade is now lit
from either side by how it faces the sun, about as real grass, which transmits
about as much as it reflects. `translucency` is now relative to the lit side,
default white (the scene overrides of the old tint are gone). The flowers
use the same path; a material map's transmission colour is divided by the
albedo. Removed `GrassLight.sun_through`, which only the backlight used. The
flower shader hit Godot's 32 varyings, so `v_rim`, `v_f0` and `v_anisotropy`
are packed into one `v_light`.

## Images

Spawn, `--yaw=-28 --pitch=-35` (toward the golden-hour sun) and
`--yaw=152 --pitch=-35` (sun behind), `--fixed-fps 60`.
`comparison.jpg`: top toward the sun, bottom sun behind; left before, right after.

Rows 150–800 (the near grass), mean colour; "bright" is the brightest 30 %
(the lit tips):

| | toward sun | sun behind | hue gap |
|---|---|---|---|
| before, all | hue 94.4°, luma 0.186 | hue 67.9°, luma 0.300 | **26.6°** |
| before, bright | hue 87.9°, luma 0.313 | hue 63.9°, luma 0.470 | **24.0°** |
| after, all | hue 73.2°, luma 0.278 | hue 66.5°, luma 0.297 | **6.6°** |
| after, bright | hue 67.7°, luma 0.437 | hue 62.3°, luma 0.454 | **5.4°** |

Light alone (every blade albedo 0.4, a temporary shader edit):

| | toward sun | sun behind |
|---|---|---|
| before | blue, saturation 0.25, luma 0.320 | neutral, 0.03, luma 0.461 |
| after | neutral, 0.05, luma 0.441 | neutral, 0.04, luma 0.459 |

**Diff:**
- **Toward the sun:** 86 % of pixels differ, mean 20/255. This is the intended
  change; the far band (rows 0–150) is brighter, luma 0.301 → 0.417.
- **Sun behind:** 36 % differ, mean 1.9/255. Faces partly turned away from
  the sun lost the old flat backlight.

## Bench

`--bench=5`, `--fixed-fps 60 --disable-vsync`, RX 6800, two runs each:

| | grass (ms) | frame with grass | without grass |
|---|---|---|---|
| before | 1.208 / 1.209 | 2.389 / 2.390 | 1.181 |
| after | 1.216 / 1.214 | 2.398 / 2.396 | 1.182 |

+0.007 ms (noise ±0.001), budget 1.33 ms: OK. No shader errors.
