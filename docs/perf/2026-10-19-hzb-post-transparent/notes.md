# HZB after the transparent pass: no extra MSAA depth resolve

Follow-up to `docs/perf/2026-10-19-hzb-probe`. With MSAA, occlusion culling
cost ~0.10 ms more than it saved in open views, and that was blamed on "the"
MSAA depth resolve. The todo item was to check in Godot's source whether the
forward renderer can resolve depth inside the render pass.

## What Godot 4.7.2 does (`render_forward_clustered.cpp`, `_render_scene`)

- **No in-pass depth resolve in Forward+.** `resolve_depth` is a compute
  pass (`effects/resolve.cpp`, `shaders/effects/resolve.glsl`,
  `MODE_RESOLVE_DEPTH`: the mean of the samples). Only the mobile renderer
  uses a render-pass depth resolve attachment (`depth_resolve_attachment`,
  `SUPPORTS_FRAMEBUFFER_DEPTH_RESOLVE`). A compositor effect can't change
  that.
- **With MSAA, Forward+ resolves color and depth at the end of every frame**
  (the "Resolve" block after the alpha pass, ~L2436), unconditionally, and
  then runs the `POST_TRANSPARENT` effects (~L2458).
- **A `POST_OPAQUE` effect with `AccessResolvedDepth` adds two more
  resolves:** one right after the depth prepass (`finish_depth` includes
  `ce_post_opaque_resolved_depth`, ~L2139) and one after the opaque pass
  (~L2263). Those two were the 0.10 ms.

## The change

`HzbEffect` runs at `PostTransparent` instead of `PostOpaque` and reads the
depth Godot resolves there anyway. The pyramid is for the next frame's
culling, so building it at the end of the frame loses nothing. The depth it
reads is the same: the grass's depth comes from its prepass
(`depth_prepass_alpha`), and blades culled at the spawn are 23 077 before
and after.

## Bench (`--bench=5`, RX 6800, MSAA 2× = project default, spawn)

Frame ms with grass ("with grass"), and the grass cost line. Two runs each.

| run | frame | without grass | grass |
|---|---|---|---|
| occlusion off | 2.101 / 2.092 | 1.409 / 1.412 | 0.692 / 0.680 |
| occlusion on, `PostOpaque` (before) | 2.212 / 2.189 | 1.452 / 1.451 | 0.760 / 0.738 |
| occlusion on, `PostTransparent` (after) | 2.068 / 2.065 | 1.409 / 1.405 | 0.659 / 0.660 |

The effect stays attached in the bench's "without grass" step, so the
frame is the honest number: occlusion went from +0.10 ms of frame to
−0.03 ms at the spawn. "Without grass" is back to the occlusion-off value,
so no resolve is left. Noise ~0.01 ms. Pyramid build 0.028–0.029 ms.

Without MSAA (`--msaa=off`, after): 1.636 / 1.637 off, 1.628 / 1.646 on
(the second run noisy); unchanged from before, as expected.

Other poses, MSAA 2×, after (one run each):

| pose | `--pos`, `--yaw` | hidden | frame off → on | grass off → on |
|---|---|---|---|---|
| spawn | – | 23 k | 2.096 → 2.066 (−0.030) | 0.686 → 0.660 |
| median | 1824,-1220, 114 | 51 k | 2.070 → 1.976 (−0.094) | 0.769 → 0.674 |
| 75th percentile | -1358,-232, 158 | 46 k | 2.075 → 1.997 (−0.078) | 0.737 → 0.659 |
| crest | -1590,96, 308 | 75 k | 2.102 → 1.945 (−0.157) | 0.854 → 0.696 |
| large rock (`--preset=large-rocks`, `--pos=-2.2,-12.2 --yaw=0 --pitch=-13`) | | 108 k | 1.718 → 1.400 (−0.318) | 0.519 → 0.201 |

With MSAA it now wins at every pose measured.

## Screenshots (`--occlusion`)

`spawn-before.png` / `spawn-after.png` and `large-rock-before.png` /
`large-rock-after.png`: 0 pixels differ (`magick compare -metric AE`).
Every screenshot run crashed at exit (segfault / abort after writing the
image), with the old code as well as the new.
