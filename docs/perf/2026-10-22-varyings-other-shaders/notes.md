# Varyings grouped in the cards, terrain and shared shading include

## What changed

The rest of the shaders now follow CLAUDE.md's "Shader varyings: group them"
rule, the way `grass.gdshader` did in `2026-10-22-metal-varyings`. They
already compiled, so this is to follow the rule and leave room below Metal's
31, not a fix. `#define`s keep the old names.

| shader | own varyings | after |
|---|---|---|
| `grass_cards.gdshader` (flowers) | 12 | 6: the six floats ride in the spare `w` of the six `vec3`s |
| `terrain.gdshader` | 7 | 3: `v_world_xz` + `v_scene_xz` share a `vec4`; `v_sun_through`, `v_rim`, `v_f0`, `v_relief_sun` share `v_light`; `v_glint` alone |
| `grass_shading.gdshaderinc` | 4 | 3: `v_light`'s rim, f0 and anisotropy ride in the spare `w` of `v_aniso_tangent`, `v_aniso_binormal`, `v_plant_normal` |

So `grass_cards` drops 7 slots (6 own + 1 from the include), `terrain` 4 and
`grass.gdshader` 1 (26 → 25).

Found along the way:

- **Varyings passed from `fragment()` to `light()` count too.** Godot checks
  the limit when it parses the shader, not by what Metal interpolates. 30
  dummy floats written in `fragment()` and read in `light()` made
  `terrain.gdshader` fail at the 8th: "Too many varyings used in shader (32
  used, maximum supported is 31)". So terrain used 24 slots before (20 now),
  and the include's and terrain's light() varyings are worth grouping.
- **A `fragment()` varying can't share a vector with a `vertex()` one.**
  Terrain's five fragment floats can't go into the `xz` `vec4`, so one is
  left alone (a `vec3` + `vec2` would also be two slots). The comment beside
  `v_glint` says so.
- **A grouped varying can't be read back in `vertex()`.** `grass_cards`
  read `v_edge_visibility` and `v_tip_color` again in `vertex()`; grouped,
  Godot refused it ("'v_meadow_edge_visibility' cannot be used within the
  'vertex' processor function") and the shader failed to compile. `vertex()`
  now keeps the two values in locals (`edge_visibility`, `tip_color`) and
  writes the varyings from them. `grass.gdshader` never read its varyings in
  `vertex()`, which is why it didn't run into this.
- **`v_light` in the include couldn't keep its name.** A swizzle can't span
  three vectors, so its parts are now `v_light_rim`, `v_light_f0` and
  `v_light_anisotropy`; the macros in the include and the one write in
  `grass.gdshader` (`v_light.z = ANISOTROPY` → `v_light_anisotropy = ...`)
  changed with them. `grass_canopy.gdshaderinc` only mentions the include in a
  comment: it uses none of these.

## Measurement

**Bench:** `dotnet build`, then `--fixed-fps 60 --disable-vsync -- --windowed
--bench=5`, twice before and twice after. Every timing reads 0.000 ms on
Metal (no GPU timing, `docs/todo.md`), so it measures nothing here. All four
outputs are the same apart from ±13 blades drawn. There are no SHADER ERROR
lines after the fix above (the first after run had the `grass_cards` error).

**Frame time** as the coarse cost check instead, as in
`2026-10-22-metal-varyings`: the normal game at the default spawn,
`--fixed-fps 60 --disable-vsync --print-fps --quit-after 1800 -- --windowed
--no-focus-pause`, 1600x900, banner shown. The old and new shaders were
swapped in alternately (`git show HEAD:` copies). Median of the per-second
frame times, first 3 s left out.

| run | version | frame ms (median) | range |
|---|---|---|---|
| 1 | before | 27.77 | 27.02–28.57 |
| 2 | after | 28.57 | 28.57–31.25 |
| 3 | before | 30.30 | 28.57–33.33 |
| 4 | after | 30.30 | 28.57–32.25 |

Noise: 2.5 ms between the two before runs, and the time rises over the
runs (likely heat), as last time. No difference shows within that; the
readout can't resolve less than about 1 ms.

All four runs also logged "Tried capturing more timestamps than the
configured maximum (256)" 150 times, before and after alike. That is
unrelated to this change.

## Image

`--fixed-fps 60 -- --windowed --screenshot`, 1600x900, diffed with
CoreGraphics (max channel difference per pixel):

| view | flags | differing pixels |
|---|---|---|
| `spawn` | default spawn | 0 of 1 440 000 |
| `down` | `--pitch=-35` (near blades and ground) | 0 of 1 440 000 |
| `flowers` | `--preset=blade-debug --pitch=-15` (0.1 blades/m²: flowers and bare terrain with glints) | 0 of 1 440 000 |
| `glints` | `--pos=96.5,87.9 --yaw=344 --pitch=0` (far terrain) | 0 of 1 440 000 |

As a check that the diff can see anything, `spawn-before` vs `down-before`
gives 1 439 773 differing pixels.

The PNGs stay local (gitignored); `flowers-after.jpg` is the committed copy
of the view with the most flowers and terrain.
