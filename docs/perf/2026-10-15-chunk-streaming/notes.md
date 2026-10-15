# Chunk draw calls and streaming (R9)

**Question:** the grass streams ~770 grass and ~130 flower chunk nodes
(`GrassField`, 12 m chunks), each a draw call per pass. Do the draw calls cost
anything, and where does the hitch while flying come from?

## Measurement

Temporary smoke-test step (removed again), vsync off, default spawn,
Balanced, golden hour, RX 6800 / RADV. Per frame: wall-clock frame time,
render-thread CPU (`ViewportGetMeasuredRenderTimeCpu + GetFrameSetupTimeCpu`,
the F4 "Render submit" row), viewport GPU time, `TotalDrawCallsInFrame`,
`TotalObjectsInFrame` and the `Grass streaming` FrameProfiler section. Phases:
8 s standing still and 15 s flying with sprint (60 m/s, a streaming update
every 2nd frame, a new chunk row every 12 m), each with the grass and flowers
shown and hidden (hidden fields keep streaming).

### Draw calls: not worth merging

| still, mean | grass shown | grass hidden |
|---|---|---|
| draw calls / objects | 417 / 790 | 11 / 11 |
| render-thread CPU | 0.237 ms | 0.090 ms |
| GPU | 2.60 ms | 1.16 ms |
| frame | 2.65 ms | 1.20 ms |

Frustum culling leaves ~417 visible chunks. Culling and submitting them cost
~0.15 ms of render-thread CPU, hidden behind the GPU (the frame is GPU bound:
frame ≈ GPU + 0.05 ms).

GPU side, experiment with `ChunkSize = 6` (temporary): 3.4x the draw calls
(1397) and the grass got *cheaper*: bench grass 1.298 → 1.151 / 1.160 ms,
with 11 % fewer blades submitted (630 k instead of 707 k, finer LOD
granularity). `ChunkSize = 24` (fewer, larger chunks): 1.49x the blades, grass
2.16 ms. The GPU cost follows the blade count; the draw calls themselves don't
show. Render CPU at `ChunkSize = 6`: 0.44 ms (~0.2 µs per extra draw), still
hidden behind the GPU, but streaming became 4x more expensive while flying
(p99 frame 12 ms). So merging far chunks into super-chunks would save at most
~0.05-0.1 ms of render-thread CPU that the frame doesn't wait for: not done.

### Streaming hitch: found and fixed

While flying, the slow frames (~5 ms instead of 2.7) were the streaming
updates that place a new chunk row: ~1 ms of `Grass streaming` on the main
thread **plus** ~1.5 ms more render-thread CPU (1.8 ms instead of 0.35).
Breakdown (temporary profiler sections): setting `CastShadow` on every
chunk on every update was ~45 % of `Grass streaming`, `PlaceChunk` (25
`WorldNoise.Height` samples, transform, AABB, `chunk_cell`) only ~9 %. The
render-thread spike was the `Multimesh` setter: a pooled node was always
given its MultiMesh again (the new `Chunk` started at `Lod = -1`), and every
`instance_set_base` rebuilds the instance in the rendering server, even for
the same mesh. The hidden fields showed the same render spike (p99 1.04 ms).

## Change

`GrassField` pools `Chunk` objects instead of bare nodes: a chunk remembers
the LOD and shadow setting given to its node, and the node is only touched
when one changes. A chunk streamed in at the far edge usually takes over one
that left at the same (coarsest) LOD, so its MultiMesh stays. `Rebuild`
resets the pooled chunks' LOD with their MultiMesh.

## Results

Two runs each, same harness. Frame times wall-clock, vsync off.

| flying 60 m/s, grass shown | before | after |
|---|---|---|
| frame mean | 2.80 / 2.78 ms | 2.73 / 2.76 ms |
| frame p99 | 3.76 / 3.74 ms | 3.17 / 3.24 ms |
| render-thread CPU mean | 0.388 / 0.384 ms | 0.262 / 0.251 ms |
| render-thread CPU p99 | 1.34 / 1.32 ms | 0.435 / 0.442 ms |
| `Grass streaming` per frame, mean | 0.056 / 0.047 ms | 0.030 / 0.033 ms |
| `Grass streaming` p99 / max | 0.83-0.78 / 1.1-2.1 ms | 0.46-0.51 / 0.74-0.86 ms |
| frames over 4.5 ms (whole run) | 249 / 57 | 40 / 38 |

| flying, grass hidden | before | after |
|---|---|---|
| frame p99 | 3.08 / 3.23 ms | 1.44 / 1.47 ms |
| render-thread CPU p99 | 1.04 / 1.13 ms | 0.18 / 0.19 ms |

Standing still: unchanged (frame 2.65-2.66 ms, render CPU 0.22-0.25 ms).
The worst single frames (7-9 ms) remain in every phase, including standing
still with the grass hidden, so they are not chunk streaming.

## Bench

`--bench=5`, two runs each:

| | frame with grass | frame without grass | grass |
|---|---|---|---|
| before | 2.583 / 2.584 ms | 1.285 / 1.286 ms | 1.298 / 1.298 ms |
| after  | 2.585 / 2.592 ms | 1.286 / 1.289 ms | 1.299 / 1.303 ms |

Noise ~0.005 ms; no GPU change, as expected (CPU only, same draws). No shader
errors. Budget (1.43 ms) OK, unchanged.

**Image diff:** golden hour (`before.png` / `after.png`) and morning
(`before-morning.png` / `after-morning.png`) are identical, byte for byte:
the chunks, their cells and so every instance's randoms are unchanged.
