# Blades sorted spatially within each LOD band: kept

`GrassInstances.SortWithinBands` reorders each chunk's instance buffer in
Morton (Z-curve) order of the blade position. Each LOD level draws a prefix of
that buffer, so only the instances inside each band (between two LOD counts)
are sorted. Every prefix keeps exactly the same blades. A blade's seed index
moves to `INSTANCE_CUSTOM.g`, so the shaders no longer use `INSTANCE_ID`, and
every blade keeps its height, yaw and colour.

## Bench

`--bench=5`, RX 6800 (RADV), Balanced, GPU medians. Noise ~0.01 ms.
No shader errors.

| | grass (ms) | frame with grass (ms) | frame without (ms) |
|---|---|---|---|
| before (run 1, 2, re-run after) | 1.326, 1.335, 1.334 | 2.521, 2.533 | 1.195, 1.198 |
| after (run 1, 2, re-run after) | 1.234, 1.246, 1.243 | 2.430, 2.449 | 1.196, 1.203 |

**−0.09 ms (−7 %) of grass time.** The re-runs (old code on stash, then new
code again, one after the other) rule out drift between sessions. Blades
submitted are unchanged (706 632). The budget stays at 1.36 ms, which is
already ~10 % above the new cost.

Nearby blades now go through the vertex shader together. They sample the same
texels of the world data, wind and motion textures, and they rasterise into
the same screen tiles. That beat the feared loss of thinning coherence:
neighbouring instances now have scattered ranks.

## Images

`meadow-before.png` / `meadow-after.png`: 216 of 1.44 M pixels differ, each by
at most 1/255, scattered over the grass. The same blades are drawn, in a
different order, so the differences are rounding where fragments overlap.
