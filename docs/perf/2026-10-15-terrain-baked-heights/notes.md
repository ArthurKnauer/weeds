# Terrain reads the baked node heights (R6)

**Change:** `terrain.gdshader` takes its vertex height from
`world_node_height` (new, `world_data.gdshaderinc`): inside the baked square
(`WorldData`, 201 x 201 nodes, 600 m) it rounds the vertex to its grid node
and `texelFetch`es `world_data_heights`, the same value the analytic function
gives; outside it evaluates `world_height`. The terrain mesh is snapped to the
grid (`Terrain._Process`) and the bake origin lies on the grid
(`WorldData.OriginFor`), both moved together on an origin shift, so every
vertex is a node. The normal stays analytic (`world_normal`): only the colour
pass needs it, so the depth and shadow passes (sun cascades, canopy sun, the
canopy caster) now skip the noise for the baked quarter of the 160k vertices.
The per-fragment dryness and clump stay analytic (see below).

**Bench** (`--bench=5`, RX 6800, 1600x900, Balanced, golden hour; two runs each).
The terrain is in the frame without grass:

| | frame with grass | frame without grass | grass |
|---|---|---|---|
| before | 2.711 / 2.709 ms | 1.312 / 1.312 ms | 1.399 / 1.397 ms |
| after | 2.685 / 2.685 ms | 1.287 / 1.287 ms | 1.398 / 1.398 ms |

**−0.025 ms** per frame. Noise between runs: ≤ 0.003 ms (a third baseline run
later: 1.309 without grass). No shader errors. Grass cost unchanged, within
the budget (1.52 ms).

Variants (frame without grass, two runs unless noted):

| variant | without grass |
|---|---|
| before (analytic height and slope) | 1.312 / 1.312 ms |
| height **and slope** fetched inside (slope, dryness for the caster from `world_data_field`) | 1.329 / 1.327 ms |
| same, fetches unconditional (clamped), analytic override outside | 1.340 ms (one run) |
| analytic height and slope always, baked height overrides it inside | 1.313 / 1.313 ms |
| before, with the analytic height evaluated twice | 1.312 / 1.308 ms |
| **height fetched inside, analytic only outside; slope analytic (after)** | 1.287 / 1.287 ms |

- Fetching the slope as well is *slower* (+0.016 ms): the field texture
  (RGBA16F, 601² texels, 2.9 MB) is read at every third texel, which misses
  the cache; the 160 KB height texture does not.
- The gain needs the analytic height to sit only in the outside branch.
  Computing it unconditionally and then overriding it inside gains nothing:
  the compiler keeps the evaluation for all vertices.
- Doubling the analytic height cost nothing measurable, so the per-vertex
  ALU is not what was saved; the gain shows only in the depth-only passes,
  where a baked vertex now does no noise at all.

**Images:** `before.png` / `after.png` (golden hour) and `morning-before.png`
/ `morning-after.png` (`--lighting=Morning`). Two identical before runs match
pixel for pixel. Before vs after: 461 pixels (golden hour, all by one level)
and 669 pixels (morning, one by two levels) of 1.44 M differ, almost all in the
near grass at the bottom left, a few at the horizon. The baked heights come
from the CPU (`WorldNoise.Height` at the exact node), the old ones from the
GPU at the transformed vertex position; they differ by float rounding
(sub-millimetre, the parity tolerance is 1 mm), which moves the ground's
depth in the shadow maps (ground and canopy caster) by a hair and flips a few
shadow-filter samples. No seam at the bake border: there both paths give the
same value to that precision, and the normals are unchanged (analytic).

**Not done:** dryness and clump per fragment from the baked field. Measured
earlier at −0.002 ms, and the field is bilinear over 1 m texels of half
floats, so it would change the image slightly. The baked slope (above) is
slower.

**Tests:** unit tests 68/68, including a new check in "GPU world_sample reads
the baked world data": `world_node_height` on a grid of nodes, inside and
outside a bake seen through a shifted floating origin, equals
`WorldNoise.Height` within 1 mm (fetching the neighbouring node fails it by
9.7 m). Smoke `teleports` passes.
