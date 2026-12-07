# Profiling with Radeon GPU Profiler (RGP) on Linux

For finding which GPU unit limits a pass (ALU, texture, raster, export),
plus wave occupancy, VGPRs and idle gaps between draws (G-T2 in
`docs/todo.md`). The bench (`--bench`) says what a feature costs; RGP
says why.

## Capture: works with RADV, no extra software (checked 2026-12-07)

Mesa's RADV writes RGP captures itself. Checked on Fedora 45, Mesa
26.2.8, RX 6800 (NAVI21), Godot 4.7.2 Vulkan (Forward+), as a normal user
(no root, no kernel options):

```
MESA_VK_TRACE=rgp MESA_VK_TRACE_FRAME=230 \
  <godot> --path . --fixed-fps 60 --disable-vsync -- --windowed --background \
  --bench=4 --bench-quick \
  --banner="Claude: RGP capture of the bench pose (about 25 s)" --banner-seconds=25
```

- RADV prints `radv: Thread trace support is enabled (... instruction
  timing: enabled, cache counters: enabled, queue events: enabled)` and
  `RGP capture saved to '/tmp/<exe>_<date>_frame231.rgp'`. The file goes
  to `/tmp` (no setting for the folder) and is ~40 MB.
- `MESA_VK_TRACE_FRAME=N` names the file `frameN+1`; it is one frame.
- **Frame choice:** the bench starts after process frame 120, waits 30
  warm-up frames and then samples the grass for `--bench` × 60 frames, so
  with `--bench=4` frames ~151–390 show the bench pose with the grass
  (time frozen, so every one of them is the same frame). Frame 230 is in
  the middle. The without-grass step follows, so don't pick past ~390.
- Antialiasing: the project's own is 4x MSAA (`msaa_3d=2`), so no
  `--msaa` flag is needed for the G-T2 capture.
- Other triggers: `MESA_VK_TRACE_TRIGGER=<file>` captures the next frame
  once the file exists (for the normal game: `touch` it at the pose you
  want); `MESA_VK_TRACE_PER_SUBMIT=1` traces per queue submit instead of
  per frame.
- Thread tracing adds overhead: the bench numbers of a capture run are not
  comparable with normal runs. Bench without `MESA_VK_TRACE`.
- `*.rgp` is gitignored; captures stay local
  (`docs/perf/2026-12-07-rgp-capture/bench-pose-frame231.rgp`).

## Analysis: RGP is a GUI only, read out by `tools/rgp_read.py`

RGP itself (part of AMD's Radeon Developer Tool Suite, Linux `.tgz` from
https://gpuopen.com, release notes on
https://github.com/GPUOpen-Tools/radeon_gpu_profiler/releases; v2.7.1,
2026-10) only opens captures in its GUI: it has no command line export,
and the suite's other command line tools only capture. Unpack the suite
to `~/apps/rdts` (the tools' default) and run `./RadeonGPUProfiler
<file>.rgp` to look yourself.

**Reading it automatically:** `tools/rgp_read.py` runs RGP on a virtual
X display (Xvfb, private D-Bus session, nothing on screen, a temporary
HOME so your RGP settings stay as they are) and reads its widgets through
the accessibility interface (AT-SPI); clicks RGP must see as real go to
the virtual display through XTest. ~20 s per call.

```
tools/rgp_read.py events  <capture>.rgp [--out events.json]
tools/rgp_read.py event   <capture>.rgp 200 [--filter 0xfbc2076f5ad4511a] [--stage FS] [--out e200.json] [--shot DIR]
```

- `events`: all events of the frame with duration and work duration (the
  Most expensive events table, its histogram range widened to all).
- `event`: the side panel's workload (durations, wave counts, shaded
  pixels, `pixels_per_ps_wave`), the per-stage VGPR/SGPR/occupancy table,
  the Instruction timing statistics, every ISA row (hit count, cost %,
  latency) and the cost summed by kind (VALU, waits on `vmcnt`/`lgkmcnt`,
  loads, SALU, export).
- Not readable as text: the drawn parts (timelines, the occupancy graph,
  the latency bars' hidden/unhidden split, the *Hardware utilization*
  bars per unit). `--shot DIR` saves screenshots of the virtual screen
  for those, `event<ID>-instruction-timing-end.png` with the side panel
  scrolled to the utilization bars; a failure saves one to
  `/tmp/rgp_read_failure.png`.

How it works around two obstacles: AMD's bundled Qt is built without the
accessibility bridge, so RGP runs on the system's Qt 6
(`LD_LIBRARY_PATH`; RGP uses RUNPATH); and the private D-Bus session
can't activate the accessibility services itself, so the tool starts
`at-spi-bus-launcher` and `at-spi2-registryd` directly. Needs Xvfb,
at-spi2-core, python3-pyatspi, libXtst, the system Qt 6 and ImageMagick
(all present on Fedora 45 here).

What to read for each pass (pane names from RGP 2.7.1's bundled help,
`help/rgp/`):

- **Overview → Frame summary**, **Most expensive events**, **Barriers**:
  the frame's duration, which draws/dispatches dominate, time in barriers.
- **Events → Event timing**: every draw/dispatch with its duration,
  groupable by command buffer or pass; the shadow cascades, depth
  prepass, opaque pass and flower cards are found here.
- **Events → Wavefront occupancy**: waves over the frame. *Color by
  pass* separates the passes; *Color by limiting factor* shows what caps
  each shader's occupancy (VGPRs, LDS, …); gaps where the GPU sits partly
  idle between small draws (the flower cards' per-chunk draws, the
  blades' segment tiers) show here. The **cache counters** (RDNA 1 and
  newer; RADV's captures include them) are graphed under it.
- **Events → Pipeline state** (select a draw, then a stage, Information
  tab): wave activity of the draw and the VGPR/SGPR count (allocated in
  parentheses), from which the theoretical waves per SIMD follow.
- **Events → Instruction timing** (select a draw): average issue latency
  per ISA instruction. Long waits after `s_waitcnt vmcnt` mean texture or
  memory bound, on exports (`exp`) export bound; dense VALU with short
  latencies means ALU bound.

What RGP shows that RADV doesn't support: the per-instruction *Average
active lanes* (RX 9000 and AMD's shader instrumentation only).

Register counts without RGP: `tools/rgp_code_objects.py <capture>.rgp`
reads the code objects RADV embeds (every pipeline alive at capture
time) and lists VGPRs, SGPRs, wave size, LDS and scratch per stage, with
a guess at the `.gdshader` from literals in the ISA. It needs only
Python. `RADV_DEBUG=shaderstats` prints the same and more, but Godot
compiles on several threads and the output interleaves mid-line, even
with the worker pool cut to one thread.

Per-pass durations without RGP: Godot's own render timestamps (`Render
Shadows`, `Render Depth Pre-Pass`, `Render Opaque Pass`, …) are shown per
pass in the game's perf panel (`scripts/PerfPanel.cs`).
