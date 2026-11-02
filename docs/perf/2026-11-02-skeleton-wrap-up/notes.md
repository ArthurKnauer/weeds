# Skeleton wrap-up: mobs after the attack, stomp and acts

Task 23 of `docs/spooky-mobs.md`: the `mobs` GPU step and the CPU at 1500
mobs after tasks 19–22 (collapse removed, LMB stun with the rig's shock
layer, stomp and squash, acts), measured the same way as task 18
(`docs/perf/2026-11-02-mob-collisions/notes.md`) and compared with its
*after* numbers. Not a performance change, so no before/after pair: the
comparison is with task 18's code (commit `3182e8d`), measured earlier the
same day.

## Setup

Ryzen 9 7950X, AMD Radeon RX 6800 (RADV NAVI21, Vulkan, Linux), Debug build
(`dotnet build`), code at `baf6a94` (task 22) plus docs.

- **GPU:** `--fixed-fps 60 --disable-vsync -- --windowed --bench=5
  --bench-steps=mobs` at the default 50 mobs, two runs. No shader errors in
  either log; both exited 0 (grass within budget).
- **CPU:** the `Mobs` line of the perf panel's CPU section,
  `-- --windowed --mob-count=1500 --no-focus-pause --perf-dump` (0.5 s
  window), two runs.

## GPU (`mobs` step, 50 mobs)

| GPU median | task 18 after, run 1 / 2 | now, run 1 / 2 |
|---|---|---|
| frame with grass and mobs | 1.889 / 1.886 ms | 1.889 / 1.888 ms |
| frame without mobs | 1.865 / 1.857 ms | 1.868 / 1.866 ms |
| **mobs** | **0.024 / 0.029 ms** | **0.021 / 0.022 ms** |
| grass | 0.501 / 0.505 ms | 0.501 / 0.498 ms |
| budget (grass <= 0.55 ms) | OK | OK |

Noise: the with-grass baselines agree within 0.001 ms between the two runs
and within each run (before / after 1.889 / 1.888, 1.888 / 1.887); the mobs
line differs by 0.001 ms. Unchanged: tasks 19–22 changed no shader and draw
the same mobs (time stands still during the bench, so no act, stun or
squash is in these frames).

## CPU (`Mobs` line)

| mobs | task 18 after (runs) | now (runs) |
|---|---|---|
| 1500 | 1.33, 1.17 ms | 1.31, 1.30 ms |

No measurable change: the runs fall within task 18's spread. At the default
spawn (15–200 m) no skeleton is within the 15 m mimic radius, so nobody
acts, and nobody is stunned or squashed: this measures the extra branches
per mob (the squashed and attack checks, `MobActs.Step`), not an act's,
shock's or squash's own cost (by estimate a few µs at most; no bench step
measures them, see `docs/todo.md`). `Player controller` 0.01–0.02 ms;
managed allocation 3.6 KB/frame, as before (not the mobs').

## Image

`--fixed-fps 60 -- --windowed --mob-near --screenshot=near.png` (local,
gitignored): it starts and looks right, a dozen skeletons at 5–30 m, the
hint bar shows "LMB attack". Against task 18's `near-after.png`
(`magick compare -metric AE`: 8202 pixels, 0.57 %) the differences are only
(1) the hint line, which gained "LMB attack" (task 20), and (2) the four
nearest skeletons on the right, within the mimic radius and in view, which
by 4 s have started acts (task 22; by the look two stand lower with
their skulls tipped, a head bob's knee dip and nod, and one has its arms
out and leans, a waddle), plus the grass around them where
their shadows and the blades they hid moved with them. The farther
skeletons and the rest of the grass match pixel for pixel.
