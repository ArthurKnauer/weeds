# First-goal effect warmup — 2026-11-08

The first score constructed three GPU particle systems, gradients, meshes,
materials and an audio player, and first used the scored ball's emissive
material. The firework and goal/cheer audio **streams were already loaded at
startup**. The measured problem was first-use work, rather than a sound file
being read on every goal.

`Goals` now prepares two reusable celebrations at startup. Each renders all
three bursts transparently, with emission disabled by a uniform, for six
frames in the current camera's view. Audio playback is primed at -80 dB.
Actual celebrations restore the original colours, brightness, volume and
0 / 0.21 / 0.67 s timings. Idle instances stop processing and hide their
particles. A third simultaneous celebration can grow the pool instead of
interrupting an existing one. Instances also follow floating-origin shifts.

`Pumpkins` creates the goal-glow material when spawning the ball. An invisible
copy of the ball mesh warms that material's shader in the active camera's
view for six rendered frames, independent of the ball's own visibility.
The temporary copy is removed afterwards; early scene removal is handled.
The scored ball's physics are unchanged.

## Measurements

Godot 4.7.2 Mono, Forward+ Vulkan, AMD Radeon RX 6800 (RADV NAVI21),
1600×900 window, VSync disabled, fixed simulation at 60 FPS. Two separate
processes before and after, using the existing driver shader cache.
Baseline production code: commit `32911d3`; the same measurement fixture
was used before and after. Final checks additionally verify the two prepared
nodes are reused across three goals and all bursts become visible.

The targeted probe freezes the match, moves the camera in front of a real
goal, moves the keepers away, and scores through `Pumpkins._PhysicsProcess`.
Grass keeps submitting the new camera view. Twenty idle GPU frames provide
the no-celebration baseline; the first 120 celebration frames provide its
GPU median. A total of 180 celebration frames record render CPU and wall-frame peaks.
Screenshots are taken at celebration frame 48; readback/PNG saving is excluded
from frame latency. The wall-frame column excludes the synchronous score
call, which is measured separately. The after fixture repeats a third goal
to verify reuse, then checks the slots return idle.

| Measurement (ms) | Before, runs 1 / 2 | After, runs 1 / 2 |
|---|---:|---:|
| First goal synchronous CPU | 29.729 / 28.056 | 4.206 / 4.171 |
| Second goal synchronous CPU | 0.395 / 0.412 | 0.150 / 0.137 |
| First celebration render CPU peak | 1.059 / 1.319 | 0.263 / 0.201 |
| Following wall-frame peak | 1.931 / 2.214 | 1.853 / 1.262 |
| GPU frame without celebration | 0.980 / 0.992 | 0.994 / 0.993 |
| GPU frame with first celebration | 1.034 / 1.016 | 1.021 / 1.017 |
| Celebration GPU cost (difference) | 0.054 / 0.024 | 0.027 / 0.024 |
| GPU frame with grass (budget bench) | 1.534 / 1.533 | 1.534 / 1.536 |
| GPU frame without grass (budget bench) | 0.990 / 0.988 | 0.991 / 0.991 |
| Grass GPU cost | 0.544 / 0.545 | 0.543 / 0.545 |

First-goal CPU work fell by about **85%**. Some first-call work remains in
the wider scoring path. Celebration GPU cost is within the observed run
noise (0.030 ms before, 0.003 ms after); the change does not reduce the
number of visible sparks. Budget-bench noise is 0.001–0.002 ms, with no
material change in steady rendering cost. All four grass budget checks
pass the existing 0.55 ms limit. No shader compilation errors occurred.
Draw-pipeline compilation counters were zero both before and after on this
cached driver; these measurements do not claim to quantify an empty driver
cache. Warmup moves allocation, first calls and shader use to startup.

Raw targeted and budget outputs are saved alongside this file. Some runs
report Godot ObjectDB/resource warnings at immediate test-process shutdown;
those occur with the baseline too. The normal goal-physics test and the goal-effects fixture without fixed FPS
both pass.
No full smoke test was run: gameplay motion and sound remain for the user
to judge in the game.

## Images

Local full-size captures (PNG files intentionally gitignored):

- `celebration-before.png`
- `celebration-after.png`

Both were opened and inspected. The same goal view, two corner bursts and
central burst remain visible. They are not pixel-identical: GPU particle
seeds change when warmup/restart replaces fresh emitters, changing spark
positions and their bloom. The diff changes 283,942 / 1,440,000 pixels
(19.718%), with mean absolute RGB error 1.509 on a 0–255 scale. The goal's
geometry and framing remain the same; most differences outside the sparks
are small bloom/temporal changes. No effect was removed or reduced.

## Reproduce

Build with `dotnet build`, then use
`/home/ak/projects/Godot_v4.7.2/Godot_v4.7.2-stable_mono_linux.x86_64` as `<godot>`:

```sh
<godot> --path . res://tests/run_tests.tscn --fixed-fps 60 --disable-vsync -- --windowed --background --no-focus-pause '--test-filter=Goal effects' --banner='Codex: goal preload measurement (about 10 sec)' --banner-seconds=10
<godot> --path . --fixed-fps 60 --disable-vsync -- --windowed --background --bench=5 --bench-quick --banner='Codex: GPU budget measurement (about 20 sec)' --banner-seconds=20
<godot> --path . res://tests/run_tests.tscn -- --windowed --background --no-focus-pause '--test-filter=scoring preserves' --banner='Codex: goal physics check (about 10 sec)' --banner-seconds=10
```

Add `--goal-perf-capture=/absolute/path.png` after `--` in the first command
to save the celebration image. The fixture caps normal test runs at 60 FPS
when the engine's `--fixed-fps` argument is absent, then restores the cap.
