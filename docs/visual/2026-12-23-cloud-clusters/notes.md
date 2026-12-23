# Clouds: two lower octaves, larger gaps and clusters (2026-12-23)

The user wants larger gaps and clusters between the clouds. `layer.cluster_strength` (F7: Sky, "Clouds: layer", "larger gaps and
clusters"; 0 to 3, **on at 1**) adds two octaves below the coverage noise.

**Scales.** The noise's tile is 68 km, but its waves are mostly 10 to 23 km long (64 % of the variance), about 15 km: that sets
today's groups. So the two octaves have waves of about 31 and 64 km (tiles x2.1 and x4.3, the same texture turned by 70 and 135
degrees). From the ground the sky shows clouds out to some tens of km, so much longer waves would only look like a change of coverage.

Coverage field, 4 x 400 km squares, coverage 0.49, length-weighted width (km):

| strength | groups | gaps |
|---|---|---|
| 0 | 12.0 | 11.2 |
| 0.7 | 19.4 | 18.0 |
| **1** | 23.7 | 22.2 |
| 2 | 31.9 | 30.2 |

**Same amount of cloud.** Normalised like the evolution's read. Model on the real noises, the 3D one included: the share of the sky
covered changes by at most 0.002 at coverage 0.30 to 0.80, for thin and thick cloud. A single view varies more than before (standard deviation of the
coverage in a 150 km view over 300 seeds 0.004 -> 0.014): the sky overhead can now be mostly open or mostly closed, which is the
point. In pictures from 60 km up (8 seeds, bright unsaturated pixels) the clouds take 0.69 -> 0.64 of the image, though the model
gives those same views the same coverage; probably fewer cloud sides show when they stand together.

**Every seed is another sky** at 1, the default one too: here the noon view got cloudier, others clearer.

**0 is the image without it:** 0 px differ (noon, golden, 9 km). Two of the three 9 km runs of the old code matched it; the very first one
differed (1 to 13 levels) and was replaced: something at its start, not this change.

It goes through `sample_layer_density()`, so view, shadows and light grid agree; it rides in the frame that never wraps (seed,
drift, origin shift). Smoke step `origin` passes, 186 unit tests pass.

## Cost (RX 6800, `--bench=5 --bench-quick --clouds=on`, GPU ms, two runs)

| | frame without grass | with grass | grass (budget 0.52) |
|---|---|---|---|
| before | 3.403, 3.400 | 3.900, 3.902 | 0.497, 0.502 |
| 0 | 3.400, 3.400 | 3.903, 3.906 | 0.503, 0.506 |
| 1 | 3.546, 3.549 | 4.039, 4.039 | 0.493, 0.490 |

**+0.15 ms** at this pose, partly the other clouds in view; none when off (specialization constant). No shader errors.

`ground-before-after.jpg`: noon, golden, noon at coverage 0.49, noon with seed 542 (before left, after right).
`high-before-after.jpg`: from 9 km, and straight down from 90 km. The square in the ground's cloud shadows there is in both: the
shadow map repeating past its extent.
