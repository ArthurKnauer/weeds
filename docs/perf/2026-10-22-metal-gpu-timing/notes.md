# GPU timing on Metal (Apple M5)

**Result: Godot 4.7.2 cannot measure GPU time on Metal**, so `--bench`
reads 0.000 ms there. That's not a bug in the project or a full timestamp
pool: Godot's Metal driver does not implement timestamp queries at all.
**Instruments can:** `tools/metal_bench.sh` records a Metal System Trace
around the bench and reads each step's GPU time from it (below), with
far more noise than timestamps.

## What the bench shows

Apple M5 (Apple9), Metal 4.0, Forward+, Godot 4.7.2.stable.mono,
`--fixed-fps 60 --disable-vsync -- --windowed --bench=5`:

| run                                   | with grass | without | grass | `grass compute` / `hzb` lines | timestamp-limit errors | shader errors |
|---------------------------------------|-----------:|--------:|------:|-------------------------------|-----------------------:|--------------:|
| as is (limit 256)                     | 0.000      | 0.000   | 0.000 | missing                       | 0                      | 0             |
| `max_timestamp_query_elements=2048`   | 0.000      | 0.000   | 0.000 | missing                       | 0                      | 0             |

Every other step is 0.000 too. The bench never logs the "more timestamps
than the configured maximum (256)" error, so the pool limit was never the
cause; raising it changes nothing (the setting was reverted).

## Why: the Metal driver stubs timestamps out

`drivers/metal/rendering_device_driver_metal.cpp` (4.7.2-stable, and still
the same on `master` on 2026-10-22):

- `command_timestamp_write` is empty: no timestamp is ever written.
- `timestamp_query_pool_get_results` zeroes the buffer, with the comment
  that Metal doesn't support timestamp queries.
- `timestamp_query_pool_create` returns a dummy id.

`RenderingDevice::capture_timestamp` still records the names and CPU
times, so `GetCapturedTimestampsCount` / `GetCapturedTimestampName` work,
but every `GetCapturedTimestampGpuTime` is 0. The project's own spans
(`Grass cull (compute)`, `HZB build`) are then 0 - 0, and
`PerfPanel.TimestampSpanMs` leaves them at 0.

The viewport's GPU time uses the same mechanism:
`RendererViewport` captures `vp_begin…` / `vp_end…` timestamps and
`viewport_get_measured_render_time_gpu` subtracts their GPU times, so it is
0 on Metal as well. No project setting or flag turns it on.

## The 256-timestamp error in normal runs

`RenderingDevice::_begin_frame` resets the per-frame count every frame, so
the error means more than 256 `capture_timestamp` calls between two frame
starts. It doesn't appear in bench runs and isn't what zeroes the timings
(the results would be 0 regardless). Not chased further here; on Metal it
only costs log spam. If it should go away, the setting is
`debug/settings/profiler/max_timestamp_query_elements`.

## Measuring with Instruments: `tools/metal_bench.sh`

Needs Xcode (27.1 here) with its license accepted; the Command Line Tools
have no `xctrace`. The script records Metal System Trace for **all
processes** while it runs the normal bench: launching Godot under
`xctrace record --launch` left the game suspended without ever rendering
(killed at the time limit, a frozen window). It then exports the
`metal-gpu-intervals` table and `tools/metal_bench.py`:

- keeps Godot's top-level GPU intervals (vertex, fragment, compute) and
  adds up each frame's busy time as their union, so overlapping work
  counts once;
- finds the bench steps from the frames: the "without grass" step drops
  the GPU time by ~40 %, the other steps follow every 330 frames (30
  warm-up + 300 samples at `--bench=5`). In the first trace the drop
  lasted exactly 330 frames (trace frames 461–790);
- prints the bench's lines from the step medians and checks the M5 entry
  of `GrassBench.GrassBudgetMs` (exit 1 when over).

A full bench takes about 2.5 min with the export. The trace is ~600 MB
and is deleted afterwards.

### Results: Apple M5, current `main`, `--bench=5`, project AA

| GPU busy ms (median)     | quick run | full run 1 | full run 2 |
|--------------------------|----------:|-----------:|-----------:|
| with grass (before)      | 10.136    | 11.444     | 11.475     |
| with grass (after)       | 9.334     | 10.797     | 10.311     |
| without grass            | 5.984     | 6.517      | 6.449      |
| **grass**                | **3.751** | **4.604**  | **4.444**  |
| grass shadows            |           | 0.438      | 0.183      |
| canopy shadow            |           | 1.233      | 0.975      |
| wind simulation          |           | 0.447      | 0.147      |
| near fade as MSAA cov.   |           | 0.664      | 0.413      |
| tufts                    |           | 0.416      | 0.147      |
| occlusion culling        |           | -0.664     | -0.398     |
| sun shafts (on)          |           | 0.820      | 0.200      |

No shader errors in any run. The budget was first set to 5.0 ms from these
runs; with time frozen (below) it is **5.7 ms**.
The C# bench now says "no GPU times … measure with tools/metal_bench.sh"
where everything reads 0, instead of "budget: none" (or a false OK).

The quick run's frames (and grass cost, 3.75) are lighter than the full
runs'; it was recorded by hand before the script, not checked why.
Compare only runs made the same way.

### Noise: battery power, then game time

The runs above were **on battery**. Far noisier than timestamps on the
RX 6800 (~0.01 ms): the small features differed by 0.25–0.62 ms between
the two full runs.

The script now measures only in a known state (`tools/metal_bench.sh`):
on AC power, Low Power Mode off, the thermal state nominal at the start
(it waits up to 10 min for the Mac to cool down; `tools/thermal_state.swift`
reads `ProcessInfo.thermalState`), and still nominal throughout the run,
checked afterwards from the trace's `device-thermal-state-intervals`.
Otherwise it exits 3. `METAL_BENCH_ANY_STATE=1` skips the checks.

**On AC power** (both runs thermal state Nominal throughout):

| GPU busy ms (median)     | AC run 1 | AC run 2 | 60 s warm-up |
|--------------------------|---------:|---------:|-------------:|
| with grass (before)      | 11.459   | 11.516   | 11.158       |
| with grass (after)       | 10.378   | 10.536   | 11.427       |
| without grass            | 6.432    | 6.388    | 6.369        |
| **grass**                | **4.486**| **4.638**| 4.924        |
| grass shadows            | 0.279    | 0.308    | -0.151       |
| canopy shadow            | 0.880    | 0.928    | -0.237       |
| wind simulation          | 0.240    | 0.280    | -0.255       |
| near fade as MSAA cov.   | 0.453    | 0.521    | 0.001        |
| tufts                    | 0.224    | 0.255    | -0.399       |
| occlusion culling        | -0.317   | -0.311   | -0.586       |
| sun shafts (on)          | 0.398    | 0.324    | 0.135        |

Plugged in, the two runs agree: features within 0.07 ms, the grass within
0.15 ms. Battery power was the main source of noise.

What's left is a drift that repeats exactly: "with grass" falls ~1 ms
from the first step to the last. It isn't the GPU warming up: a run that
first rendered 60 s (a temporary `--bench-warmup=60`, since removed) saw
the frame *rise* instead, and every feature came out negative. The frame's
cost changes with **game time** (wind, clouds, sun move during the 55 s of
the bench), and the bench assumes a steady scene: each feature is compared
with the average of the first and last steps, so a moving frame cost
shifts every result. `--fixed-fps 60` makes this repeatable, so before/after
comparisons of the same run length still hold, but the absolute feature
costs on the M5 are biased by however the frame drifts at their step.
On the RX 6800 the same drift is ~0.04 ms at most (2026-10-20-segment-tiers-default:
"before/after frames 0.04 ms apart"), so whatever changes over time costs
much more on the M5.

### Fix: time stands still during the bench

`GrassBench` now stops time (`GameTime.Frozen`, as the T key) when its
first step starts and lets it run again at the end, so every step renders
the frame at ~2 s of game time. The wind simulation still runs every frame
(with a zero step), the canopy shadow is computed in the shaders, and the
compute culling runs each frame: nothing the bench measures is skipped.
`PerfPanel` counted its update window in `delta`, which is 0 while time
stands still (the bench would never have finished, and the panel stopped
refreshing on T): it now uses `GameTime.Unscaled`. Smoke test `time` passes.

M5, AC power, thermal state Nominal throughout, two runs each:

| GPU busy ms (median)     | running 1 | running 2 | **frozen 1** | **frozen 2** |
|--------------------------|----------:|----------:|-------------:|-------------:|
| with grass (before)      | 11.459    | 11.516    | 11.603       | 11.647       |
| with grass (after)       | 10.378    | 10.536    | 11.485       | 11.843       |
| without grass            | 6.432     | 6.388     | 6.413        | 6.490        |
| **grass**                | 4.486     | 4.638     | **5.131**    | **5.255**    |
| grass shadows            | 0.279     | 0.308     | 0.048        | 0.200        |
| canopy shadow            | 0.880     | 0.928     | 0.069        | 0.270        |
| wind simulation          | 0.240     | 0.280     | 0.051        | 0.200        |
| near fade as MSAA cov.   | 0.453     | 0.521     | 0.202        | 0.313        |
| tufts                    | 0.224     | 0.255     | 0.020        | 0.142        |
| occlusion culling        | -0.317    | -0.311    | -0.428       | -0.461       |
| sun shafts (on)          | 0.398     | 0.324     | 0.405        | 0.317        |

- The ~1 ms drift is gone: first and last step now within 0.12–0.20 ms.
- With time running, the mid-run steps fell on cheaper frames than the
  start/end average, so every feature looked dearer: the canopy shadow's
  ~0.9 ms was mostly drift; frozen it is 0.07–0.27 ms.
- The grass costs more frozen (5.13–5.26 vs 4.49–4.64) because the frozen
  frame is the heavier one from the start of the run. **Budget 5.7 ms**,
  ~10 % above the 5.19 ms average.
- What remains is a smaller drift of the GPU itself (run 1 fell 0.12 ms,
  run 2 rose 0.20 ms over the run), which offsets every feature of a run
  by ~0.1–0.15 ms: the features differ by up to 0.2 ms between the two
  runs. Compare runs for changes below ~0.2 ms with several repeats.

**RX 6800, not measured here** (that machine isn't available to this
session). Its in-run drift was ≤ 0.04 ms, so the frozen bench should move
its numbers by a few hundredths at most: the grass cost to whatever the
2 s frame costs instead of the 55 s average, the features losing a bias
of up to ~0.04 ms. Its budget (0.70 ms, last measured 0.648) has ~8 %
headroom, likely still enough; re-measure and reset it to ~10 % above
the next bench there. Older RX 6800 numbers in `docs/perf/` were taken
with time running: compare new ones against a fresh before-run, not
against those.

## Other options (not taken)

- **Frame time with vsync off**: only the GPU when it is the bottleneck,
  no split of the compute passes.
- **A Godot patch**: timestamps in the Metal driver
  (`MTLCounterSampleBuffer` with `MTLCommonCounterSetTimestamp`, or
  `MTLCommandBuffer.GPUStartTime/GPUEndTime`).
