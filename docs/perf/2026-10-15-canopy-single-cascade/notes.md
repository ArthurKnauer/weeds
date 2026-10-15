# Canopy shadow: one cascade, lower bias, caster sized to the range

**Problem:** moving, a hard edge of the canopy shadow followed the player at
about 15 m, even with "canopy gone at" 100 m (analysis:
`docs/canopy-shadow-edge.md`).

**Change** (`CanopyShadow`, `CanopySun` in main.tscn):
- **One cascade** (`SingleCascade`, default on; was `PARALLEL_2_SPLITS`,
  whose first cascade ends at a tenth of the range).
- **Lower bias:** `shadow_bias` 0.1 → 0.02, `shadow_normal_bias` 1.0 → 0.3.
  Godot scales both with the texel size; the defaults swallow the ~0.5 m gap
  between the canopy caster and the ground.
- **Caster sized from FadeEnd:** the grid reached ±42 m (28 cells × 3 m)
  whatever the slider said; now it reaches FadeEnd + one grid step, where
  it lies flat on the ground, so its edge can't show.
- F7 → Light → Sun shadows of the grass: "canopy one cascade", "canopy
  shadow bias", "canopy normal bias".
- The bench measures the canopy shadow too (switches `Enabled` off for a
  step; `PerfPanel.CanopyShadow`).

**Finding:** one cascade alone was *not* a fix. At range 100 m the shadow got
weaker everywhere, including near (texels ten times larger than the old near
cascade, so the bias grew too). Only together with the lower bias does it
match the old near cascade and reach the far grass.

Mean brightness of 30-pixel bands across the screen (row 420 far … row 760
near), golden hour, default spawn:

| variant | 420 | 460 | 500 | 560 | 640 | 760 |
|---|---|---|---|---|---|---|
| no canopy shadow | 0.435 | 0.338 | 0.298 | 0.272 | 0.240 | 0.209 |
| range 100, two cascades (old) | 0.435 | 0.337 | 0.290 | 0.265 | 0.224 | 0.188 |
| range 100, one cascade, old bias | 0.435 | 0.337 | 0.296 | 0.270 | 0.236 | 0.200 |
| range 100, one cascade, bias 0.02 / 0.3 | 0.432 | 0.331 | 0.289 | 0.263 | 0.225 | 0.189 |
| range 100, one cascade, bias 0 / 0 | 0.431 | 0.328 | 0.286 | 0.259 | 0.222 | 0.187 |
| **before** (range 35, two cascades) | 0.435 | 0.336 | 0.294 | 0.266 | 0.223 | 0.187 |
| **after** (range 35, one cascade, 0.02 / 0.3) | 0.435 | 0.332 | 0.289 | 0.263 | 0.223 | 0.187 |

Bias 0 shows no acne in the stills (`range100-crops.png`: two cascades,
0.02 / 0.3, 0 / 0, top to bottom); 0.02 / 0.3 keeps a margin. Moving the
camera still has to be checked by hand.

**Bench** (`--bench=5`, RX 6800, two runs each; "before" = the new code
with two cascades, the old bias and the 28-cell caster):

| | frame with grass | grass | canopy shadow | frame without canopy shadow |
|---|---|---|---|---|
| before | 2.594 / 2.592 ms | 1.308 / 1.306 ms | 0.190 / 0.194 ms | 2.404 / 2.398 ms |
| **after** | **2.558 / 2.564 ms** | 1.296 / 1.299 ms | **0.168 / 0.169 ms** | 2.390 / 2.395 ms |

The canopy shadow is about 0.024 ms cheaper (one cascade, one shadow render).
Noise between runs: ~0.006 ms. Grass within budget (1.43 ms).

**Image diff** (`before.png` / `after.png`): MAE 0.09 %, 3.5 % of pixels
differ by more than 1 % (`diff.png`), all in the grass from about 4 m out:
the shadow now continues past the old cascade split. The near grass is
unchanged (row 760: 0.187 both).

## Follow-up: range 100 m by default

Tested in the game while moving: no moving edge, no popping. "Canopy gone
at" is now 100 m by default (`FadeEnd`, terrain `canopy_shadow_end`,
`CanopySun` shadow range 105 m). Far hill shadows beyond it are not needed.

| canopy range | frame with grass | canopy shadow |
|---|---|---|
| 35 m, two cascades (original) | 2.594 / 2.592 ms | 0.190 / 0.194 ms |
| 35 m, one cascade | 2.558 / 2.564 ms | 0.168 / 0.169 ms |
| **100 m, one cascade** | **2.574 / 2.573 ms** | **0.186 / 0.186 ms** |

The longer range costs 0.018 ms (a larger caster grid, 68 × 68 cells), so
the fix ends about even with the original. `range100-after.png` is pixel
identical to the trial `range100-one-bias0.02-n0.3.png`; against the 35 m
`after.png`: MAE 0.13 %, 5.4 % of pixels differ by more than 1 %, all in the
grass beyond 35 m, which is now shaded.
