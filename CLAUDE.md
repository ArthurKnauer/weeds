# Project rules

## Committing between tasks

When a new prompt starts a different task (not an iteration on the previous
one), commit the finished previous work first, then start the new task.
Iterations on the same task stay uncommitted until the task changes or a
commit is asked for. Don't push unless asked.

## Performance changes: measure before and after

Every change made for performance gets a before/after GPU measurement, run the
same way both times:

1. **Before** touching code, record the baseline:
   ```
   dotnet build
   <godot> --path . --fixed-fps 60 --disable-vsync -- --bench=5
   ```
   Run it twice: the two runs show the noise (usually ~0.01 ms).
2. Apply the change.
3. Run the bench twice again and **check the output for shader errors**. A
   shader that fails to compile draws nothing and looks like a huge speed-up
   (e.g. `return` is not allowed in `vertex()`).
4. Take a before and an after screenshot with the old and the new code
   (`<godot> --path . --fixed-fps 60 -- --screenshot=<path>`) and save them
   as `docs/perf/<yyyy-mm-dd>-<short-slug>/before.png` and `after.png`, with
   a short `notes.md` beside them: what changed, the bench numbers (setup,
   before/after table, noise) and the image diff. Diff
   the two: identical builds match pixel for pixel, so any difference is
   real and must be explained unless the change is meant to alter the image.
5. Report a before/after table (feature cost, frame with and without the
   feature) plus the noise and the image diff.

`docs/perf/` and `docs/visual/` have a `.gdignore` so Godot does not import
the screenshots. Their PNGs are gitignored (~2 MB each, near-incompressible
grass): the full pair stays local for the diff. To commit an image for
illustration, add a JPEG (`magick in.png -quality 85 out.jpg`, ~0.3 MB) or a
small PNG crop (`git add -f`), and keep the diff result in `notes.md`.

Name compared images by what they show first, then before or after:
`morning-before.png` / `morning-after.png`, not `before-morning.png` /
`after-morning.png`. Sorted alphabetically, each pair then sits side by side,
which makes browsing and flipping between them easy.

`--bench=5` (`scripts/GrassBench.cs`) measures the Grass node: 5 s with it,
5 s without, 5 s with it casting no shadows, 5 s without the canopy shadow,
5 s without the wind simulation, 5 s with the other near fade mode (pixel
dither / MSAA coverage), 5 s without tufts, 5 s without occlusion culling,
5 s with the sun shafts switched the other way (off: they are on by default),
5 s with it again, GPU medians.
The grass cost includes the GPU-driven field's compute passes: the
viewport's GPU time leaves out compute dispatched before it renders, so
they are timed with GPU timestamps and added (`grass compute` line).
Add `--msaa=4x`, `--screen-aa=smaa` or `--render-scale=1.5` to measure other
antialiasing (the budget only applies to the project's own).
`--bench-quick` measures only with and without the grass, for sweeps;
`--segment-tiers=10@6,4@25,2` (segments@end m, …, segments) and
`--tier-height=<m>` override the blades' segment tiers, `--grass-distance=<m>`
their draw distance (`MaxDistance`, 180 m). When
optimising another feature, extend the bench to toggle that feature rather
than measuring by hand.

**Budget:** the bench compares the grass cost with `GrassBench.GrassBudgetMs`
for this GPU and exits with code 1 when it is over. Run it after any shader
or grass change, not only perf work. When the grass gets cheaper, lower the
budget to about 10 % above the new measurement.

`--fixed-fps 60` keeps runs deterministic (wind, shader `TIME`); all seeds are
fixed, including the mote particles. Bench and screenshot runs disable player
input; don't change the spawn pose between before and after. Look at the
screenshots, not only the diff: a moved camera differs everywhere.

## Tests: run what the change can break

Use judgement; skipping is often right. Say what was run and what was skipped.

- **Build** (`dotnet build`) after every C# change.
- **Unit tests** (`<godot> --path . res://tests/run_tests.tscn`, a few
  seconds, includes CPU/GPU parity shaders): when a change touches logic they
  cover (LOD plan, settings validation, world noise, wind, layouts) or a shader
  function with a parity test.
- **Smoke test** (`res://tests/smoke_test.tscn`, drives the real game with
  emulated input): only the steps the change can affect, with
  `-- --only=<steps>`. Startup checks always run.

  | step        | covers                                               | run after changes to |
  |-------------|------------------------------------------------------|----------------------|
  | `motes`     | motes drift with the wind, height, size uniform      | motes, wind |
  | `blur`      | motion blur when turning, sharp when still           | motion blur, camera, grass/flower render modes (alpha pass) |
  | `movement`  | walk, sprint, jump, crouch, fly, footsteps           | player, input, terrain height, footsteps |
  | `origin`    | floating-origin shift while walking                  | floating origin, player, streaming |
  | `teleports` | far teleports, bounded chunk streaming, terrain follows | streaming, chunks, floating origin, terrain |
  | `boulders`  | a tall boulder blocks the player, a low one is walked over | boulders, player, ground |
  | `lighting`  | the sun position turns the sun, presets keep it      | sun position, lighting presets |
  | `menu`      | pause menu widgets, antialiasing options             | settings menu, input, antialiasing |
  | `tuning`    | tuning panel cursor, number fields, popups, wheel, Esc order | tuning panel, mouse capture |
  | `shading`   | P / Shift+P step through the shading views, Ctrl+P restores | shading views, debug_view include, input |
  | `audio`     | wind audio survives a 300 ms main-thread hitch       | wind audio, audio threading |
  | `time`      | T freezes the world (identical frames), the player still walks | stop time, player, anything driven by the frame step |

  Skip it entirely when the change is minimal, confined to shaders or
  rendering (the perf bench and screenshot diff cover those), a pure addition
  (debug overlay, tool), or when it would be superfluous for another reason.
  Run all steps only for broad changes (scene structure, autoloads, engine
  upgrade) or when asked.
