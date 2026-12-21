Work on the open cloud to-dos and one flaky test, on the branch godot-4.8
(HEAD ac801b9 or later, clean, not pushed). Godot 4.8 is at
~/projects/Godot_v4.8/Godot_v4.8-stable_mono_linux_x86_64/Godot_v4.8-stable_mono_linux.x86_64.

Read first: CLAUDE.md; docs/sky-todo.md → "3. Clouds"; docs/todo.md →
"Known bugs"; docs/volumetric-clouds.md (SunshineClouds3 only now, incl.
"Cloud shadows on the meadow"); addons/SunshineClouds3/VENDOR.md ("Our
changes"); docs/clouds3-lighting-cache.md; scripts/Clouds.cs,
scripts/VolumetricClouds3.cs, scripts/CloudShadows.cs,
shaders/cloud_shadow.gdshaderinc.

Where things stand (2026-12-21):
- SunshineClouds3 is the only cloud system. SunshineClouds2, the photo
  clouds and the towers are removed (b0ec470, e864ce4); `CloudMode` is gone
  (3a44716): `Clouds.Shown`, `--clouds=on|none`. The grass bench starts with
  the clouds off (budget 0.53 ms, grass ~0.49); screenshots and the game
  show them. F7 → Sky → "Clouds: …" rows (scheme "clouds3:").
- Defaults the user picked (c9330b4): full resolution, interlace 8, 400
  max steps, 3 sun samples; clouds 2.54 ms over a clear sky.
- Cloud shadows on the meadow (79f9be7): our terrain, grass, flowers and
  boulders (a0fd415, own shader) read the addon's sun-space shadow map via
  `cloud_sun()` and dim only their direct sun; the addon's screen-space
  shadows are off while ours are on. Fade below 10° sun height (4dc9dc8;
  options and reasoning in docs/perf/2026-12-21-cloud-shadow-low-sun/).
- The exit segfault went away with the photo-cloud removal (0 of 26 runs);
  the smoke `origin` "player jumped" was a test bug, fixed (343c6ac).

Open, in a sensible order:
1. **Flaky trample unit test** (docs/todo.md → Known bugs): reproduce in a
   loop, find the timing dependence, fix the right side (test or game).
2. **Cheaper cloud shadows in the grass** (sky-todo): clouds-on grass cost
   0.535 vs 0.49 ms off; try the map read per vertex / per blade. Measure as
   a performance change with `--clouds=on` (and the normal clouds-off bench
   for the budget). No ceiling for the clouds-on cost, but bring it down.
3. **Lighting cache** (Tailfin step 4, docs/clouds3-lighting-cache.md:
   measured, not built): the main lead for cheaper clouds. Decide with the
   user before building (large change to the addon's march).
4. **Motion checks** (sky-todo "Clouds: check in motion"): the user's;
   give them the launch commands (no `--background`) and wait for verdicts:
   interlace 8 (fallback 4, +0.85 ms), cloud shadows (match, drift, pop on
   map re-render), long evening shadows, Tailfin step 5 frame reuse.
5. Lower priority: "Look test: diffusion img2img" (reword for SC3 or drop),
   "Cloud phase function" (dormant: only for our own march).

Working notes:
- After editing a .glsl, run `<godot> --headless --path . --import` before a
  game run, or the old shader is measured.
- Benches are invalid while other programs load the GPU
  (/sys/class/drm/card1/device/gpu_busy_percent).
- A Godot editor open while addon files change drops the addon's GDScript
  classes: ask the user to close it first.
- Bench only the steps you change; no full or breakdown bench without the
  user's OK. Open before/after screenshots for the user.
- You may delegate to Opus subagents, one task per agent; only one may run
  Godot at a time. Commit each finished task; don't push.
