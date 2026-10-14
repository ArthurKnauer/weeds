# World data baked into textures

**Change:** the long-term part of review item 3. Every blade vertex
evaluated the world functions itself: the terrain height and slope (5 value
noises, 20 hashes), dryness (2 noises) and clump (1 noise), and the flowers
did the same per card column. `WorldData` (new node) now bakes them on the
CPU around the player, and `world_sample` / `world_field`
(`shaders/world_data.gdshaderinc`) fetch them:

- **Heights:** an R32F texture of the terrain's own grid nodes (3 m apart, 201²). The
  shader interpolates them over the mesh's triangles, so roots now sit
  exactly on the rendered ground. Before, they sat on the smooth surface the
  grid approximates: 0.6 cm off on average, up to 4.8 cm. This fixes the
  review's "terrain mesh and grass roots disagree".
- **Field:** RGBA16F at one texel per metre: slope, dryness noise, clump.
  It is read with hardware bilinear filtering.

The baked square is 600 m wide. It is re-baked on a worker thread once the
player is 32 m from its centre: about 12 ms on 32 threads, then 1.6 ms on the
main thread to swap the textures (profiled as "World data upload"). Outside
the square the shaders fall back to the analytic functions. A test checks
that the square reaches past the farthest grass on every preset.

**Not changed:** the terrain's own fragment shader. Reading dryness and clump
from the field saved 0.002 ms there, so it keeps the analytic noise. The
colour work (HSV round trips) also stays: removing it entirely measured only
0.025 ms.

**Upper bound measured first:** replacing the noise, the height and the
colour work in the blade shader with stand-in fetches gave 1.19 ms, from
1.41. The baked version reaches 1.14 ms because the flowers use it too: the
frame without grass got cheaper as well.

New tests:
- `CPU slope matches finite differences of the CPU height`
- `GPU slope, dryness and clump match WorldNoise`
- `Terrain mesh splits its cells as WorldData assumes`
- `GPU world_sample reads the baked world data`
- `World data reaches past the farthest grass`

**Bench:** `--fixed-fps 60 --disable-vsync -- --bench=5`, RX 6800, 1600×900,
default spawn. GPU medians, two runs each; the noise is about 0.005 ms.

| | before | after |
|---|---|---|
| grass | 1.408 / 1.406 ms | **1.145 / 1.143 ms** |
| frame with grass | 2.635 / 2.633 ms | 2.344 / 2.342 ms |
| frame without grass (terrain, flowers, sky) | 1.227 / 1.227 ms | 1.199 / 1.199 ms |

Grass is 19 % cheaper. The whole frame is 0.29 ms (11 %) cheaper.

**Image:** 586 k of 1.44 M pixels differ, with a mean of 2.8/255. The pixels
are on blade outlines across the whole field (`diff-x8.png`, ×8). To find the
cause, I made two partial builds:

| build | pixels changed | > 8/255 | mean |
|---|---|---|---|
| baked field only (slope, dryness, clump), analytic height | 49 k | 951 | 0.03 |
| baked height only (roots on the mesh), analytic field | 586 k | 174 k | 2.77 |

So nearly all of the change is the intended root fix: blades moved up or
down by millimetres to centimetres, which shifts every outline by a pixel.
The bilinear field barely shows. Before and after look the same.
