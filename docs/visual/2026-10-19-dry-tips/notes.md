# Dry tips and paler tallest blades (2026-10-19)

Two colour variations, both off by default, tuned in F7 → Colour → "Dry blades".

- **Dry tips** (`grass.gdshader`, pixel shader): a random `dry_tip_share` of
  the blades turn to the palette's dry colour from `dry_tip_start` ± 0.12 of
  their height, over `dry_tip_blend`, with strength `dry_tips`. They fade out
  with the distance filter (`v_far`), so the far ground needs no matching tint.
  Not drawn in the blade shading views (P).
- **Tallest blades paler** (`grass_blade.gdshaderinc`, compute pass): a blade
  standing `tall_dry_from` × its canopy height or more gets up to `tall_dry`
  of extra dryness in its tip colour (full at 0.35 above that).

The pack was full, so the per-blade random for the dry tips (`GrassBlade.roll`,
from the seed's randoms) shares `custom.a` with `dither_keep`:
`dither_keep + 2 × floor(roll × 256)`. Float32 keeps `dither_keep` to ~3e-5.

## Bench (RX 6800, `--bench=5`, defaults: both off)

| run | grass (ms) | frame with grass (ms) |
|-----|-----------:|----------------------:|
| before 1 | 0.663 | 2.069 |
| before 2 | 0.639 | 2.091 |
| after 1  | 0.678 | 2.085 |
| after 2  | 0.652 | 2.105 |

Noise between runs ~0.025 ms this session; no change beyond it (budget 0.70 OK).
Compute 0.071 ms before and after. Not benched with the effects on: tall_dry is
a smoothstep per blade in the compute pass, the dry tips a few ALU per pixel.

## Image diff

`default-before.png` vs `default-after.png`: 5 pixels of 2 M differ, by 1/255
at most. That is the `dither_keep` rounding from sharing `custom.a`: a few
dithered pixels of fading blades flip, and their specular (× `dither_keep`)
moves by a bit.

`default-on.jpg`: the default view with `dry_tips` 0.8 and `tall_dry` 0.7
(temporarily as defaults). `panel.jpg`: the new section in the Colour tab.

Unit tests: 96 passed (the compute passes compile from the changed include).
