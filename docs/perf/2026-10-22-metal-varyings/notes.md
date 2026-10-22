# Grass shader: varyings grouped to fit Metal's 31

## What changed

On Metal (Apple M5, Godot 4.7.2 .NET) `grass.gdshader` failed to compile:
"Too many varyings used in shader (32 used, maximum supported is 31)",
since `v_glint` (0906c38). Both variants failed (pixel dither and MSAA
coverage), and the blades came out as flat blue strips (`before.jpg`).

Each varying takes a whole slot, a `float` as much as a `vec4`. The shader's
own varyings are now grouped by interpolation: the six smooth floats ride in
the spare `w` of the five `vec3`s (`v_depth` stays alone), the two flat floats
share a `flat vec2`. `#define`s keep the old names, so the code that reads
them is unchanged. 32 → 26 slots. The four varyings in
`grass_shading.gdshaderinc` are shared with other shaders and stay as they
are. CLAUDE.md now asks for this grouping in every shader.

## Measurement

The bench measures nothing on Metal: every `--bench=5` timing is 0.000 ms,
before and after (Godot's GPU time and timestamps come back empty;
`docs/todo.md`). So the cost of the grouping is measured as frame time
instead, against the smallest fix that compiles (only the two flat floats
grouped, 31 slots, `minimal-fix.png`), not against the broken shader.

Setup: the normal game at the default spawn, `--fixed-fps 60 --disable-vsync
--print-fps --quit-after 1800 -- --windowed --no-focus-pause`, 1600x900
window, banner shown in all runs. Median of the per-second frame times,
first 3 s left out; runs alternate.

| run | version | frame ms (median) | range |
|---|---|---|---|
| 1 | minimal fix (31 slots) | 27.77 | 27.02–28.57 |
| 2 | grouped (26 slots) | 28.57 | 27.77–28.57 |
| 3 | minimal fix | 29.41 | 28.57–33.33 |
| 4 | grouped | 29.41 | 28.57–30.30 |

Noise: 1.6 ms between two runs of the same version, and the frame time
rises over the four runs (likely heat). The readout is whole frames per
second, so steps are about 0.8 ms at this rate. No difference shows within
that: the grouping is not measurably slower, but this can't resolve less
than about 1 ms. A real GPU timing (the bench on another GPU, or once Metal
timing works) would be the finer check.

## Image

`--fixed-fps 60 -- --windowed --screenshot`, 1600x900.

- `minimal-fix.png` vs `after.png`: 0 of 1 440 000 pixels differ. The
  grouping changes nothing in the image, as expected: each component is
  interpolated on its own, as the separate varyings were.
- `before.png` vs `after.png`: 751 621 pixels differ (max 250 of 255): the
  broken shader's fallback blades against the real grass.

The PNGs stay local (gitignored); `before.jpg` and `after.jpg` are the
committed copies.
