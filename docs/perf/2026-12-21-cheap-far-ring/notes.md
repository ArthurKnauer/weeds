# Cheaper far terrain ring (2026-12-21)

RX 6800, Linux/Vulkan, 1600x900, `--bench=5 --bench-steps=ring` (the ring's
cost: frame with it minus without), two runs each.

## Pixel or vertex?

At `--height=40`: render scale 1.0 -> 0.113 ms, 1.5 (2.25x pixels) ->
0.178 ms (render scale cannot go below 1 from the command line). The ring
costs 0.018 ms at spawn, where it covers few pixels with the same vertices,
so vertex work is at most ~0.02 ms: pixel-bound. Ablations at fly150
(0.287 ms after step 1): an empty ring fragment 0.091 ms (raster, prepass,
engine lighting); glints 0.026, relief slope 0.045, relief sun shadow 0.006,
mottle 0.018, gust 0.009, haze ~0, cloud shadow ~0. The rest is spread.

## Change

`instance uniform bool far_ring` in `shaders/terrain.gdshader`, set on the
ring by `scripts/Terrain.cs` (same shader and material, so the tuning
uniforms stay shared). The ring lies past 600 m, beyond `blend_end` (40 m),
so `far` is 1 there. On it the shader skips:
- the near ground's detail layers (2 detail + 2 detail-normal fetches, mask
  noise, soil/moss/thatch colour): no visible effect, `far` = 1;
- glints (sub-pixel sparkle at 600 m+);
- the far relief's slope (4 anisotropic fetches); the relief's cavity tint
  and its sun shadow stay.
Kept: base colour, mottle, gust sheen, cloud shadow, lighting, fuzz, haze.

## Cost (ms, ring step)

| pose | before (run 1 / 2) | after (run 1 / 2) |
|---|---|---|
| spawn | 0.017 / 0.018 | 0.018 / 0.017 |
| fly40 (`--height=40 --pitch=-8`) | 0.118 / 0.118 | 0.076 / 0.077 |
| fly150 (`--height=150 --pitch=-15`) | 0.312 / 0.311 | 0.204 / 0.204 |

Noise ~0.001 ms. Frame without the ring unchanged (1.53-1.61 ms). Grass
budget (`--bench-quick`): grass 0.457 ms <= 0.53, OK, unchanged (terrain
change only). No shader errors.

## Image diff (before vs after)

- spawn: identical (0 pixels).
- fly40: 27 pixels differ, max 6/255 (PSNR 70.6 dB).
- fly150: 336 pixels differ, max 11/255 (PSNR 58.1 dB).

The differing pixels are the dropped far glints and the slope shading of the
relief; no seam at the grid/ring line (the grid draws unchanged).
