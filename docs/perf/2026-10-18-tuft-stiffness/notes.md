# Stiffness per tuft

`clump_stiffness` (Blades → Tufts → "stiffness spread", default 0): each
tuft's wind bend is scaled by `1 ± clump_stiffness` (from
`fract(tuft.z * 61.0)`, not the height's `tuft.z`), and its sway frequency
follows (`inversesqrt(wind_bend * softness)`): softer tufts bend further and
sway slower. Lean, push and trampling are unscaled. Flower cards pass 1.0.

The todo called the factor "stiffness", but it multiplies `wind_bend`, so a
larger factor is a softer plant; the code calls it `softness`.

## Bench (`--bench=5`, RX 6800, default AA)

| | grass | frame with grass | frame without | grass compute |
|---|---|---|---|---|
| before | 0.678 / 0.673 | 2.121 / 2.121 | 1.443 / 1.448 | 0.073 |
| after (spread 0) | 0.677 / 0.677 | 2.120 / 2.119 | 1.443 / 1.442 | 0.073 |
| after (spread 0.9) | 0.671 | | | |

Noise ~0.005 ms. No cost: the factor is computed once per blade in the
compute pass, and the value doesn't change the work. No shader errors.

## Image diff

`before.png` vs `after.png` (spread 0): 0 pixels differ (AE 0).
`tuned-0.9.png` (spread 0.9, local only): 4.7 % of pixels differ by more than 2 %
from `after.png`, all on blades: each tuft is bent by its own amount.
Motion judged in game (F7).
