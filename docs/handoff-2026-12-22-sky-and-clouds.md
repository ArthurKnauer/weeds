# Handoff 2026-12-22: sky, clouds, sun shafts

Branch `godot-4.8` (HEAD 2ebe7b5 or later, clean); `main` was fast-forwarded
to it. Nothing is pushed. Godot 4.8 is at
`~/projects/Godot_v4.8/Godot_v4.8-stable_mono_linux_x86_64/Godot_v4.8-stable_mono_linux.x86_64`.

Read first: `CLAUDE.md`; `docs/sky-todo.md` (sections 1, 1b, 2, 3);
`docs/hillaire-sky-plan.md` ("As built" notes); `docs/volumetric-sun-shafts.md`;
`docs/visual/2026-12-22-shaft-conditions/notes.md`; `docs/clouds3-evolution.md`.

## Done in the last session (2026-12-21/22)

- Grass: flaky trample test fixed; cloud shadow read once per blade.
- Terrain: far ring to 2.4 km (winding bug fixed, cheaper far shading), far
  ground past the ring takes the terrain's colour (`shaders/far_meadow.gdshaderinc`).
- Clouds (SunshineClouds3): adaptive march step (−0.65 ms), Earth curvature,
  coarse light grid prototype (`light_cache`, off), lower interlace while
  turning (off), evolution with the wind (coverage evolution + shear/lift,
  on; `--cloud-time`), seed + coverage in the pause menu (World tab).
- Sky: Hillaire 2020 is the only sky (old sky removed): C# `Atmosphere`
  model, GPU LUTs, sky-view, sky light for grass/ambient/clouds, aerial
  perspective froxels (96×54×32) with cloud shadows, per-channel haze,
  weather presets, exposure over the day, physical moon (phases) and
  catalogue stars (Yale BSC5).
- Sun shafts: screen-space shafts kept (user decision). World-space
  shafts (cloud-shadowed AP on the sky) built but no visible bands; debug
  views (`--debug-view=shaft-slice|shaft-froxel|shaft-ray|shaft-sky|shaft-map`,
  `--shadow-test=`) proved the chain works: the shafts exist in the air but
  change the final sky by < 1 brightness level between columns.
- README cut to 4 sentences + 2 screenshots.

## Working style the user wants

Orchestrate: one subagent per task (Opus), one at a time when it runs
Godot; research-only agents may run in parallel. Each agent commits its own
work (no push), measures per CLAUDE.md, takes before/after screenshots;
the orchestrator opens them with `xdg-open` and reports concisely.

## Known doc drift to tidy

`docs/sky-todo.md`: section 1 step 1 ("Read the reference code") is done
but unticked; cloud next-steps 3 and 4 were done by the Hillaire loose ends
(acc80bc, db8e1b8) except motes (left out on purpose).
