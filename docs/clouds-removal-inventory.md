# Clouds removal inventory (2026-12-20)

What goes and what stays when SunshineClouds3 becomes the only cloud type
(plan: `docs/sky-todo.md`, 3. Clouds, first item). Sizes from `du -sh`,
line counts from `wc -l`, at d49a24d.

## Remove: photo clouds (`CloudMode.Photo`) and the relit towers

| Path | Size | What / who uses it |
|------|------|--------------------|
| `assets/clouds/` | 17 MB | `clouds.png` (6.8 MB texture array) + `clouds.json`, `alligator_noise.png` (4.6 MB, cloud detail), `cloud7_{pos,neg}.dds`, `cloud7S2_{pos,neg}.dds` (4 x 1.2 MB, six-way tower cards) and their `.import`/`.uid` |
| `scripts/CloudField.cs` | 447 lines | photo cards + noise layer + towers, streams cards to `sky.gdshader`; used by `Clouds.cs`, `main.tscn` (node `Clouds/Photo`), `PerfPanel.cs` (features "Photo clouds", tower), `ShadingView.cs`, `CommandLine.cs` |
| `scripts/CloudLayout.cs` | 140 | photo texture slice metadata; CloudField, tests |
| `scripts/CardShadow.cs` | 148 | tower shadow caster/receiver; CloudField, TowerField, `sky.gdshader`, `six_way.gdshaderinc` |
| `scripts/TowerField.cs` | 35 | tower placement |
| `scripts/SixWayCard.cs` | 71 | six-way card metadata |
| `shaders/six_way.gdshaderinc` | 84 | six-way relight, included by `sky.gdshader` |
| `shaders/sky.gdshader` (parts) | ~27 cloud/tower uniforms, most of its 113 "cloud" lines of 427 | card loop, noise layer, towers, shadows, `cloud_noise` sampler. Keep the sky gradient, sun, moon, horizon |
| `shaders/debug_view.gdshaderinc` (parts) | 2 views | `DEBUG_VIEW_CLOUD_LIGHT`, `DEBUG_VIEW_CLOUD_SHADOW_DEPTH` |
| `scripts/ShadingView.cs` (parts) | | "cloud light", "cloud shadow depth", `SkyViews` (sky shader swap) |
| `scripts/PerfPanel.cs` (parts) | | `Clouds` export (CloudField), features "Photo clouds" and tower; replace by an SC3 feature |
| `scripts/CommandLine.cs` (docs) | | `--tower-*` flags (bearing, skylight, card, count, shadows, culling, softness, fade-in) |
| `tests/TestRunner.Clouds.cs` (parts) | 479 lines | photo tests (elevation, horizon dip, bands, card base, wrap, scatter, band fade, metadata), six-way (3), cloud shadow (2 + GPU), tower field |
| `tests/card_shadow_parity.gdshader`, `tests/six_way_parity.gdshader` | | GPU parity shaders of the above |
| `tests/TestRunner.Scene.cs` (parts) | | `OptionalSamplers` "cloud_noise" |
| `tools/` cloud scripts | 108 KB | `build_clouds.py`, `test_build_clouds.py`, `bake_cloud_cards.py`, `cloud_card_png.py`, `cloud_detail.py`, `test_cloud_detail.py`, `cloud_uprez.py`, `cloud_alligator_texture.py`, `cloud_noise.py`, `cloud_slice.py`, `cloud_slice_compare.sh`, `cloud_volumetric_compare.sh` (check: may compare SC2 vs SC3), `pack_six_way.py`, `six_way_ambient_compare.py` |

## Remove: SunshineClouds2 (`CloudMode.Volumetric`)

| Path | Size | What / who uses it |
|------|------|--------------------|
| `addons/SunshineClouds2/` | 14 MB | vendored addon; loaded only via `Clouds.DriverScript`/`EffectScript` (check `project.godot` for a plugin entry) |
| `scripts/Clouds.cs` (parts) | 237 lines | SC2 driver/effect, `GetVolumetric`/`SetVolumetric`/`VolumetricDefault`, `CloudMode` enum, `--clouds=` |
| `scripts/GameTuningPanel.cs` (parts) | | `VolumetricScheme` "volumetric:", `Volumetric()` binding, doc line 13 |
| `scenes/main_tuning.json` | 51 rows | every `"volumetric:…"` row |
| `tests/TestRunner.Clouds.cs` | 2 tests | "Volumetric cloud rows name settings of the vendored addon", "Volumetric cloud settings default to the addon's, bar ours" (check which addon; rewrite for SC3) |

## Keep / adapt (shared with SunshineClouds3 or other systems)

| Path | Why |
|------|-----|
| `addons/SunshineClouds3/` (18 MB) | the clouds |
| `scripts/VolumetricClouds3.cs` | SC3 driver; drop SC2 mentions in comments. Has `Set` but no `Get`/default: the panel needs both |
| `scripts/CloudSkyLight.cs` | SC3's ambient from our sky; its 3 tests stay |
| `scripts/Clouds.cs` | shrink to the SC3 owner (or merge into VolumetricClouds3); keeps `--volumetric3=`, optionally `--clouds=none` for a clear sky |
| `shaders/sky.gdshader` / `sky_common.gdshaderinc` | sky colours SC3 reads as globals (`sky_zenith_linear` etc.) |
| `scripts/SunShafts.cs`, `shaders/sun_shafts_emission.glsl` | read sky pixels, not the cards; check the shafts still see SC3's cloud edges (compositor order) |
| `scripts/CanopyShadow.cs` | SC3 tracks its light; independent of clouds |
| Motes, `SmokeTest.cs` "cloud" | mote cloud, not sky clouds |
| SC3 cloud shadows | `cloud_shadow_mode=1`, screen space, inside SC3; the "Cloud shadows on the meadow" to-do stays |
| Tests "SunshineClouds3 settings we change…", "…ambient…", "…command-line values…" | keep |

## Docs (user decides: keep as history or delete)

`docs/cloud-detail.md` (photo detail), `docs/six-way-cloud-cards.md`,
`docs/hybrid-cloud-lighting.md` (photo/tower lighting; check),
`docs/volumetric-clouds.md` (SC2 evaluation + SC3 section: keep, trim SC2),
`docs/clouds3-lighting-cache.md` (SC3: keep). `docs/perf/` notes stay as history.
`docs/sky-todo.md`: "Photo clouds lit by the atmosphere", "Volumetric clouds:
evaluate before building", "Photo cards far, volumetric near", "Relightable baked
cloud cards (6-way)", likely "Look test: diffusion img2img" move to "Not doing".

## Total to remove

~31 MB: `assets/clouds/` 17 MB + `addons/SunshineClouds2/` 14 MB + tools 108 KB,
plus ~840 lines of C# (CloudField, CloudLayout, CardShadow, TowerField, SixWayCard),
~300 lines of tests and most of the sky shader's cloud code.
