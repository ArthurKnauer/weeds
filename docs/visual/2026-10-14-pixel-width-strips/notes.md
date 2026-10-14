# Pixel-width strips: tried, not applied

**Tried:** research doc G5, Jahrmann & Wimmer's width correction. A blade
narrower on screen than 1 px became a strip of even width and the same area
(its taper blended to the profile's mean, `1 / (blade_taper + 1)`). Above
3 px it stayed untouched, with a blend in between. The idea is that far
blades should not end in sub-pixel tips that flicker. The shader change is
in `strips.patch`.

Two findings while building it:
- **Pixel width:** the vertex shader can measure it as
  `width · |PROJECTION_MATRIX[1][1]| · VIEWPORT_SIZE.y / 2 / view depth`.
- **`abs` is needed:** the Vulkan projection flips y, so `[1][1]` is
  negative. Without `abs` every blade became a strip.

**Result:** not applied, because it doesn't help here.

- **Still image** (`before.png` / `after.png`, `crops.png`: near on top, horizon
  at 3× below): 108 k pixels changed, mean 0.38/255, all in the far field.
  It looks the same.
- **Flicker:** I recorded 20 frames (240–259, Movie Maker, `--fixed-fps 60`)
  and compared consecutive frames in the far band (rows 395–470). Wind
  motion is part of the number, but it is the same in every run.

  | build | mean change | pixels changing > 32/255 per frame |
  |---|---|---|
  | before view thickening | 5.33 | 3 414 |
  | view thickening | 1.81 | 131 |
  | + tufts | 1.87 | 178 |
  | + strips | 1.95 | 222 |

  View-space thickening already removed nearly all the far flicker. The
  strips add a little: their wider tips move more pixels as the wind sways
  them.
- **Cost:** grass 1.042 → 1.062 ms.
