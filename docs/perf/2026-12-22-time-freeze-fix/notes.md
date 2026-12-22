# Time freeze: clouds hold their history (2026-12-22)

Smoke step `time` failed: with T (engine time scale 0) consecutive frames still differed by 0.21
(0.48-1.0 with a running day before T), and waiting did not settle it.

**Cause.** The clouds (SunshineClouds3) trace every frame with a new per-pixel jitter and interlace
subset (`params.frame`) and blend it into a temporal history (weight 0.1 / interlace). That is a
running estimate that never stops changing, so a frozen world never gave identical frames (the
sun shafts follow the clouds' image, hence the diff there too). Hiding the clouds gave 0.000.

**Fix.** While time stands still and nothing in the frame's params or layers changed since the last
frame (camera, light, settings), `SunshineClouds3.gd` sends a negative frame weight and the resolve
keeps the history as it is (`SunshineClouds3Resolve.glsl`, after the reconstruction, so the frame
costs the same). Moving the camera or changing a setting while frozen renders as before. The MSAA
far pass (silhouette pixels) is not held: 0.001 remains.

Two smoke test fixes, legitimate change rather than a bug: after T it waits 64 frames for the
clouds' panorama (blended between renders 32 frames apart) to catch up with the sun's last step, and
it waits for a weather/preset blend to end first (it runs on real time by design, frozen or not:
after the `lighting` step it was still blending).

## Bench (`--bench=5 --bench-quick`, RX 6800, GPU median ms; the bench stops time, so the hold is active)

| | with grass | without | grass |
|---|---|---|---|
| before, run 1 | 1.660 | 1.186 | 0.473 |
| before, run 2 | 1.661 | 1.185 | 0.476 |
| after, run 1 | 1.660 | 1.182 | 0.478 |
| after, run 2 | 1.664 | 1.186 | 0.477 |

Noise ~0.004 ms; no change. Budget 0.52 ms: OK.

## Image

`meadow-before.png` / `meadow-after.png` (time running): identical, 0 pixels differ. A repeat
after-screenshot also matches pixel for pixel.

Note: the add-on's `.glsl` files are imported resources: after editing one, run
`<godot> --headless --path . --import`, or the game keeps the old SPIR-V.
