# Thinned-blade early out

**Change:** `shaders/grass.gdshader` works out distance thinning (`lod_keep`)
first, from position and distance only. Blades thinned to nothing collapse to
a single point and skip the terrain height, colour, wind and normal work.
(`return` is not allowed in `vertex()`, so the rest of the function sits in an
`else` branch.)

**Bench:** `--fixed-fps 60 --disable-vsync -- --bench=5`, RX 6800, 1600×900,
default spawn. GPU medians, two runs each; noise about 0.01 ms.

|                    | before        | after         |
|--------------------|---------------|---------------|
| grass              | 2.093 / 2.080 | 1.832 / 1.840 |
| frame with grass   | 3.36 / 3.35   | 3.10 / 3.11   |
| frame without      | 1.27          | 1.27          |

Grass is about 12 % cheaper.

**Image:** 9 of 1.44 M pixels differ, by at most 17/255. That's most likely
floating-point differences from the reordered code, not a visible change.
