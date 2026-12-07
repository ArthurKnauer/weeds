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

## Analysis: RGP is a GUI only

RGP itself (part of AMD's Radeon Developer Tool Suite, Linux `.tgz` from
https://gpuopen.com, release notes on
https://github.com/GPUOpen-Tools/radeon_gpu_profiler/releases; v2.7.1,
2026-10) only opens captures in its GUI: it has no command line export.
The suite's other command line tools (`RadeonDeveloperPanelCLI`,
`RadeonDeveloperServiceCLI`) capture, they don't analyse. So a person
reads the numbers out of RGP; Claude can't.

Unpack the suite anywhere and run `./RadeonGPUProfiler <file>.rgp`.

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
