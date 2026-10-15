# Scene file hygiene (R10)

**Change:** code review item R10, scene files only, no code or shader change.

- `scenes/main.tscn`: removed `cloud_count = 0`, `horizon_dip = 0.0` and the
  three 192-element zero arrays `cloud_dir`, `cloud_size`, `cloud_rect` from
  the sky material. `CloudField` sets all five every frame; until it runs the
  shader defaults apply (`cloud_count = 0` so the cloud loop is skipped,
  `horizon_dip = 0.0`, arrays zero), which is the same as the removed values.
- Added the missing `uid`s to ten `ext_resource` entries in `main.tscn`
  (motes shader, MotionBlur, GrassDistanceMarkers, ShadingRate, the three
  tansy textures, the three ground textures) and to the scripts in
  `tests/run_tests.tscn` and `tests/smoke_test.tscn`, taken from the `.uid` /
  `.import` files. The import refresh reports no invalid UIDs.
- Gave the six nodes without one a `unique_id` and put the `ext_resource`
  lines in the order the editor writes them. Both are what the editor
  produced when it saved the scene in the test below, so the next editor save
  does not show them as a diff.

## Will the editor write the arrays back?

Yes, on any editor save, but not on its own. Tested with a temporary editor
plugin (removed again) in Godot 4.7.2 that opened `main.tscn`, inspected the
sky material and called `EditorInterface.save_scene()`. The saved file had
the five cloud parameters back, and every other ShaderMaterial in the scene
gained all its shader defaults too (about 75 lines, e.g. `detail_tile = 2.0`
on the terrain). A plain `ResourceSaver.save` of the loaded scene does the
same. The cause is how Godot handles shader uniforms: when a ShaderMaterial's
property list is first read, it caches the default of every uniform, and the
saver writes every cached uniform, even when it equals the default. No tool
script is involved (`CloudField` is not `[Tool]`), and opening the scene
without saving changes nothing.

So the arrays were most likely left by an earlier editor save; the other
materials were then trimmed by hand and the sky material was not. To keep
them out for good, the cloud data would have to leave the material uniforms
(e.g. a data texture set at runtime). That is a rendering change and was
not made here. After an editor save, delete the default-valued
`shader_parameter` lines before committing.

## Image

Screenshots from the same commit before and after
(`--fixed-fps 60 -- --screenshot=...`):

| shot | differing pixels |
|---|---|
| golden hour (`before.png` / `after.png`) | 0 |
| `--lighting=Morning` (`before-morning.png` / `after-morning.png`) | 0 |

Two baseline runs were also identical, so the result is deterministic. No
bench was run because no shader default or rendering setting changed.

Tests: unit tests 70 passed; smoke test `--only=menu` (with startup) passed.
