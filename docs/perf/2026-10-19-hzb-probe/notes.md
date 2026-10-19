# HZB probe: what can last frame's depth pyramid cull?

Step 1 before "Two-pass HZB" (`docs/todo.md`): build the depth pyramid,
count what it hides, and measure what it costs. The terrain probe
(`docs/perf/2026-10-19-occlusion-probe`) can't see grass hiding grass or
the boulders. The HZB sees both, because it tests against the real depth
buffer.

## What was built (measurement only, off by default)

- `HzbEffect.cs` + `shaders/hzb_reduce.glsl`: a `CompositorEffect` at
  `PostOpaque` (`AccessResolvedDepth`). It reduces the depth buffer to a
  farthest-depth mip chain (R32F, level 0 at half size, odd sizes covered by
  3-texel footprints) and keeps the frame's view-projection and world origin
  offset with it.
- `grass_cull.glsl.gdshaderinc` (`HZB_PROBE`): pass 1 projects each plant's
  sphere with last frame's view-projection (origin shift applied). It takes
  the rectangle from the bounding cube's corners and the nearest depth from
  the sphere's nearest point. Then it picks the level where the rectangle
  covers ≤ 2 × 2 texels and counts the blade if its nearest depth is behind
  all four. Anything off last frame's screen or behind its camera counts as
  seen. Shadow casters are left out, as in the terrain probe.
- `--hzb-probe` counts (printed every 30 frames and in the bench),
  `--hzb-probe=cull` also drops the blades. With H (frozen culling) the
  pyramid freezes too, and HZB-hidden blades show red.
- `--hzb-view[=LEVEL]` / Shift+H (`HzbOverlay.cs`, `shaders/hzb_view.glsl`):
  one pyramid level in the bottom-left corner, light near to dark far, sky
  blue; Shift+H steps through levels 0, 2, 4, 6, then off. Frozen with H.

## Hidden blades (~144.6 k drawn at every pose)

| pose | `--pos`, `--yaw` | terrain (exact march) | HZB |
|---|---|---|---|
| default spawn | – | 0 % | 0 % |
| median | 1824,-1220, 114 | 4.3 % | 0 % |
| 75th percentile (`p75-view.jpg`) | -1358,-232, 158 | 20.7 % | 0 % |
| 90th percentile | 228,1075, 103 | 28.8 % | 1.9 % |
| max, looking up at a crest | -1590,96, 308 | 44.7 % | 8.2 % (7.3–9.0) |
| behind the largest boulder near the spawn (`boulder-view.png`) | 31.8,35.8, 180 | – | 0 % |
| behind the second largest | -23.2,10.5, 90 | – | 0 % |

Why the HZB finds so little:

- **Crests:** blades hidden behind a crest project into a strip a few pixels
  high just under the silhouette. There, the crest's own blade tips leave
  sky gaps, so the farthest depth in the 2 × 2 texels is the sky
  (`crest-pyramid-level0.jpg`: level 0 of the pyramid, auto-levelled).
  An exact terrain test sees the ground surface under the grass; the depth
  buffer sees the fringe.
- **Grass hiding grass:** none, even at the spawn. A blade is bounded as the
  tallest plant, so its rectangle reaches above the canopy in front, where
  there are gaps to the ground or sky.
- **Boulders:** the largest within 80 m of the spawn is 1.94 m across, but
  only ~0.86 m stands above the ground (height 1.01 m, 15 % sunk). That is
  below a standing eye (~1.7 m), and the grass reaches almost to its top.
  You see over it, so it hides nothing that matters.

## Bench (`--bench=5`, RX 6800, default AA = MSAA 2×, two runs each)

| run | grass | compute | HZB build |
|---|---|---|---|
| `main`, spawn | 0.671 / 0.678 | 0.074 / 0.074 | – |
| this code, probe off, spawn | 0.670 / 0.668 | 0.074 / 0.074 | – |
| `--hzb-probe`, spawn | 0.811 / 0.808 | 0.078 / 0.078 | 0.028 / 0.028 |
| `--hzb-probe`, effect attached but building nothing, spawn | 0.768 / 0.766 | 0.073 / 0.073 | – |
| `--msaa=off`, probe off, spawn | 0.390 / 0.391 | | |
| `--msaa=off`, effect attached but building nothing | 0.390 / 0.389 | | |
| `--hzb-probe`, crest | 0.977 / 0.980 | 0.076 / 0.076 | 0.029 / 0.029 |
| `--hzb-probe=cull`, crest | 0.953 / 0.953 | 0.073 / 0.073 | 0.028 / 0.028 |

Noise ~0.005 ms. The probe exits 1 (over budget) because of its own
overhead.

- **Overhead: 0.14 ms**, at any pose:
  - ~0.10 ms is the MSAA depth resolve Godot adds once an effect after the
    opaque pass reads depth. Without MSAA the empty effect costs nothing.
  - 0.028 ms is the reduction (10 levels from 1920 × 1080).
  - ~0.004 ms is the test in pass 1.
- **Saving: 0.025 ms at the worst pose** (crest, 13 k blades culled, ~2 µs
  per 1000, as with the terrain probe). Nothing at the spawn, median and
  75th percentile.

## Image diff

- Probe off against `main` at the spawn (`spawn-before.png` / `spawn-after.png`):
  0 pixels differ (AE 0).
- `crest-count.png` / `crest-cull.png`: 0 pixels differ, so with a still
  camera the culled blades were truly hidden.
- No shader errors. Unit tests: 96 passed.

## Large rocks (F7 preset "Large rocks", `--preset=large-rocks`: 50 per hectare, median 1 m, max 15 m)

The default rocks stand below a standing eye. The "Large rocks" preset (the
user's setup, in `TuningPresets`) gives rocks up to ~15 m across, some taller than
the eye.

| pose | terrain | HZB, default rocks | HZB, large rocks |
|---|---|---|---|
| default spawn | 0 % | 0 % | 0 % |
| median | 4.3 % | 0 % | 4.7 % |
| 75th percentile | 20.7 % | 0 % | 0.2 % |
| 90th percentile | 28.8 % | 1.9 % | 1.9 % |
| crest | 44.7 % | 8.2 % | 8.2 % |
| next to a large rock (`large-rock-view.jpg`), `--pos=-2.2,-12.2 --yaw=0 --pitch=-13` | 0 % | – | 33.7 % (48.3 k) |

Bench at the rock (two runs each):

| run | grass | compute | blades drawn |
|---|---|---|---|
| probe off | 0.507 / 0.505 | 0.072 | 143.1 k |
| `--hzb-probe` | 0.647 / 0.648 | 0.076 | 143.1 k |
| `--hzb-probe=cull` | 0.530 / 0.529 | 0.063 | 94.9 k |

- **Saving: 0.118 ms** for 48 k blades, ~2.4 µs per 1000. All of them are
  far blades: near ones are within 25 m, where the 4.8 m sphere is too
  large on screen to fit behind the rock.
- **Net: 0.024 ms slower** than without the probe, even at this best case.
  The overhead is still 0.14 ms.
- `large-rock-count.png` / `large-rock-cull.png`: 0 pixels differ.

## Frozen view at the large rock

`large-rock-frozen-rocks-hidden.jpg`: the culling frozen (H) at the
large-rock pose, then the rocks hidden (a temporary test hack), so what
was behind the rock shows. The far grass behind it is red (HZB-hidden);
the grass within ~25 m behind it is cyan, drawn. Those near blades are
hidden in the picture but not by the test: each is bounded by a sphere
4.8 m in radius, which never fits behind the rock on screen. So no bug:
the loose bound. `large-rock-hzb-view-level4.jpg` shows the pyramid level 4
at that pose.

## A finer test: 4 × 4 texels and the sphere's exact outline (after the tight bounds)

Near blades behind the large rock stayed drawn even with small radii. The
test read the coarsest level where the rectangle fits 2 × 2 texels. Those
texels can be up to twice the rectangle's width and height, so for a near
blade they reached past the rock's edge into the sky. The rectangle also
came from the bounding cube's corners, wider than the sphere's outline.

1. **Finest level with at most 4 × 4 texels** (`HZB_TAPS`, up to 16
   fetches).
2. **The sphere's exact screen outline** (Mara & McGuire 2013, as in
   niagara), from last frame's view matrix and projection, which are now in
   the frame block.

| pose | hidden, 2 × 2 + cube | + 4 × 4 | + exact outline |
|---|---|---|---|
| spawn | 8.4 % | 16.3 % | 18.3 % |
| large rock | 73.1 % | 82.8 % | 86.0 % |

`large-rock-frozen-rocks-hidden-tight.jpg` (frozen at the rock, rocks then
hidden by a temporary hack): the grass right behind the rock is red now,
in the rock's shape.

Bench (`--bench=5`, two runs each):

| run | grass | compute | blades drawn |
|---|---|---|---|
| spawn, probe off | 0.656 / 0.650 | 0.072 | 126.1 k |
| spawn, HZB culling | 0.743 / 0.739 | 0.071 | 103.0 k |
| rock, probe off | 0.508 / 0.504 | 0.071 | 125.2 k |
| rock, HZB culling | 0.301 / 0.302 | 0.047 | 17.5 k |

- **Net at the spawn:** +0.088 ms (was +0.117).
- **Net at the rock:** −0.205 ms (was −0.134).
- The 16 fetches don't show in the compute time.
- Counting vs culling: rock 0 pixels differ, spawn AE 1.1 (about one pixel:
  grass behind last frame's grass).

## Reading the MSAA depth directly: slower (reverted)

Instead of asking Godot for the resolved depth (`AccessResolvedDepth`,
~0.10 ms), level 0 read the MSAA depth (`sampler2DMS`), keeping the
farthest of every sample. The pyramid looked right, the rock count was the
same (85.9 %), and the spawn count was 13.7 % instead of 18.3 %: taking
every sample is more conservative at blade edges than Godot's resolve. But
the build took **0.281 ms** instead of 0.028 ms, and the spawn with HZB
culling went to 0.898 ms (0.741 ms with the resolve; one run, stopped
early). Reading the compressed MSAA depth per sample is slower than
Godot's resolve. Reverted to the resolve.

## Occlusion culling as a runtime toggle (O), compared

The HZB test is now always compiled in. It runs only while occlusion
culling is on (O, `--occlusion`, `GrassGpuField.Occlusion`) and a pyramid
built since then exists. With it off, the picture is identical to before
(AE 0.001) and only one branch per blade is added. While frozen (H) it
tints hidden blades red instead of culling them. `--hzb-probe` still only
counts.

`--bench=5`, grass cost in ms, off → on (spawn: two runs each, the rest one;
noise ~0.005 ms with MSAA, ~±0.012 without):

| pose | MSAA 2× (default) | net | no MSAA | net |
|---|---|---|---|---|
| spawn | 0.656 / 0.655 → 0.747 / 0.744 | +0.090 | 0.393 / 0.369 → 0.383 / 0.373 | ±0 |
| median | 0.744 → 0.767 | +0.023 | 0.420 → 0.400 | −0.020 |
| 75th percentile | 0.711 → 0.734 | +0.023 | 0.444 → 0.375 | −0.069 |
| crest | 0.828 → 0.802 | −0.026 | 0.461 → 0.350 | −0.111 |
| large rock | 0.513 → 0.303 | −0.210 | 0.438 → 0.137 | −0.301 |

Blades drawn at those poses (MSAA), off → on: 126.1 k → 103.0 k / 74.5 k /
79.7 k / 51.1 k / 17.5 k. The pyramid build is 0.027–0.029 ms everywhere.

- **With MSAA:** it loses 0.02–0.09 ms in open views and wins only at
  crests and big rocks, because of the 0.10 ms resolve.
- **Without MSAA** (no resolve): it never loses beyond the noise and wins
  0.02–0.30 ms. It also brings the worst views (crest 0.461, p75 0.444)
  below the spawn's cost.

## Verdict

**Superseded in part (same day):** the tight culling bounds
(`docs/perf/2026-10-19-tight-cull-bounds`) make the HZB hide 8–49 % at
the random poses and 73 % at the rock. It now nets −0.134 ms next to the
rock, +0.117 ms at the spawn. What follows was written with the old bound.

Neither HZB variant pays here as built. Even next to a large rock (above)
the saving falls just short of the overhead. The fixed cost (≥ 0.13 ms under MSAA, or
~0.03 ms without) is above the best saving (0.025 ms), and that best saving
is a fifth of what the exact terrain test finds. The two-pass version would
need the same mid-frame depth (after the prepass), so the same resolve,
plus four more draws. One untried way around the resolve: reduce the MSAA
depth directly, without `AccessResolvedDepth`. Even then, 0.03 ms of
reduction buys ≤ 0.025 ms.

What would change it, together:

- **Skip the resolve** by reducing the MSAA depth directly (−0.10 ms). Then
  the large-rock pose would win ~0.08 ms, but views without a rock up close
  would still lose ~0.03 ms.
- **Tighter plant bounds** (`docs/todo.md`). The sphere is 4.8 m in radius
  (tallest plant 2.7 m, `max_reach` 3.4 m), so no blade near a rock can be
  hidden.
- **Occluders above eye height in most views:** dense large rocks, walls,
  trees.

For the meadow as authored, the analytic horizon test and tighter plant
bounds stay the better bets.
