# In-world sun shafts: options 1 + 2 (sky-todo 1b item 8)

## What changed

1. **Shadowed air on the sky above the horizon.** The aerial pass (`atmosphere_luts.glsl.gdshaderinc`
   pass 5) marches the in-scatter twice in one loop, with and without the clouds' shadows, and writes
   the difference (the sun light the shadows took out, unshadowed − shadowed) to a second froxel texture
   `AerialShadowLoss` (global `atmo_aerial_shadow_loss`). `sky.gdshader`, for `dir.y > 0` (not the
   radiance cubemap), subtracts it up to the clouds' floor (2 km, `atmo_aerial_shadow_params.x`; capped at
   the froxels' 32 km). A difference, not a ratio: the sky view's air beyond the floor stays lit, and
   nothing is counted twice. The clouds keep their own (already shadowed) froxel aerial perspective and
   composite over the sky, so they are not darkened twice.
2. **Finer froxel columns:** 32 × 32 → 96 × 54 columns (`AerialColumnsX/Y`), 32 slices (`AerialSlices`),
   passed to the GLSL as defines (one source of truth). No jitter / temporal blend: no flicker seen, and
   the shadow loss shows no column edges at the image's precision.
3. **Weather:** `--weather=hazy-summer` (turbidity 7, humidity 0.6) is the hazy check; a separate
   "Hazy" (5, 0.6) preset was tried and dropped: it is too close to the existing presets for the
   weather test ("each visibly different").

Memory: two 96×54×32 RGBA16F textures, 2 × 1.3 MB (was one 32³, 0.26 MB).

## Bench

`--bench=5 --bench-steps=aerial,apshadow --clouds=on`, RX 6800, two runs each (default bench pose).

| | before | after |
|---|---|---|
| grass | 0.507 / 0.512 | 0.512 / 0.511 (budget 0.52: OK) |
| aerial perspective (frame, on vs off) | 0.120 / 0.125 | 0.134 / 0.132 |
| AP cloud shadows (frame) | 0.024 / 0.028 | 0.031 / 0.032 |
| aerial compute (timestamps) | 0.063 / 0.063 | 0.061 / 0.061 |

So +~0.01 ms for the aerial perspective and +~0.005 ms for the shadows, around the noise of ~0.005 ms.
The compute stays at 0.06 ms with 5× the columns: one thread per column marching 96 serial steps is
latency-bound, 1024 threads did not fill the GPU either. No shader errors.

## Screenshots

1600x900, `-- --windowed --background --clouds=on --sun-shafts=off` plus the pose, clear (default air)
and `--weather=hazy-summer`. `<pose>-<weather>-before/after.png` (local), committed side by sides
`<pose>-<weather>-before-vs-after.jpg` (before left).

| pose | args |
|---|---|
| eye-golden | `--sun=19,6,48` |
| eye-noon-cloudy | `--sun=15.5,6,48 --pitch=25` |
| eye-sunset | `--sun=19.7,6,48` |
| height150-golden | `--height=150 --pitch=-5 --sun=19,6,48` |

Image diff (pixels differing by > 1 %, of 1.44 M; RMSE):

| pose | clear | hazy |
|---|---|---|
| eye-golden | 3714 (0.011) | 5647 (0.017) |
| eye-noon-cloudy | 5837 (0.012) | 10022 (0.018) |
| eye-sunset | 1502 (0.006) | 1736 (0.007) |
| height150-golden | 2865 (0.010) | 4457 (0.015) |

Mean of a patch of open sky (300×150 at 50,60), before → after: eye-noon-cloudy hazy 0.545 → 0.504,
clear 0.485 → 0.458; eye-golden hazy 0.577 → 0.538, clear 0.557 → 0.530.

## Verdict

Pass criterion: visible bands fanning from behind the clouds in hazy air, faint in clear air.
**Not met.** The change is real and physical but shows as a smooth darkening (5–7 %) of the open sky
seen through the air under the big cloud's shadow (the camera stands in it), stronger in the hazy air,
not as bands. The diff ×8 shows no ray structure: the loss integrates kilometres of air whose
shadow/lit spans average out along each view ray at this froxel and shadow-map resolution
(~150 m texels, squared slices that are km long past 2 km). Eye-sunset barely changes (the sky there is
mostly beyond the clouds' floor at the 32 km cap). Height150 shows the same darkening, no new streaks.

Recommendation: **option 3** (docs/volumetric-sun-shafts.md, Tailfin-style per-pixel air march in a
reduced-res pass with cloud-map visibility per tap) for visible shafts; options 1 + 2 stay as the
physically consistent base (the sky now agrees with the shadowed air on the ground).
