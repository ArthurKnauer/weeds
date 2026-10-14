# Variable-rate shading: toggle, measured, off by default

**Change:** research doc G6. `ShadingRate` (new node) sets the 3D view's
variable-rate shading from a one-colour rate image. The GPU runs the pixel
shader once per block of pixels, while coverage and depth stay per sample.
Modes, in the Esc menu (Debug → Variable-rate shading) or with `-- --vrs=`:
Off (the default), 2×1, 1×2 or 2×2 everywhere, and 2×2 only while the camera
turns faster than 90°/s, when the motion blur smears the image anyway. Godot
applies one rate image to everything in the view; it has no per-material
rate.

**Rate colours differ from the documentation** (Godot 4.7.2, RADV, RX 6800).
The documented 2× value, 85, still shades every pixel. From 128 up the rate
is 2×. So 2×2 is `#aaaa00`, not `#555500`. RDNA2 supports at most 2×2, and
"4×4" gives the same as 2×2.

**Bench** (`--bench=5`, two runs, default spawn, grass at 0.7 m / 70 per m²):

| mode | frame with grass | frame without grass | grass |
|---|---|---|---|
| off | 2.772 / 2.776 ms | 1.204 / 1.207 ms | 1.568 / 1.569 ms |
| 2×1 | 2.560 / 2.568 ms | 0.939 / 0.941 ms | 1.621 / 1.627 ms |
| 1×2 | 2.538 / 2.546 ms | 0.978 / 0.980 ms | 1.560 / 1.566 ms |
| 2×2 | 2.423 / 2.437 ms | 0.841 / 0.844 ms | 1.582 / 1.593 ms |

- **2×2 saves 0.34 ms (12 %) of the frame.** The saving is in the sky, the
  clouds and the ground, not the grass.
- **The grass gains nothing:** a blade is only a few pixels wide and rarely
  fills a whole block, so there is little shading to share.

**Look** (`modes-off-2x1-1x2-2x2.png`: sky on top, near grass below; off,
2×1, 1×2, 2×2 from left to right):
- **Sky:** clouds slightly softer. Barely visible.
- **Grass:** thin, bright blades show stair steps along their highlights at
  2×1 and 1×2, and look blurrier at 2×2.

| mode | pixels changed | > 8/255 | mean |
|---|---|---|---|
| 2×1 | 827 k | 147 k | 2.0/255 |
| 1×2 | 809 k | 99 k | 1.7/255 |
| 2×2 | 902 k | 190 k | 2.6/255 |

**Artifact:** the flower cards leave single black pixels (29 at 2×2, 8 at 2×1
or 1×2; `2x2-black-pixels-at-flowers.png`). These are not NaNs from the
shader (a NaN check in the card shader found none) and not alpha-to-coverage
(removing it changed nothing). Most likely the depth prepass and the colour
pass disagree about which coarse pixels an alpha-tested card covers, and a
pixel with the card's depth but no colour stays black. That is engine
behaviour.

**Verdict:** off by default. Coarse rates cost visible quality in the grass
and break the flowers, for savings that come from the sky and ground. "2×2
while turning" hides the loss behind the motion blur, but only saves anything
during turns. It isn't measured here, because the bench camera stands still.

## Follow-up: sky only

How much of the saving could the sky alone give, without touching the grass?

| variant | frame with grass | saving | look |
|---|---|---|---|
| off | 2.774 ms | – | – |
| 2×2 only above the default view's horizon (top 6–7 of 16 tile rows) | 2.67 ms | −0.10 ms | clouds slightly softer, no black pixels |
| Godot's half-resolution sky pass (`use_half_res_pass`; full resolution kept only for the sun disk and the ground fade) | 2.724 ms | −0.05 ms | clouds clearly blurrier (`half-res-sky-clouds-full-vs-half.png`) |

The sky is not the expensive part: most of the 0.34 ms that 2×2 saves
everywhere comes from the ground and grass areas, where coarse shading
shows. A per-frame rate image from the depth buffer (coarse in sky tiles,
built by a CompositorEffect) would win about 0.1 ms. Neither variant was
kept.
