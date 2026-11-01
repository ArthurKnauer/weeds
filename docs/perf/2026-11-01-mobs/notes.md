# Mobs: what the 50 wandering placeholders cost

Task 6 of `docs/mobs.md`. The bench got a `mobs` step (`GrassBench`,
`--bench-steps=mobs`) that hides the `Mobs` node for its 5 s, so the frame
with and without the mobs is measured the same way as the other features.
The mobs are no part of the grass, so the step runs only when named: it is
in neither the default `--bench` nor `--bench-breakdown`.
Time stands still during the bench, so the mobs stand frozen in one pose;
that doesn't change what they cost on the GPU.

## Setup

AMD Radeon RX 6800 (RADV NAVI21, Vulkan, Linux). `dotnet build`, then
`--fixed-fps 60 --disable-vsync -- --windowed --bench=5 --bench-steps=mobs`
(with grass, without grass, without mobs, with grass again; 300 frames per
step, GPU medians), 1600x900 window, banner shown, two runs each. No
SHADER ERROR lines in any run; all exited 0 (grass within budget). One run
of each pair printed Godot's `1 ObjectDB instance was leaked at exit`
warning at quit, the other didn't.

## Result: 50 mobs (default)

| GPU median | run 1 | run 2 |
|---|---|---|
| frame with mobs (bench baseline) | 1.875 ms | 1.876 ms |
| frame without mobs | 1.874 ms | 1.875 ms |
| **mobs** | **0.001 ms** | **0.001 ms** |
| grass | 0.501 ms | 0.501 ms |
| budget (grass <= 0.55 ms) | OK | OK |

Noise: the baseline's before/after steps differ by 0.001–0.002 ms, and the
grass repeats to 0.001 ms. A third run (50 mobs, from a botched attempt at
the no-shadows run below, so the default code) read 0.005 ms: the mobs cost
about 0.001–0.005 ms, at the noise floor and far below the plan's 0.05 ms
threshold. No shadow-cascade work needed.

## Scaling: 1500 mobs (`--mob-count=1500`)

| GPU median | 1500 mobs | 1500 mobs casting no shadows (temporary hack) |
|---|---|---|
| frame with mobs | 2.053 / 2.053 ms | 1.915 / 1.916 ms |
| frame without mobs | 1.872 / 1.872 ms | 1.871 / 1.872 ms |
| **mobs** | **0.181 / 0.182 ms** | **0.044 / 0.044 ms** |
| grass | 0.504 / 0.504 ms | 0.501 / 0.503 ms |

(A third 1500-mob run read 0.178 ms.) The "no shadows" column was a local
edit that set the mob instance's cast-shadows setting to off, measured and
reverted (not committed).

- The cost grows linearly: ~0.12 µs a mob, so 50 mobs ≈ 0.006 ms, which
  matches the measurement above.
- **Three quarters of it are shadows** (0.14 of 0.18 ms). The MultiMesh is
  one instance with one AABB around all the mobs (up to ~420 m across), so
  Godot can't cull it per cascade: every mob is drawn into every split of
  both shadow-casting directional lights (`Sun`, 120 m shadow distance,
  and `CanopySun`, 105 m), including the ~65 % of the disc's mobs that
  stand beyond the shadow distance (area 15–120 m vs 15–200 m) and can't
  cast a visible shadow at all. The colour and depth passes (0.044 ms) are
  cheap: 1500 × 416 triangles.
- **For herds (not done, findings only):** if a few thousand fauna
  instances are ever wanted, split the MultiMesh before anything else:
  either a near set (within the shadow distance, casting shadows) and a far
  set (`ShadowCastingSetting.Off`), or per-chunk MultiMeshes with their own
  AABBs so the cascades cull them (as `Boulders.cs` does). Either would
  remove most of the 0.14 ms at 1500. LODs aren't the lever: the colour
  pass is already cheap.

## CPU (from task 4, for reference)

The `Mobs` step in the perf panel's CPU section with 5000 mobs
(`--mob-count=5000 --no-focus-pause --perf-dump`, Ryzen 9 7950X): 0.85 ms
in the Debug build, 0.56–0.57 ms with `-p:Optimize=true`; 50 mobs cost
about 1 % of that. No managed allocation per frame. Breakdown and next
steps in `docs/mobs.md`, task 4 notes.

## Image

`--fixed-fps 60 -- --windowed --screenshot` at the default spawn:
`mobs-before.png` with `--no-mobs`, `mobs-after.png` with the default 50
mobs (both local, gitignored; `mobs-after.jpg` committed). Task 4 showed
that `--no-mobs` matches the build without the node pixel for pixel
(`docs/mobs.md`, task 4 notes), so `mobs-before.png` stands for the frame
before the mobs.

`magick compare -metric AE` prints `43.1281 (2.99501e-05)`; counting
directly, 946 pixels differ in any channel, 343 by more than 2 %. All of it
is the mobs:

- **About nine mobs on the horizon band** (y ≈ 400–450: x ≈ 60, 689, 958, 1045,
  1192, 1420, 1524, 1551, 1592), 4–16 px tall each, half hidden in the
  grass, plus single pixels around them (their shadows and the grass
  around them).
- **A faint streak** from the mob at (958, 416) down to the bottom-right
  corner, in single pixels that change by at most 1/255 below y = 480. It
  lies on the line from the sun's spot behind the clouds (≈ 800, 290)
  through that mob: the screen-space sun shafts (on by default), which the
  mob near the sun now blocks a little.

Nothing else changes.
