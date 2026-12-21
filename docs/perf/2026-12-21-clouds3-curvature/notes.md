# Clouds: Earth curvature (Tailfin's paraboloid)

Change: the cloud layers' height is `y + d²/(2R)` (d horizontal distance from
the camera, R = 6360 km), flat noise; `meadow.curvature`, on by default. See
`docs/volumetric-clouds.md` → "Earth curvature".

## Bench (RX 6800, `--bench=5 --bench-quick`, frame GPU median ms)

| run | before 1 | before 2 | after 1 | after 2 |
|---|---|---|---|---|
| clouds on, with grass | 3.479 | 3.483 | 3.501 | 3.509 |
| clouds on, without grass | 2.990 | 2.987 | 3.003 | 3.010 |
| clouds off, with grass | 1.554 | – | 1.554 | – |
| grass (clouds off) | 0.459 | – | 0.458 | – |

Curvature cost: about +0.02 ms (frame without grass 2.989 -> 3.007); noise
~0.005 ms. Grass budget (0.53 ms) OK. No shader errors.

## Images (1600x900)

`horizon` (`--pitch=2`), `fly150` (`--height=150 --pitch=-5`), `lowsun`
(`--sun=19.5,6,52`), each `-before/-after.png`.

Pixels changed (AE, fuzz 2 %): horizon 277 (0.02 %), fly150 4165 (0.29 %),
lowsun 14472 (1.0 %). All in the far cloud band near the horizon: the far
clouds sit lower and now reach down to the hills, where before a gap of sky
was left between them and the horizon. Near and overhead clouds are
unchanged (drop 8 m at 10 km). The angle change is d/2R (0.13° at 30 km),
so the effect is subtle except right at the horizon, as expected.
`--volumetric3=meadow.curvature=false` reproduces the before image pixel for
pixel (AE 0).
