Work on the to-do "SunshineClouds3 only: remove the other cloud types,
clean up the F7 panel" in docs/sky-todo.md (section "3. Clouds", first
item), on the branch godot-4.8 (HEAD d97cc40 or later, clean, not pushed).

Read first: CLAUDE.md, that to-do item (seven steps, one commit each, and
the user's answers of 2026-12-21), docs/clouds-removal-inventory.md (what
goes, what stays and why), docs/volumetric-clouds.md → "SunshineClouds3",
addons/SunshineClouds3/VENDOR.md ("Our changes"), scripts/Clouds.cs,
scripts/VolumetricClouds3.cs, scripts/GameTuningPanel.cs,
scenes/main_tuning.json. Godot 4.8 is at
~/projects/Godot_v4.8/Godot_v4.8-stable_mono_linux_x86_64/Godot_v4.8-stable_mono_linux.x86_64.

Where things stand (2026-12-20/21):
- SunshineClouds3 got all five Tailfin steps or their outcome (distance
  LOD, light from our sky, scattering orders, lighting cache measured and
  not built, sturdier frame reuse), fixed-overhead fixes, the wind fix
  (8 m/s with our wind), an origin-shift fix and GPU release on exit.
  All are on by default; the sky-todo item records each with numbers.
- The game starts with SunshineClouds3 at 18:30; benches, screenshots and
  tests still use the photo cards (Clouds._mode, 13cc035). Step 1 changes
  that.
- Cloud quality default: `interlace=2,raymarch_resolution=2` (the cheap
  8/4 was rejected as too soft; it was steady in motion). The user wants
  MORE detail: five presets with cost and crops in
  docs/perf/2026-12-20-clouds3-more-detail/ (preset 2, finer steps and a
  later detail fade, +2.7 ms, is the cheapest visible gain; full
  resolution costs +8–10 ms and barely shows in stills). The user picks
  once the F7 rows (step 2) let them compare live. Sun samples stay at 4
  (the user saw no gain from 5–8).

The user's answers: no "none" cloud mode for the player (a bench-only
clouds-off switch stays, also as the clear-sky reference); delete the docs
of the removed systems and tools/cloud_volumetric_compare.sh; the grass
bench runs with clouds off.

Known, not part of this task: a segfault at exit about 1 run in 3 after
origin + teleport steps, in .NET's "Disposing tracked instances", older
than SunshineClouds3 (needs a Godot build with debug symbols); the smoke
test's origin step sometimes fails "player jumped" (flaky). Add them to
the to-do if the user agrees.

Working notes from this session:
- After editing a .glsl, run `<godot> --headless --path . --import`
  before a game run: a normal run doesn't reimport shaders and measures
  the old one.
- Benches are invalid while other programs load the GPU (check
  /sys/class/drm/card1/device/gpu_busy_percent; Firefox did it once).
- A Godot editor open while addon files change drops the addon's GDScript
  classes from the class cache: ask the user to close it first.
- Open before/after screenshots for the user (CLAUDE.md "Show the user
  the images"), and look at them yourself before calling a change good.
- Commit each step the user accepts; don't push.

You may delegate to Opus subagents, one task per agent; only one may
launch Godot at a time (single GPU). Stop and ask the user before any
full or breakdown bench, and after step 2 so they can compare the cloud
settings in F7.
