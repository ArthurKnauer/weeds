# Clouds over a floating-origin shift (2026-12-23)

Walking past 1024 m moves the scene back by whole 256 m quanta. The clouds tore on that frame and took over
20 frames to recover, light grid or not.

**Cause.** The reprojection finds a cloud point in the last frame as `prev_view_projection * (p - wind_delta)`.
`prev_view_projections` already carry the shift, but `wind_delta`, the step of the base noise's offset, held it too:
the offsets are scene positions, so the driver moves them by minus the shift. The history was read a whole shift away.

**Fix** (`SunshineClouds3.gd`, "Meadow patch (origin shift)"). `noise_wind_delta()` adds the shift back.

**Second fault, same frame.** The scene draws before the clouds render their shadow map anew, so for one frame the ground
read the last map with the old scene's coordinates: the cloud shadows jumped and came back. `add_origin_shift()` now moves
the published light space along.

## Numbers

RX 6800, 1600x900, `--windowed --background --fixed-fps 60`, a standing player, wind drift and evolution on (the
defaults), shifts of 1024 m. Grey levels of 255.

Sky only (top 600 rows), shift +x, against the frame before the shift:

| frame after the shift | 1 | 2 | 10 |
|---|---|---|---|
| before | 10.82 | 10.43 | 7.37 |
| after | 0.15 | 0.10 | 0.23 |
| after, light grid on | 0.03 | 0.09 | 0.15 |
| after, time stopped (T) | 0.14 | 0.09 | 0.10 |

The slow rise from frame 2 to 10 is the clouds' own drift. With time stopped the image was still again from the 4th
frame on (0.00 between frames); since `2026-12-23-moon-age` the clouds first blend for 48 frames after any change (0.04).

Ground from 250 m up, whole frame, first frame after the shift (0.05 between other frames):

| shift | +x | -x | +z | -z |
|---|---|---|---|---|
| before | 2.73 | 2.78 | 3.36 | 3.58 |
| reprojection fixed | 0.92 | 0.59 | 0.88 | 1.41 |
| shadow map fixed too | 0.21 | 0.21 | 0.21 | 0.21 |

**Left, not the clouds:** 0.64 on that ground view also with `--clouds=none`: fine sparkle toward the sun changes
once and stays changed. Not looked into.

## Tests

Unit: "An origin shift is no wind to the clouds' reprojection" (the driver's offsets, both axes and signs, with and without
wind) and "An origin shift takes the cloud shadow map's light space along"; both failed before. Smoke step `origin`
now watches the sky over four shifts, running and stopped: 9.89 at the first shift before, 0.45 to 0.50 after, as without a
shift; passes with `--volumetric3=light_cache=true` too.

Default pose: 0 pixels differ.

## Images

`no-shift.png`, `shift-frame-before.png`, `shift-frame-after.png` (local). `shift-frame-before-after.jpg`: the frame before
the shift, the first after it, their difference x4; top before the fix, bottom after it. The grass moves with the wind.
