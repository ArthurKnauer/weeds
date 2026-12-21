# Boulders get cloud shadows (2026-12-21)

The boulders' StandardMaterial3D became `shaders/boulder.gdshader`: the
shader Godot generates for that material (vertex colour as albedo,
triplanar grain albedo and normal map, roughness 0.88, specular 0.5) plus a
`light()` that runs Godot's direct term (`canopy_light` without the canopy)
with the sun's attenuation times `cloud_sun()` per pixel. Sky light is kept.
`shaders/cloud_shadow.gdshaderinc`'s header now says how any object gets
the same.

## Bench

RX 6800, Linux Vulkan, 1600x900, `--fixed-fps 60 --disable-vsync --
--windowed --background --bench=5 --bench-quick` (plus the flags in the
row), GPU medians ms, two runs each. No shader errors. The default world
has no boulders, so the third set adds `--preset=large-rocks` (the only one
that draws them).

| run | | before | after |
|---|---|---|---|
| default (clouds off) | frame with grass | 1.538 / 1.538 | 1.537 / 1.538 |
| | frame without grass | 1.046 / 1.044 | 1.046 / 1.045 |
| | grass cost | 0.492 / 0.494 | 0.491 / 0.493 |
| `--clouds=on` | frame with grass | 4.074 / 4.080 | 4.077 / 4.078 |
| | frame without grass | 3.543 / 3.542 | 3.545 / 3.545 |
| | grass cost | 0.530 / 0.538 | 0.532 / 0.533 |
| `--clouds=on --preset=large-rocks` | frame with grass | 4.021 / 4.023 | 4.020 / 4.018 |
| | frame without grass | 3.516 / 3.511 | 3.513 / 3.514 |
| | grass cost | 0.506 / 0.512 | 0.507 / 0.504 |

Noise up to 0.008 ms; the change is within it (one map read per boulder
pixel). Budget (0.53 ms): clear sky OK; with clouds on the grass reads over
it before and after alike (accepted, see the cloud-shadows notes).

## Images

`--preset=large-rocks --sun=13,6,48 --yaw=180 --pitch=-12` (noon, looking
away from the sun; the foreground lies in a cloud's shadow).

| pair | pixels differing | RMSE | |
|---|---|---|---|
| `clear-*` (`--clouds=none`) | 1.2 % (17 643 px), all by 1/255 | 0.0003 | the conversion |
| `boulders-*` (clouds) | 2.3 % | 0.021 | meant |

- `clear-*`: only the sunlit faces of the near large boulders (top left)
  differ, by 1/255 in one channel: `canopy_light` leaves out Godot's
  specular energy compensation (a DFG texture `light()` cannot read, within
  1 % for f0 0.04). Everything else matches pixel for pixel (two runs of
  the after build: identical).
- `boulders-*`: the boulders inside the cloud's shadow now darken with the
  grass around them instead of glowing in full sun. JPEGs committed.

Tests: build, unit tests (108 passed), smoke `boulders` passed.
