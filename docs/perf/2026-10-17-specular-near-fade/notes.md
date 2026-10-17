# Specular fades in with the near-boost dither

**Problem:** the blades the near density boost adds dither in between
`near_fade_start` and `near_fade_end` (5 to 7.5 m). A blade catching the sun
glinted at full strength from its first few dithered pixels, so the fade-in
was obvious.

**Change:** `s.specular *= v_dither_keep` in `grass.gdshader`. Godot's f0 is
0.16 × SPECULAR², so the glint fades in with about the square of the dither
share. Fuzz and rim are unchanged.

## Bench

`dotnet build; godot --path . --fixed-fps 60 --disable-vsync -- --bench=5`,
RX 6800, default settings.

| GPU median, ms   | before        | after         |
|------------------|---------------|---------------|
| grass            | 0.652 / 0.659 | 0.653 / 0.672 |
| frame with grass | 2.066 / 2.068 | 2.064 / 2.083 |

Noise this session ~0.02 ms (the GPU drifts). No measurable cost, no shader
errors.

## Image diff

`before.png` / `after.png` at the default spawn: 0.04 % of pixels differ by
more than 1 % (max 47/255, mean 0.004/255). All of them lie in a band across
the screen at the near-fade distance, on blades still dithering in. The
rest is identical.
