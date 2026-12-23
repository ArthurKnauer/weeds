# Handoff 2026-12-23: time of day, night, clouds

Follows `docs/handoff-2026-12-22-sky-and-clouds.md`. Branch `main`, all work
committed, nothing pushed (never push: the user does that). The queue is empty;
no agent is running. `project.godot` has one uncommitted line from the user's
editor (`[editor] movie_writer/movie_file`): leave it in the tree, keep it out
of commits.

Read first: `CLAUDE.md`; `docs/sky-todo.md` (sections 2 and 3, annotated per
item); `docs/clouds-indirect-light-todo.md`. Each item below has a `notes.md`
under `docs/visual/` or `docs/perf/`, dated 2026-12-22 or 2026-12-23.

## Done (922c394..f347c88)

- **Time:** the day runs (`--day-length`, 0.1 min to 24 h, 0 = stop, the
  default). T stops sun, moon and stars only; Shift+T is the full freeze that
  benches and tests use. Fast days (< 10 min) redraw the sky's ambient in real time.
- **Night:** moonlit haze and sky light, Purkinje shift, Milky Way, dark
  adaptation and starlight without a moon, moon age in F7.
- **Exposure:** the camera multiplier counts once in the sky's ambient; the
  evening falls steadily; sunset default lowered; eye adaptation (on in play,
  off in automated runs); clouds and haze follow the exposure.
- **Clouds:** low-sun tint by height, undulating bases, octave warp, no glow of
  sun or moon through thick cloud, no tear at origin shifts.
- **Haze:** one lookup for ground, sky and clouds, with a numeric parity test.
- **Small faults:** haze/ground step at origin shifts, the 2.4 km edge, the
  one-frame step at sunset, glints changing at shifts.
- Motes off by default. `docs/licences.md` records what is licensed how.
- **Built, off by default:** long sun path (`light_cache`), droplet phase
  function, no repeating pattern.

F7 controls are in tab Sky ("Sun position", "Clouds: look / layer / quality and
cost"), all saved, most with a command-line flag.

## The user's decisions and taste

- Dark cloud undersides look very bad to them. The long sun path stays off until
  the indirect light exists and they prefer it in a side-by-side.
- Afterglow, less pink far clouds and night blue: fine as they are.
- Moonlit night brightness stays at 1.0. Look changes should get an F7 control.
- Not selling the game for now, but keep `docs/licences.md` up to date. The
  tansy cards are a placeholder.
- They chose no pinned agent definitions: pick a fitting model per task.

## Open

Not queued; the user has not chosen the next one yet:

1. **Indirect light in the clouds** (postponed by the user; the biggest visual
   step): `docs/clouds-indirect-light-todo.md`.
2. **Sun shafts through cloud gaps** (sky-todo 1b item 8): too faint when last
   tested. Exposure, haze and clouds changed since, so look again before building.
3. Grass at 23 h costs about 0.61 ms against the 0.52 ms budget, which was set at
   golden hour. Decide first whether the budget applies at night.
4. Small: stars may show faintly through full cloud cover (not traced); clouds
   past about 50 km too bright in moonless twilight; on days of seconds a small
   cloud flash at dawn and a sky dip at about 21.8 h and 2.2 h; smoke step `time`
   failed once (13.5) and never again in 12 runs.
5. Only if needed: cloud speed-ups, the offline diffusion look test. The two
   Tailfin headings in sky-todo are still open though most items are settled.
6. `docs/todo.md` (grass look and performance) was not touched.

Waiting for the user to play and say: is the meadow too dark at sunset (F7
"sunset brightness", about 1.45 is the previous look); is thick cloud in front
of the sun too dark (`CLOUD_DIFFUSE_DEPTH`); does Shift+T get in the way when
sprinting; do they like the patterned far ground from high up.

## Working style

- Orchestrate: one subagent per task, one at a time when it runs Godot; docs or
  research agents may run in parallel. Agents commit their own work by path,
  measure per CLAUDE.md and take before/after images; the orchestrator opens them
  and reports briefly in plain words.
- Commit trailer: follow the current session's attribution reminder.
- Tell every agent:
  - Copy `settings.cfg` and `tuning.cfg` (`~/.local/share/godot/app_userdata/Endless Meadow/`)
    before launching, don't let runs save them, compare at the end. An early
    run overwrote the user's settings.
  - Never stop a Godot process it did not start.
  - After editing the clouds' or Purkinje `.glsl`, run `<godot> --headless --path . --import`.
    The importer misses changes in included files: delete the shader's
    `.godot/imported/<name>.glsl-*` first.
  - Smoke step `tuning` stops at its mouse-look check under `--background`.
