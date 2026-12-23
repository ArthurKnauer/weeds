# Refactoring plan, 2026-12-23

Read at 85b7d23, by reading only: nothing was built, run or measured. Line
numbers are from that commit; other work was going on in the same tree.
What was only skimmed is listed at the end.

**Done on 2026-12-23** (`docs/perf/2026-12-23-refactoring/notes.md`): items 1, 2, 3 and 7, and point 1 (the layout
test) of item 10. Of item 1 the unused global `atmo_multiscatter` is left (it is in `project.godot`). The other items are open.

## Overall

The project is in good shape: 16 k lines of C# in small files, the maths apart
from the nodes, shared shader includes, about 190 tests with CPU/GPU parity.
There is no case for a rewrite. The weak spots are where the last days' work
landed (125 commits since 2026-12-20): `SceneSettings` and `VolumetricClouds3`
collect every new sky and cloud setting, one new setting means edits in up to
seven places, and the sky's state travels through statics whose order depends on
the scene tree.

## Summary

Sizes: S up to an hour or two, M about half a day, L a day or more (for a person).
"Image" is whether the change can alter the picture.

| # | Item | Benefit | Risk | Image | Size | Needs |
|---|------|---------|------|-------|------|-------|
| 1 | Small faults: Purkinje garbage, glow bench step, stale texts, dead code | fixes, less noise | very low | no | S | – |
| 2 | One command-line reader, one checked flag list | 28 undocumented flags, silent typos | low | no | S–M | – |
| 3 | Shared base for the four post effects | about 300 copied lines | low | no | M | 1 |
| 4 | One place for the compositor order | order now depends on `_Ready` | low | no | S | 3 |
| 5 | Table for our own cloud settings | 5 copies per setting to 1 | low | no | S–M | – |
| 6 | Take the exposure and the bench sweeps out of `SceneSettings` | 665 lines, 6 jobs | medium | no | M | 2 |
| 7 | Cloud base height from one source | F7's cloud base is wrong for haze and shafts | medium | only with a moved base | S–M | – |
| 8 | Sky update order made explicit | one-frame lag, hidden order | medium | only with a moving sun | M | 6 |
| 9 | Sky statics into one frame state | hidden coupling, leftovers after a reload | medium | no | M | 6, 8 |
| 10 | Vendored clouds: a layout test, our code in its own files | updates and new parameters get safer | medium | no | M | – |
| 11 | Bench steps as a table | 3–4 places per step to 1 | low | no | M | 1 |
| 12 | Docs: finished plans and handoffs to an archive | less to read each session | none | no | S | – |

## Details, in order

### 1. Small faults (S) – done

- **Garbage each night frame.** `PurkinjeEffect.cs:148` calls
  `renderData.GetRenderSceneData()` and never disposes the wrapper. The other
  effects do, and `MotionBlurEffect.cs:139-157` explains why (finalizable
  garbage ends in GC hitches). Do the same here.
- **The bench's glow step switches glow on.** `GrassBench.cs:160` restores
  `GlowEnabled = true` whatever it was. As soon as Godot's glow is off by
  default (asked for now), every step after `glow` would be measured with it on.
  Remember the old value, as `PerfPanel`'s "Post FX" feature does.
- **Texts that are no longer true.** The day-length tooltip
  (`main_tuning.json:395`) and the comment at `SceneSettings.cs:451` say T stops
  the sun; it is Ctrl+T. `DayExposure.cs:63` calls 1 the default night
  brightness; it is 0.25. `CommandLine.cs:9` asks to keep the README's debug
  arguments in step; the README has none.
- **Dead code.** No use anywhere: `GrassGpuField.RefreshTextures` (:449),
  `SkyEphemeris.IlluminatedFraction` (:87), `sky_zenith()`
  (`sky_common.gdshaderinc:22`). No shader reads the global `atmo_multiscatter`
  (`project.godot`, published at `AtmosphereLuts.cs:732`).
  `AtmosphereLuts.MistOf` (:596) is used by tests only: move it there.
- **macOS leftovers**, if the user agrees: `tools/metal_bench.*`,
  `tools/thermal_state.swift` and the Metal branch at `GrassBench.cs:421`. The
  target is the RX 6800 only. Keep the measurements in `docs/perf/`.

Proof: build, unit tests, one night screenshot pixel-identical, and
`--perf` "managed KB/frame" at night before and after for the first point.

### 2. Command line (S–M) – done

Problem: `CommandLine` only returns text; every reader parses for itself. The
`float.TryParse(…, NumberStyles.Float, CultureInfo.InvariantCulture, …)` call
stands about 20 times in `scripts/`, ten of them in `SceneSettings.cs:310-349`.
A bad `--night-brightness=abc` is ignored without a word, a bad
`--day-length` warns. The list in `CommandLine.cs:11-56`, called the one place,
lacks 28 flags that the code reads, among them `--sun`, `--moon`,
`--day-length`, `--weather`, `--volumetric3`, `--cloud-time`, `--sun-shafts`,
`--turn`, `--bench-steps`. An unknown flag (a typo) is never reported, so a
screenshot can show the default without anyone noticing.

Change: `CommandLine.Float(flag, min, max)` (null when missing, one warning when
bad); a table of flags with their help text in place of the comment; a warning
for unknown flags at startup; a unit test that every `--flag` literal in
`scripts/` is in the table.

Risk: low. The unknown-flag warning must allow the tests' own flags. Proof: unit
tests, plus one screenshot with `--sun` and `--night-brightness`, identical.

### 3. Shared base for the post effects (M) – done

Problem: `BloomEffect` (342 lines), `SunShaftsEffect` (331), `MotionBlurEffect`
(290) and `PurkinjeEffect` (201) each have their own copy of `Compile`, the
full-screen pipeline remade when the framebuffer format changes, `Release` /
`FreeResources`, the locked frame hand-over, the buffer-wrapper rule, `Image`
and `Sampler`; three also have the same `Dispatch`. Item 1's garbage is what
such copies lead to: the fourth one missed a rule. Their nodes (`Bloom`,
`PurkinjeShift`, `SunShafts`, `MotionBlur`) repeat adding to and removing from
the compositor.

Change: an abstract `PostEffect : CompositorEffect` with those parts and an
abstract `Render`. Keep each effect's own passes and bindings where they are: no
general "render graph". `HzbEffect` shares only a little (it binds its own
textures) and can stay out. Move one effect per commit.

Risk: low for the image, some for the frame time (new allocations per frame).
Proof: pixel-identical screenshots (day with shafts, night, a turning camera
with `--turn`), bench steps `bloom,shafts,purkinje`, `--perf` KB/frame, smoke
steps `blur,glow`. Do it after the bloom is made round, which edits these files.

### 4. Compositor order in one place (S)

Problem: the order is made by three methods: `SunShafts.cs:55` inserts itself
first, `MotionBlur` appends in `_Ready`, `Bloom.cs:37` and `PurkinjeShift.cs:32`
append deferred and rely on their order in the scene. Swapping two nodes in
`main.tscn` would silently put the bloom after the night's blue shift.
(The clouds append themselves too, but run before the transparent pass, so their
place in the list does not matter.)

Change: a small helper with a named order (shafts, motion blur, bloom, Purkinje)
that inserts by it and removes on exit, plus a test on the main scene.
Proof: that test, and screenshots as in item 3.

### 5. Our own cloud settings as a table (S–M)

Problem: each `meadow.` setting stands in `VolumetricClouds3.cs` five times: the
property with its default, the `SetOurs` switch (:327), the list of names in its
warning (:345), `OurSettingDefaults` (:350) and the `Get` switch (:358). The F7
row comes on top. A test checks that defaults and start values agree for keys
with a row, so drift is caught, but every setting costs all these edits.

Change: one dictionary from key to (default, get, set); the warning, `Get`,
`Default` and `Set` read it. Then the seed, the wind speeds and the light-jump
rules (pure functions, already tested) can move to a file of their own, leaving
the class to drive the addon.

Risk: low. Proof: the existing cloud tests, one screenshot with
`--volumetric3=meadow.…`, identical.

### 6. `SceneSettings` (M)

Problem: 665 lines with six jobs: presets, time of day, weather, exposure,
environment capture and restore, command line; plus two bench features
(`WeatherSweep`, `SunSweep`, :132-170 and :459-474). `ApplySun` (:482) is the
centre: every setter calls it, and it does the light, the moon, the exposure,
the LUT inputs, the night and the fog.

Change, one commit each:
1. A plain `ExposureSettings` / `DayExposureDriver` class with the seven
   brightness settings, `ApplyExposure`, `OwnRadianceExposure`, `CameraExposure`
   and the dark gain. `SceneSettings` keeps the exported properties and passes
   them on, so F7 paths and saved tuning files stay valid.
2. The two sweeps into the bench, driving the public setters each frame.
3. The pure light functions (`PhysicalSun`, `PhysicalMoon`, `SunOrMoonLight`,
   `MoonGroundLux`, `DarkGain`, `MistFor`, :530-632) into a static `SkyLight`
   class beside `Atmosphere`.

Risk: medium: the order inside `ApplySun` matters. Proof: pixel-identical
screenshots at noon, golden hour, sunset, full-moon and moonless night, plus
the tuning tests (every row resolves) and the exposure tests. `SceneSettings`
must not be renamed or moved: "SceneSettings:…" paths are in saved files.

### 7. Cloud base height (S–M) – done

Problem: `AtmosphereLutKernels.CloudHeightKm = 2` (`AtmosphereLuts.cs:27`) is a
copy of the addon's `cloud_floor` (2000 m, `CloudLayer.gd:12`), and no test ties
them. F7 lets the user move the base from 0 to 10 000 m (`main_tuning.json:494`).
The haze's cloud shadows, the sky's shafts, the sky light at the clouds and
their sun tint (`AtmosphereLuts.cs:532, 550, 569, 606`) then still use 2 km.

Change: `VolumetricClouds3` hands its real base (floor × `cloud_scale`) to
`AtmosphereLuts`, 2 km while there are no clouds; the constant stays as the
tests' reference, with a test that it equals the addon's default.
Proof: identical at the default base; before/after images at 1000 and 4000 m.

### 8. Sky update order (M)

Problem: `ProcessOrder` says order must not depend on the tree, but the sky's
does. `SceneSettings` runs the day at the default priority 0. The Sun node
(which publishes `sun_direction`, `SunGlobals.cs:14`) and `Clouds` come before
it in `main.tscn`, also at 0, so with a running day both use the last frame's
sun. `Clouds` also reads `AtmosphereLuts.CurrentSun`, set only at priority 900.
`AtmosphereLuts` and the grass field share 900, so the tree decides there too.
`ProcessOrder`'s own list does not name the LUTs, the bloom, the shafts, the
Purkinje shift or the torch. At normal day lengths the lag is invisible; at 0.1
minutes a day it is one degree. The real cost is that the next change to this
code must know all this.

Change: a priority for the day before 0; `SceneSettings` publishes the sun
direction and `CurrentSun`/`CurrentMoon` itself; complete the list in
`ProcessOrder`. The clouds' history rules (`SunRanOn`, `LightJumped`) see
different timing, so check them.

Proof: a still sun is pixel-identical; a running day changes by one frame, so
compare a short recording of a 1-minute and a 0.1-minute day (no flashes), and
run smoke `time,glow,lighting`.

### 9. Sky statics into one frame state (M)

Problem: the sky's state is passed on through settable statics: ten on
`AtmosphereLuts` (:361-417), two on `SceneSettings` (:204, :208), five on
`CloudShadows`, two on `NightSky`, and `Torch.Lit`. The clouds alone read
`AtmosphereLuts` and exposure statics in 14 places. On leaving the scene
`AtmosphereLuts._ExitTree` (:736) clears the textures but not `SkyLight`,
`CloudAir`, `CurrentFallback`, `CloudSunTint` or `PreExposure`, so a second
scene (every scene test) starts with the last one's light until the first
read-back.

Change: one `SkyFrame` record (sun, moon, light, exposure, air, sky light, haze)
written once a frame and cleared in one place; readers get it from one property.
Not dependency injection everywhere: one well-named global is fine here.

Risk: medium, many readers. Do it only after 8, else the timing is hidden again.
First commit: only clear the leftovers on exit, with a test; it is S and could go
first. Proof: identical screenshots as in item 6, unit tests.

### 10. The vendored clouds (M) – the test (1) is done

State: about 1550 added lines in 8 files (200 of them `VENDOR.md`), 31 commits, well described in
`VENDOR.md`. But "copy the new version over and re-apply our changes" is no
longer realistic: `_render_callback` is 862 lines (`SunshineClouds3.gd:2178`)
with 38 marked places of ours in it. In effect this is a fork, and upstream had
one commit when it was copied.

The fragile part is the byte layout. The script writes `Params` and `CloudLayer`
at numeric offsets (608, 624, 640, 732, …) that the GLSL gives in comments. One
test (`TestRunner.Clouds.cs:121`) matches some of those comments as text;
nothing checks the layer block (224 bytes, grown four times in two days).

Change:
1. A test that works out the std140 offsets from the GLSL structs and compares
   them with the commented offsets and with `PARAMS_BYTES` / `LAYER_BYTES`.
2. Named constants for the offsets we added.
3. Move our self-contained parts (light grid planning, haze textures, shadow
   hand-over) to a `SunshineClouds3Meadow.gd` of static functions, as the shader
   side already does with `HostHaze.glslinc`. Only when those parts are next
   changed.
4. Say in `VENDOR.md` that it is a fork: take single upstream fixes by hand.

Proof: identical screenshots (day, night), cloud tests, cloud cost with
`--perf-dump`. Steps 1 and 4 cannot affect the game: do them before the next
cloud feature (indirect light will add parameters).

### 11. Bench steps as a table (M)

Problem: a step needs a name constant, an entry in `StepNames`, a block in
`FromCommandLine` (about 130 lines of near-equal `if (only != null)` blocks) and
an output block in `Text`, `SkyText` or `BreakdownText`; `CLAUDE.md` lists the
steps once more and already lacks the newer ones. Four nodes are found by name
through the whole tree (`GrassBench.cs:165-190`), so a renamed node gives a
missing step.

Change: one record per step (name, label, on/off, "with" or "without", part of
the grass or not); names, features and output come from it. `CLAUDE.md` then
points to a `--bench-steps=help` instead of listing them.
Proof: the same bench run before and after prints the same lines, with times
within noise. Keep the wording: old notes are compared with it.

### 12. Docs (S)

- `docs/hillaire-sky-plan.md` (575 lines) is done, step by step; its opening
  still says "research only". Code comments refer to its step numbers, so move
  it to `docs/archive/` and fix the paths, don't delete it.
- Older handoffs (three from 12-21 and 12-22) to the archive too; nearly
  nothing refers to them.
- `docs/sky-todo.md` mixes open items with long reports of finished ones; its
  own rule is to move those to `done.md`. Same for `todo.md`.
- One short `docs/README.md`: which file is for what. `CLAUDE.md` is fine, apart
  from the lists that items 2 and 11 can generate.
- `docs/perf` and `docs/visual` take 2.7 GB on disk (80 MB in git). The rest is
  ignored PNGs; the user may want to delete old ones.

## Smaller, when the file is open anyway

- The meadow's albedo (0.32, 0.34, 0.26) stands three times: `sky.gdshader:34`,
  `AtmosphereLuts.cs:420`, `VolumetricClouds3.cs:611`. The clouds can call
  `AtmosphereLuts.SkyMaterialGround`, which already does the same.
- `VolumetricClouds3.cs:637` and `SkyEphemeris.cs:143` repeat
  `Atmosphere.Luminance`.
- 27 F7 rows repeat exactly the range their property or uniform already
  declares. The panel reads it from there, so min/max can go; keep them only
  where the row is narrower on purpose. Defaults in tooltips ("0.6 the default")
  go stale too: the panel knows the default and could show it.
- A saved player setting is listed in the record, write, read, capture, apply
  and menu sync (`PlayerSettings.cs`, `SettingsMenu.cs`). A round-trip test
  covers it; leave it unless many more come.

## Test gaps

- The post effects' order and their release (items 3, 4).
- The clouds' byte layout (item 10).
- Leftover sky state between two scenes (item 9).
- That the documented flags are the real ones (item 2).
- About 19 tests read shader sources, some matching exact text. They guard
  duplicated constants, which is useful, but break on formatting. Prefer the
  parity shaders for new ones.

## Not worth doing

- **Splitting `GrassField` / `GrassGpuField`** (861 and 890 lines): large, but
  one job each, measured and tested. A split risks frame time for little.
- **A generic render graph or RenderingDevice wrapper** over the LUTs, HZB, grass
  and post effects: their needs differ.
- **Merging the C# and shader maths**: both are needed (CPU exposure and sun
  colour, GPU image) and the parity tests hold them together.
- **Merging the Rec. 709 weights in the shaders**: a standard that won't change.
- **Merging `SolarPosition` and `SkyEphemeris`**: two sun models, kept apart on
  purpose, and a test compares them.
- **Removing the unused addon parts** (skybox, reflections, heightmap): off, and
  removing them only widens the gap to upstream.
- **Splitting `SmokeTest`** (1112 lines): a flat list of independent steps.

## Good, keep as it is

- Pure logic without nodes (`DayExposure`, `Atmosphere`, `CloudLight`,
  `Purkinje`, `GrassLod`), which is why so much can be tested.
- `GdShaderGlsl`: compute and spatial shaders run the same functions. One aerial
  lookup for scene, sky and clouds.
- `ShaderGlobals`' split of tuned and driven values, with reset between scenes.
- `NodeRefs.Validate`, `ProcessOrder` as an idea, `CommandLine.AutomatedRun`.
- `main_tuning.json` with its completeness tests; the tuning panel as an addon
  that does not know the game.
- The bench, the fixed frame rate and the before/after notes: they make every
  step here provable.
- `VENDOR.md`: each patch with reason, files, cost and how to switch it off.

## Suggested order

1, 12 and the test from 10 at any time. Then 2, 5, 3 and 4 (after the bloom
work), 6, 7, 8, 9, 11. Items 6 to 9 touch the same files as sky and cloud
features, so do them between features, not beside one.

## What was read

Read closely: `SceneSettings`, `VolumetricClouds3`, `AtmosphereLuts`,
`DayExposure`, `EyeAdaptation`, the post effects and their nodes, `Clouds`,
`CloudShadows`, `CommandLine`, `ShaderGlobals`, `PlayerSettings`, `AppCommands`,
`PerfPanel`, `GrassBench`, `GameTuningPanel`, `sky.gdshader`, `VENDOR.md`.

Read in part: `HzbEffect`, `SettingsMenu`, `NightSky`, `CanopyShadow`, the
tuning layout (by script), the test runner and the names of the sky and cloud
tests.

Only skimmed (sizes, names, searches): `GrassField`, `GrassGpuField`, the grass
and terrain shaders, the GLSL of the clouds and the LUTs, wind, audio, player,
boulders, streaming, the tuning panel addon, `tools/`, most tests, most docs.
Dead code was searched by name over all of `scripts/` and `shaders/`, so
members sharing a name with something else can have been missed.
