# Postures: lean spread

`grass_blade.gdshaderinc` (F7 → Blades), measured at 0, then tuned by eye
to 0.5 (shader default and `main.tscn`):

- `lean_spread` (Shape → "lean spread (upright / flopped)"): scales each
  blade's lean by `mix(1, 0.2 + 2.4 q², lean_spread)` for a uniform random
  `q`. The mean stays 1, so the field leans as much on average, but about
  40 % of the blades get under 0.6× (upright) and 18 % over 1.8× (flopped).
  After grass_painter's postures (20 % half flattened, 18 % upright, the
  rest a normal arc), as a smooth spread instead of three classes.
- `clump_posture` (Tufts, dropped after trying it): the share of blades
  taking their tuft's `q` instead of their own, so whole tufts stand up or
  lie down together (`spread-tuft.png`). Each blade picked one or the
  other; mixing the two randoms would narrow `q`'s spread and shift the
  mean lean.

`q` comes from a new hash (`fract(r1 * 73 + r0 * 19)`): `r1` already sets
width and colour. Flopped blades are clamped by `grass_bend` (1.25).

## Bench (`--bench=5`, RX 6800, default AA)

| | grass | frame with grass | frame without | grass compute |
|---|---|---|---|---|
| before | 0.670 / 0.673 | 2.115 / 2.117 | 1.445 / 1.444 | 0.073 |
| after (both 0) | 0.673 / 0.653 / 0.673 | 2.115 | 1.442 | 0.073 |
| after (both 1) | 0.676 | 2.123 | 1.447 | 0.073 |

Noise ~0.005 ms (one outlier run at 0.653). No cost: computed once per
blade in the compute pass. No shader errors; budget OK.

## Image diff

`before.png` vs the first `after.png` (both 0): 52 of 2.07 M pixels differ, at most
11/255, single blade-edge pixels. Not the lean's value: at 0 the factor is
exactly 1. Adding the uniforms with the old lean line gives 0 pixels;
every form of the new line tried (factor last: 103 px, a uniform branch
skipping the code: 51 px) moves a few edges, so the GPU compiler fuses
the multiply-adds differently and some vertices move by a rounding step.
Both images are deterministic (repeat runs: AE 0).

`spread-blade.png` (lean_spread 1) and `spread-tuft.png` (both 1), local
only: per blade, more stems stand straight and single blades lie over
between them; per tuft, whole tufts lie over together, fanned out by
`clump_splay`.

## After dropping `clump_posture`

| | grass | frame with grass | frame without | grass compute |
|---|---|---|---|---|
| lean_spread only (0) | 0.675 / 0.675 | 2.117 / 2.117 | 1.442 / 1.442 | 0.073 |

Two earlier runs read 0.708 and 0.704 (over the 0.70 budget). Those runs
were disturbed: "without grass" fell to 1.397, and "with grass" drifted
from about 2.12 to 2.09 within each run. The next two runs were clean
and agreed.

`after.png` retaken: 0 pixels differ from `before.png`. With the tuft
branch gone, the compiler emits the old arithmetic again, which confirms
that the 52 pixels above came from codegen, not from the lean values.
