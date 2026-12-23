# Clouds: drift and morphing follow the wind (2026-12-23)

The user's numbers: wind 0 -> drift 20 m/s, morphing x4; wind 3 -> 100 m/s, x20; even in between (at the default wind 1: 47 m/s, x9.3).

- Each speed has a base (without wind) and a factor (in the strongest wind, 5): `meadow.drift_base`, `meadow.drift_wind_factor`,
  `meadow.morph_base`, `meadow.morph_wind_factor`; F7, Sky, "Clouds: drift and morphing"; `--volumetric3=`.
- They go by the wind's set strength, not by its breathing or gusts. A change eases in (the addon's wind takes about 0.4 s for the
  whole range), and only the speed changes, never the place, so nothing jumps.
- The old `meadow.drift_speed` and `meadow.morph_speed` are gone; a saved value of theirs is left out on loading.
- **Runs with clouds are not comparable with older ones** (the clouds are elsewhere after the same time) unless
  `--volumetric3=meadow.drift_base=15,meadow.drift_wind_factor=1,meadow.morph_wind_factor=1`.

## Does 100 m/s hold up?

- **Shadows on the ground:** the map is rendered every 12 frames and blended, so it trails by about 12 frames: 20 m at 100 m/s and
  60 fps, an eighth of one of its 156 m texels. They keep up. (Worked out, not seen in a recording.)
- **Smear (interlace 8):** three recordings, `--sun=13,6,48 --pitch=55`, 150 frames, at 0, 8 and 100 m/s. The clouds' shapes and edges
  are the same; the fine grain is averaged away at 100 (mean gradient 2.06, 1.92, 1.27). The history already follows the drift.

No GPU cost: only offsets change.
