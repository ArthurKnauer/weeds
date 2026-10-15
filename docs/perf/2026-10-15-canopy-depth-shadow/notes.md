# Canopy shadow from canopy depth (custom `light()`)

Prototype of section 4 of `docs/canopy-shadow-edge.md`, on branch
`canopy-depth-shadow`.

**Change:**
- **No second sun.** `CanopyShadow.DepthShadow` (default on, F7 → Light →
  Sun shadows of the grass → "canopy shadow from depth") hides the canopy
  sun and its caster and gives the whole energy to the `Sun`. The shaders
  get the strength through the global `canopy_sun_shadow` (= `Factor`, 0
  when off or in two-sun mode).
- **Custom `light()`** in `grass.gdshader`, `grass_cards.gdshader` and
  `terrain.gdshader`, through `canopy_light.gdshaderinc`: Godot 4.7's own
  `light_compute` (Burley diffuse, BACKLIGHT, RIM, Schlick-GGX specular,
  anisotropic for the blades), with the sun's attenuation multiplied by
  `1 − canopy_sun_shadow × (1 − grass_sun_through(depth))`.
  - Blades: `depth` = canopy height − height on the blade (`v_depth`, as
    for translucency).
  - Flowers: the same from the grass canopy at the card's root (the card's
    own dry growth stands in for the grass's; both 0.15).
  - Ground: soil sits under the whole canopy (`depth` = canopy height), and
    the far ground stands for the canopy (the mean over its height),
    blended by the ground's `far`.
- No shadow map is involved, so there is no range, no cascade and no edge.
  The fade by distance (`canopy_shadow_start`/`_end`) no longer applies.

## Parity: the hand-written `light()` vs Godot's

Canopy shadow off in both builds (`_enabled = false`), so only the lighting
code differs:

| attempt | mean diff (/255) | max diff | pixels > 1 % |
|---|---|---|---|
| isotropic specular | 0.43 | 236 | 2433 |
| + anisotropy (tangent, binormal, amount as fragment→light varyings) | 0.23 | 159 | 894 |
| **+ D and G not clamped to 1** | **0.001** | **1** | **0** |

Godot's `saturateHalf()` only caps at the fp16 maximum (65504), not at 1.
Clamped, `D` (about 7 at the peak for roughness 0.46) cut the blade glints
to about 70 %. Two dead ends on the way: the specular energy compensation
(Karis' DFG fit, 1.0015 here: no change) and the roughness limiter (off in
both: no change).

## Bench

`--bench=5 --fixed-fps 60 --disable-vsync`, RX 6800 (RADV NAVI21), default
detail, golden hour, two runs each. Before = `a5a6da1` (two suns, one
cascade, range 100 m).

| | frame with grass | grass | canopy shadow | frame without canopy shadow | frame without grass |
|---|---|---|---|---|---|
| before | 2.586 / 2.601 ms | 1.305 / 1.318 ms | 0.187 / 0.187 ms | 2.399 / 2.413 ms | 1.281 / 1.283 ms |
| **after** | **2.394 / 2.389 ms** | **1.211 / 1.209 ms** | 0.004 / −0.004 ms | 2.390 / 2.393 ms | 1.183 / 1.180 ms |

Noise about 0.015 ms (the two runs).

- **The frame is 0.20 ms cheaper**: the second directional light with soft
  shadow filtering in every lit pixel and its shadow pass are gone.
- **The canopy shadow is now free** (within the noise): one `exp` per pixel.
- **The custom `light()` costs nothing measurable.** The frame without the
  canopy shadow is the same in both builds (2.39 vs 2.40 ms).
- The grass and the frame without grass both drop by about 0.1 ms, because
  the second sun lit both of them.

Budget lowered from 1.43 to 1.33 ms (`GrassBench.GrassBudgetMs`).

## Image diff

| view | mean diff (/255) | max diff |
|---|---|---|
| default spawn (`before.png` / `after.png`) | 0.89 | 53 |
| `--yaw=90 --pitch=-8` (`side-*.png`, JPEGs committed) | 3.57 | 70 |
| `--lighting=morning` (`morning-*.png`) | 2.89 | 52 |

Mean brightness of 30-pixel bands, default spawn (row 420 far … 760 near):

| variant | 420 | 460 | 500 | 560 | 640 | 760 |
|---|---|---|---|---|---|---|
| no canopy shadow | 0.493 | 0.280 | 0.237 | 0.206 | 0.183 | 0.158 |
| before (two suns) | 0.492 | 0.276 | 0.231 | 0.201 | 0.173 | 0.143 |
| after (depth) | 0.480 | 0.271 | 0.228 | 0.193 | 0.169 | 0.143 |

The differences are the expected ones:
- **Near blades:** the shadow map gave a lit band with a hard lower edge (the
  sheet at 0.78 × canopy height). The depth shadow fades smoothly down the
  blade. The mean brightness near the camera is the same (0.143).
- **Middle and far, 2 to 8 % darker:** the old sheet sank toward the ground
  between 20 and 100 m and stopped at 105 m. Past that, only the main sun's
  25 % share was shadowed, so far hills were lighter. Now every distance
  gets the full canopy shadow. If the far field reads too dark, `Factor` or
  a distance fade in `canopy_sun()` would tune it.

## Not done

- **Moving:** the edge was a motion artefact. There is no shadow map left
  to make one, but walking through it still needs a look by hand.
- **Tall patches shading shorter neighbours under a low sun** is lost (the
  shadow map did that). The cheap fix: look the canopy height up toward the
  sun instead of at the blade (`docs/canopy-shadow-edge.md`, section 4).
- **Two-sun mode** (`DepthShadow` off) still runs the custom `light()` with
  `canopy_sun_shadow` 0. The caster, cascade and bias rows in F7 only apply
  there. If the depth shadow stays, the second sun, the caster and those
  rows can go.
