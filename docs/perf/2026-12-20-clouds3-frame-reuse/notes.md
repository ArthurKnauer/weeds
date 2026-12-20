# SunshineClouds3: sturdier frame reuse (Tailfin step 5), 2026-12-20

RX 6800, Linux, Vulkan, Godot 4.8, 1600x900, from eeddf2c.

## What changed

- **Sturdy history** (Meadow patch, `sturdy_history`, on): the resolve reads
  the history with a 5-tap Catmull-Rom filter (negative lobes kept) and only
  where the four central history texels all hold the pixel's surface and
  cloud (`same_cloud_own()`); otherwise that history candidate is dropped.
  Camera cuts (`history_cut_distance` 50 m, `history_cut_angle` 30° in one
  frame) drop the history. Reprojection at the opacity-weighted cloud
  distance was upstream's already.
- **Interlace weight** (Meadow patch, `max_interlaced_weight` 0.2): a freshly
  traced texel went into the history with `current_frame_weight × interlace`,
  0.8 at Eighth: each trace popped at cloud edges in motion. That was the
  cheap setting's flicker. Capped at 0.2, which is the default (Half) as it
  was.
- `--turn=<deg/s>` (PlayerController): turns the camera steadily, for
  motion measurements.

## Bench (`--bench=5 --bench-quick`, frame without grass, ms)

| | before | after |
|---|---|---|
| default (`--clouds=volumetric3`) | 3.311 / 3.317 | 3.348 / 3.339 |
| cheap (`interlace=8,raymarch_resolution=4`) | 2.500 / 2.501 | 2.510 / 2.516 |
| none | 1.096 / 1.098 | 1.095 |

Noise ≤ 0.009. Sturdy history +0.03 ms on the default, +0.013 cheap. The
cheap setting saves 0.83 ms against the default. Grass within budget
(exit 0), no shader errors.

## Motion (`--write-movie`, 130 frames, `--turn=20`, evening)

`motion_noise.py`: each frame minus the previous one warped by the known
turn (1/3° per frame, vfov 72°), mean |difference| in grey levels, frames
70–128, columns 60–1540. It leaves what is not camera motion: flicker,
pops, smearing (plus the motes and slow wind drift). Sharpness = mean
absolute neighbour difference over the cloud rows.

| | clouds (rows 110–250) | horizon (250–335) | sharpness |
|---|---|---|---|
| default, before | 0.326 | 0.407 | 1.479 |
| default, after | 0.326 | 0.413 | 1.513 |
| cheap, before | 0.357 | 0.579 | 1.453 |
| cheap, weight cap only | 0.319 | 0.404 | 1.369 |
| cheap, after (cap + sturdy) | 0.329 | 0.408 | 1.434 |

The plain second-difference measure (step 1's) is confounded by the pan; it
rewards blur. `motion-residual-x16-cheap-*.png` show the pops before (block
dots along cloud edges and the horizon) and their absence after.
`motion-*-before/after` are crops of frame 128.

## Still images

Before = the off switches (`sturdy_history=false,max_interlaced_weight=1`),
which match the old code (a movie frame differed by 34 px, the banner
countdown). `magick compare -metric AE`: evening 161, dusk 310, noon 116,
cheap evening 3527 px (of 1.44 M); evening with 2 % fuzz 49. Still images
don't move the history, so this is as expected.

## Judgement

The cheap setting is now as steady in a turn as the default; it stays
softer (a quarter of the pixels traced at a quarter resolution). Sturdy
history makes motion a little sharper for +0.03 ms. Camera cuts are not
verified by a run (no automated teleport); a floating-origin shift larger
than 50 m in one frame would also drop the history once.

## Fix: origin shifts are no camera cut

The floating origin moves the scene by up to ~1024 m in one frame, which
the 50 m cut test took for a teleport. Now `scripts/VolumetricClouds3.cs`
passes each `WorldOrigin.Shifted` to the effect (`add_origin_shift`), and
on its next render each viewport moves its history into the new scene
coordinates first: last camera origin minus the shift, and every
`prev_view_projections` entry times a translation by +shift (a point now at
p was at p + shift), so the reprojection also stays right across the shift.

Verified in a run with temporary prints (removed): walking 6 m per frame
across a 1024 m shift logged `shift (1024, 0, 0) moved 6.0` and no cut;
G-teleport (100 m, turn 180°) logged a cut (moved 100.07, turned 180).
Shader untouched, so no bench. Unit tests 123/123.
