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
   <godot> --path . --fixed-fps 60 --disable-vsync -- --windowed --background --bench=5
   ```
   Run it twice: the two runs show the noise (usually ~0.01 ms).
2. Apply the change.
3. Run the bench twice again and **check the output for shader errors**. A
   shader that fails to compile draws nothing and looks like a huge speed-up
   (e.g. `return` is not allowed in `vertex()`).
4. Take a before and an after screenshot with the old and the new code
   (`<godot> --path . --fixed-fps 60 -- --windowed --background --screenshot=<path>`) and save them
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
5 s with it again, GPU medians. Time stands still during the bench (as with
T), so every step renders the same frame.
The grass cost includes the GPU-driven field's compute passes: the
viewport's GPU time leaves out compute dispatched before it renders, so
they are timed with GPU timestamps and added (`grass compute` line).
Add `--msaa=4x`, `--screen-aa=smaa` or `--render-scale=1.5` to measure other
antialiasing (the budget only applies to the project's own).
`--bench-breakdown` adds eleven steps to find what to optimise: half render
scale with and without the grass (how much of the grass cost goes with
the pixels), unshaded blades (the
lighting's cost; Godot can't draw only the depth prepass), blades without
anisotropy, transmission, fuzz and rim, or glints, or receiving no
shadows (each through a `BENCH_*` shader define), no flowers, an unshaded terrain, and the directional
soft-shadow filter at quality 1 instead of the project's 3.
On the M5 a run's with-grass frame can drift by up to 1.6 ms between its
start and end (GPU clock state), which moves every step: compare runs whose
two baselines agree (docs/perf/2026-10-22-fuzz-linear-sky).
`--bench-quick` measures only with and without the grass, for sweeps;
`--bench-steps=unshaded,anisotropy` only the named steps (between with and
without the grass and with it again; names in `GrassBench.StepNames`:
`shadows`, `canopy`, `wind`, `fade`, `tufts`, `occlusion`, `shafts`,
`halfscale`, `unshaded`, `anisotropy`, `transmission`, `fuzz`, `glints`, `received`,
`flowers`, `terrain`, `shadowfilter`, `mobs`, `bloom`; `mobs` hides the wandering
mobs and `bloom` the bloom (scripts/Bloom.cs), each only when named, as they
are no part of the grass);
`--segment-tiers=10@6,4@25,2` (segments@end m, …, segments) and
`--tier-height=<m>` override the blades' segment tiers, `--grass-distance=<m>`
their draw distance (`MaxDistance`, 180 m). When
optimising another feature, extend the bench to toggle that feature rather
than measuring by hand.

**Bench only what you change.** Run only the steps that measure the
feature being worked on, plus with and without the grass for the budget
(e.g. for the blade lighting: with/without grass, unshaded blades and the
term changed), not the full `--bench` or `--bench-breakdown`: on the M5 a
breakdown run takes ~6–7 min with Instruments' export, a few steps ~1 min.
Use `--bench-steps`; if no step measures the feature, add one. Running
more than that (a full or breakdown bench, other features' steps) needs the
user's OK first, also when another session's brief asks for it.

**Budget:** the bench compares the grass cost with `GrassBench.GrassBudgetMs`
for this GPU and exits with code 1 when it is over. Run it after any shader
or grass change, not only perf work. When the grass gets cheaper, lower the
budget to about 10 % above the new measurement.

On Metal (Apple GPUs) Godot has no GPU timestamps and the bench reads
0.000 ms: run `tools/metal_bench.sh 5` instead (same flags after the
seconds, e.g. `--bench-quick`). It records the bench with Instruments
(needs Xcode), prints the same steps and checks the same budget. It only
measures on AC power with the thermal state nominal (on battery the noise
was ~10x larger) and exits 3 otherwise; the Mac must be plugged in. Runs
repeat within ~0.15 ms on the grass and ~0.2 ms per feature: repeat runs
for smaller changes.

`--fixed-fps 60` keeps runs deterministic (wind, shader `TIME`); all seeds are
fixed, including the mote particles. Bench and screenshot runs disable player
input; don't change the spawn pose between before and after. Look at the
screenshots, not only the diff: a moved camera differs everywhere.

## Launching the game: say why

The game opens a window in front of the user's work, so every launch made
for them (bench, screenshot, smoke or unit test, recording, a look at a
change) passes a banner saying why and for how long:
`-- --banner="Claude: grass bench before the change (about 2 min)" --banner-seconds=120`.
Estimate the seconds from the run itself: a bench is 10 steps of `--bench`
seconds plus about 10 s, a screenshot about 10 s; a `--write-movie`
recording runs far slower than real time, so time a short one first.
Screenshots hide the banner, so captures match runs without it.

These launches also stay in a 1600x900 window, `-- --windowed` (the game's
flag, after `--`): otherwise the game goes to exclusive fullscreen, which
takes over the user's whole screen. The engine's own `--windowed` does not
work for this (the game never sees it, and as a project setting fullscreen
won over it on macOS). Screenshots are then 1600x900;
compare only images taken the same way (older pairs in `docs/perf/` may be
at another size).

They also run out of the way, `-- --background` (`scripts/BackgroundRun.cs`):
the window starts minimised and never takes focus, the sound is muted and
the mouse is never captured, so a launch doesn't take the user's mouse or
interrupt their work. A 1x1 helper window keeps Godot drawing while the main
one is minimised; screenshots come out pixel for pixel as without the flag
(checked on Linux; on macOS check once before relying on it). Leave it out
only when the user is to watch or play the launch, and for the smoke test
(it checks the mouse capture), which the user runs.

A run of the normal game that measures something (not `--bench` or
`--screenshot`, which do this themselves) also passes `--no-focus-pause`, or
the pause menu opens the moment the user clicks elsewhere and the frames
show the menu.

## Shader varyings: group them

Every varying takes a whole slot, a `float` as much as a `vec4`, and Metal
allows 31 (Godot's built-ins included): past that the shader fails to compile
and draws nothing. Group varyings into vectors wherever they share the
interpolation (`flat` or smooth): floats into the spare `w` of a `vec3`, or
several floats into one `vec2`/`vec4`. Name the parts with `#define`s under
the old names (`#define v_far v_blade_normal_far.w`), so the code that reads
them stays as it is; a vector normal is then `.xyz` and normalizes as before.
New varyings join a group the same way.

Keep a varying on its own only when grouping it is measurably slower (bench
it like a performance change), and say why in a comment beside it. Varyings
in an include shared with other shaders stay as they are unless every shader
using it is changed.

## Tests: run what the change can break

Use judgement; skipping is often right. Say what was run and what was skipped.

**Before any launch** (unit tests, bench, screenshot), name what could
seriously go wrong that only a launch would catch. If nothing comes to mind,
`dotnet build` is the check: fix test expectations the change obviously
breaks by reading them, and say the tests weren't run. Trivial changes (a
default value, a scale factor, disabling a mob kind, flipping a heading,
labels) and pure additions (a debug overlay or view, a new key binding or
preset that leaves existing ones alone) get the build only. Launch when the
risk is concrete: a shader edit (a failed compile draws nothing), perf work,
shared logic many things depend on, or something the user asked to see. A
default-view `--screenshot` is the "does it start and look right" check.

- **Build** (`dotnet build`) after every C# change.
- **Unit tests** (`<godot> --path . res://tests/run_tests.tscn -- --windowed --background`, a few
  seconds, includes CPU/GPU parity shaders): when a change alters existing
  behaviour they cover (LOD plan, settings validation, world noise, wind,
  layouts, mob brains) or a shader function with a parity test, and isn't
  trivial.
- **Perf bench**: for performance, shader and grass changes (above), not
  for an asset swapped for one of the same size and format: show the look
  in screenshots instead.
- **Smoke test** (`res://tests/smoke_test.tscn`, drives the real game with
  emulated input): agents don't run it. The user plays the game after each
  change; say it wasn't smoke-tested. For the user's own runs: only the steps
  the change can affect, with `-- --windowed --only=<steps>`. Startup checks
  always run. By default it plays the soccer game; the steps marked
  *spectator* check the free player (Death in the meadow) and run only with
  `--spectator` (`-- --windowed --spectator --only=<steps>`), so the full
  smoke test is two runs, with and without it. A step of the other mode, or
  an unknown name, in `--only` is reported before anything runs.

  | step        | mode | covers                                               | run after changes to |
  |-------------|------|------------------------------------------------------|----------------------|
  | `motes`     | soccer | motes drift with the wind, height, size uniform    | motes, wind |
  | `blur`      | soccer | motion blur when turning, sharp when still         | motion blur, camera, grass/flower render modes (alpha pass) |
  | `movement`  | spectator | walk, sprint, jump, crouch, fly, footsteps      | player, input, terrain height, footsteps |
  | `origin`    | spectator | floating-origin shift while walking             | floating origin, player, streaming |
  | `teleports` | spectator | far teleports, bounded chunk streaming, terrain follows | streaming, chunks, floating origin, terrain |
  | `boulders`  | spectator | a tall boulder blocks the player, a low one is walked over | boulders, player, ground |
  | `lighting`  | soccer | the sun position turns the sun, presets keep it    | sun position, lighting presets |
  | `menu`      | soccer | pause menu widgets (through the cogwheel), antialiasing options, no flying in the match | settings menu, input, antialiasing |
  | `tuning`    | soccer | tuning panel cursor, number fields, popups, wheel, Esc order | tuning panel, mouse capture |
  | `shading`   | soccer | P / Shift+P step through the shading views, Ctrl+P restores | shading views, debug_view include, input |
  | `audio`     | soccer | wind audio survives a 300 ms main-thread hitch     | wind audio, audio threading |
  | `time`      | spectator | T freezes the world (identical frames), the player still walks | stop time, player, anything driven by the frame step |
  | `run`       | soccer | WASD runs the human's figure at 1.5 times an NPC's pace, the view follows it | soccer human, player's soccer input, pace, camera |
  | `jump`      | soccer | Space lifts the figure (and the view) and lands it | jumps and headers, soccer human |
  | `slide`     | soccer | RMB slides the figure several metres, it gets up   | slide tackles, soccer human |
  | `pass`      | soccer | a tap of LMB with the ball at the feet passes to the team-mate in front | tap pass, kicks, pass choice, ball contact |
  | `kick`      | soccer | hold and release LMB: half and full charges kick at their speeds | charged kicks, kick speeds, ball contact |
  | `team`      | soccer | Esc → cogwheel → Match → Play for switches the team (the figure, the view) and back | team switch, settings menu, soccer human |
  | `kidmenu`   | soccer | Esc opens the kids' menu, a team head restarts the match (score 0 : 0, kick-off) and closes the menu, the arrow and Esc resume, Esc in the cogwheel's menu goes back | kids' menu, settings menu, new match, mouse capture |

  Skip it entirely when the change is minimal, confined to shaders or
  rendering (the perf bench and screenshot diff cover those), a pure addition
  (debug overlay, tool), or when it would be superfluous for another reason.
  Run all steps only for broad changes (scene structure, autoloads, engine
  upgrade) or when asked.

## Checking the result

- **Motion** (sway, wind, animation): the user judges it in the game. No
  `--write-movie` recordings or frame-diff checks of how it looks; hand over
  with the toggle key and what to look for.
- **Images**: open every image made for the user to judge with
  `xdg-open <file> >/dev/null 2>&1 &`, and name its full path.
- **Lighting artifacts**: reproduce them across sun positions
  (`--sun=h,month,lat`) before blaming the data; isolate terms under the
  lighting where the artifact shows most.

## UI: do it properly

Even when it takes more work: put controls in the tab or section they
belong to (create one if needed), fix overflow, ordering and labels, and
check the result in a screenshot (`--tune`, `--menu`).

## Working with the user

- **Missing packages or tools**: ask the user to install them (name the
  install command) instead of designing around them.
- **"Write it to a doc"** means a `.md` file under `docs/`.

## Delegating to agents

Decide by default; the user may overrule ("keep it cheap", "ask me first",
"one session").

- **Inline** for small or medium work, work the user may want to steer
  mid-way (design, look, open questions), or work that builds on this
  session's context.
- **One agent per task** for a chain of large tasks, each filling much of
  a context, with a plan doc to hand over through (each agent ticks its
  task and adds a notes section for the next). It buys a fresh context per
  task, not fewer tokens: each agent re-reads the plan and the code cold.
- **Parallel agents** only for independent tasks (different files, nothing
  shared): the one case that saves time.
- **Before handing out a chain**, read all its tasks and ask the user the
  questions they raise (numbers that can't work, choices left open):
  agents can't ask while they work. Commit after each task and check the
  commit before starting the next.

## Godot pitfalls

- **Binary** (this machine):
  `/home/ak/projects/Godot_v4.7.2/Godot_v4.7.2-stable_mono_linux.x86_64`.
  Run `dotnet build` first, or Godot runs the stale assembly. Tests need a
  display (Vulkan).
- **New scripts or assets added outside the editor**: refresh the import
  cache with `<godot> --headless --path . --editor --quit-after 200` (not
  `--import --quit`, which exits before GDScript global classes are
  registered).
- **Headless editor runs re-save the scripts open in the user's editor**
  with tabs: afterwards check `git status`, and `git checkout` every file
  you didn't edit whose `git diff -w` is empty.
- **The open editor never re-reads `project.godot`**: after changing it
  (shader globals, settings), tell the user to restart the editor before
  saving or pressing Play. Otherwise shaders using a new global fail in the
  editor, and its next save strips their `shader_parameter/` lines from
  `scenes/main.tscn` (the grass turns flat and dark: check
  `git diff scenes/main.tscn`).
- **An editor left open since before an addon arrived** empties
  `.godot/global_script_class_cache.cfg` on every `dotnet build`: rebuild
  the cache after building until the user restarts it.
