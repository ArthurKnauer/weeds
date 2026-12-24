# Project rules

## Committing between tasks

When a new prompt starts a different task (not an iteration on the previous
one), commit the finished previous work first, then start the new task.
Iterations on the same task stay uncommitted until the task changes or a
commit is asked for. Never push: the user does that.

## Subagents: fresh, with a short brief

Start subagents without the conversation's history: give them the task, the
files to read and the rules that matter. Copy the whole conversation (a fork)
only when the task really needs it.

## Performance changes: measure before and after

**The target is the RX 6800 (Linux, Vulkan), nothing else.**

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

**Show the user the images.** After a task that changes the image (a
look change or a performance change with an image diff), open the
before/after screenshots in the default viewer (`xdg-open`) when reporting,
so the user sees them without asking. With options to choose between, take
one screenshot per option and open those too.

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
Shift+T, which freezes everything; Ctrl+T stops only sun, moon and stars), so every step renders the same frame.
The grass cost includes the GPU-driven field's compute passes: the
viewport's GPU time leaves out compute dispatched before it renders, so
they are timed with GPU timestamps and added (`grass compute` line).
Add `--msaa=4x`, `--screen-aa=smaa` or `--render-scale=1.5` to measure other
antialiasing (the budget only applies to the project's own).
`--bench-breakdown` adds twelve steps to find what to optimise: half render
scale with and without the grass (how much of the grass cost goes with
the pixels), unshaded blades (the
lighting's cost; Godot can't draw only the depth prepass), blades without
anisotropy, transmission, fuzz and rim, or glints, or receiving no
shadows, all blades opaque without the near fade's discard (each through a `BENCH_*` shader define), no flowers, an unshaded terrain, and the directional
soft-shadow filter at quality 1 instead of the project's 3.
`--bench-quick` measures only with and without the grass, for sweeps;
`--bench-steps=unshaded,anisotropy` only the named steps (between with and
without the grass and with it again; names in `GrassBench.StepNames`:
`shadows`, `canopy`, `wind`, `fade`, `tufts`, `occlusion`, `shafts`,
`halfscale`, `unshaded`, `anisotropy`, `transmission`, `fuzz`, `glints`, `received`, `nodiscard`,
`flowers`, `terrain`, `shadowfilter`, `bloom`, `glow`, `ring`, `purkinje`, `torch`, `torchshadows`, `bounced`; `bloom` hides our bloom (scripts/Bloom.cs), `glow` Godot's, `torch` lights the torch (scripts/Torch.cs), `bounced` switches the clouds' bounced light (needs `--clouds=on`), `purkinje` the night's Purkinje shift (scripts/PurkinjeShift.cs; it runs only with the sun below 2°, so bench it with `--sun=23,6,52`) and `ring` the terrain's far ring only
when named, as it is no part of the grass);
`--segment-tiers=10@6,4@25,2` (segments@end m, …, segments) and
`--tier-height=<m>` override the blades' segment tiers, `--grass-distance=<m>`
their draw distance (`MaxDistance`, 180 m). When
optimising another feature, extend the bench to toggle that feature rather
than measuring by hand.

**Bench only what you change.** Run only the steps that measure the
feature being worked on, plus with and without the grass for the budget
(e.g. for the blade lighting: with/without grass, unshaded blades and the
term changed), not the full `--bench` or `--bench-breakdown`.
Use `--bench-steps`; if no step measures the feature, add one. Running
more than that (a full or breakdown bench, other features' steps) needs the
user's OK first, also when another session's brief asks for it.

**Budget:** the bench compares the grass cost with `GrassBench.GrassBudgetMs`
for this GPU and exits with code 1 when it is over. Run it after any shader
or grass change, not only perf work. When the grass gets cheaper, lower the
budget to about 10 % above the new measurement.

`--fixed-fps 60` keeps runs deterministic (wind, shader `TIME`); all seeds are
fixed, including the mote particles. Bench and screenshot runs disable player
input; don't change the spawn pose between before and after. Look at the
screenshots, not only the diff: a moved camera differs everywhere.

## Launching the game: say why

**Agents launch through `tools/godot_offscreen.sh`**, never the Godot binary
directly: wherever this file says `<godot>` for a bench, screenshot, unit test
or recording, use the script with the same arguments. It runs the game in a
headless gamescope on the real GPU, so no window opens on the desktop and the
user keeps keyboard and mouse focus (`--background` alone still takes focus
for a moment at startup). It passes on Godot's exit code and sets a data
folder of its own. Still pass `--windowed --background` (size, muted sound).
Launch directly only when the user is to watch or play. The banner is needed
only then. If the script fails, say so; don't fall back to a direct launch.

For direct launches:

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
work for this (the game never sees it). Screenshots are then 1600x900;
compare only images taken the same way (older pairs in `docs/perf/` may be
at another size).

They also run out of the way, `-- --background` (`scripts/BackgroundRun.cs`):
the window starts minimised and never takes focus, the sound is muted and
the mouse is never captured, so a launch doesn't take the user's mouse or
interrupt their work. A 1x1 helper window keeps Godot drawing while the main
one is minimised; screenshots come out pixel for pixel as without the flag.
Leave it out only when the user is to watch or play the launch, and for the smoke test
(it checks the mouse capture), which the user runs.

They also use a data folder of their own, never the player's: set
`XDG_DATA_HOME` to a folder in the scratchpad for the launch (`user://` moves
there: settings, tuning, shader cache). The player's files are read and saved
only by the normal game (`PlayerSettings.PersistIn`), but a launch without
`--background`, or a mistake in that rule, would overwrite them.

A run of the normal game that measures something (not `--bench` or
`--screenshot`, which do this themselves) also passes `--no-focus-pause`, or
the pause menu opens the moment the user clicks elsewhere and the frames
show the menu.

## Shader varyings: group them

Every varying takes a whole slot, a `float` as much as a `vec4`, and the RX 6800
has 32 (`maxFragmentInputComponents` 128, Godot's built-ins included): past that
the shader fails to compile and draws nothing. Group varyings into vectors wherever they share the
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

- **Build** (`dotnet build`) after every C# change.
- **Unit tests** (`<godot> --path . res://tests/run_tests.tscn -- --windowed --background`, a few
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
  | `glow`      | sun and moon leave no glow or disk on an opaque cloud in front of them | cloud lighting, haze, sky disks, bloom, sun shafts |
  | `time`      | Ctrl+T stops sun, moon and stars while clouds and grass go on; Shift+T freezes the world (identical frames), the player still walks | stop time, day clock, player, anything driven by the frame step |

  Skip it entirely when the change is minimal, confined to shaders or
  rendering (the perf bench and screenshot diff cover those), a pure addition
  (debug overlay, tool), or when it would be superfluous for another reason.
  Run all steps only for broad changes (scene structure, autoloads, engine
  upgrade) or when asked.
