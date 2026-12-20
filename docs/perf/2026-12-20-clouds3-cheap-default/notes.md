# SunshineClouds3: `interlace=8,raymarch_resolution=4` as our default

**Rejected by the user: too soft** ("much worse than the detailed clouds before"). The default is back
to `interlace=2,raymarch_resolution=2`; see `../2026-12-20-clouds3-more-detail/notes.md`.

Change: `OurDefaults` in `scripts/VolumetricClouds3.cs` sets `interlace` 8 and
`raymarch_resolution` 4 (addon: 2 / 2). This is the cheap setting that sturdy history and
`max_interlaced_weight` made steady in motion (`../2026-12-20-clouds3-frame-reuse/notes.md`). The old
default: `--volumetric3=interlace=2,raymarch_resolution=2`.

Setup: RX 6800, Godot 4.8, `--bench=5 --bench-quick`, frame without grass, GPU median ms.

| clouds | before | after |
|---|---|---|
| none | 1.096 / 1.096 | 1.097 (rerun on an idle GPU; the first after runs, 1.742/1.849, had the GPU loaded by other programs) |
| volumetric3 | 3.354 / 3.334 | 2.516 / 2.515 (−0.83 ms; idle GPU rerun) |

The after runs were made while another program held the GPU at 99 % busy (`gpu_busy_percent`;
Firefox was the main other gfx client). `none` alone rose 0.65-0.75 ms, so they cannot be used.
**To re-measure on an idle GPU.** Expected from the frame-reuse step's runs of the same setting:
3.344 → 2.513 (−0.83 ms).

Image diff (`magick compare -metric AE`, still frames):

| view | AE px | RMSE | AE at fuzz 3 % |
|---|---|---|---|
| evening | 10896 | 1.38 % | 1582 |
| dusk | 7767 | 1.62 % | 2628 |
| noon | 4761 | 1.13 % | 1553 |

This change is meant to alter the image: the march traces a quarter as many pixels, so the clouds
are a little softer. The differences sit at the cloud edges and the bright rims, along the horizon
band, and (very faint) in the sun shafts over the grass, which follow the clouds' occlusion. There is
no change in brightness or shape you can see side by side.
