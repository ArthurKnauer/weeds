# Cloud controls in the pause menu (2026-12-22)

sky-todo 1b item 6. World tab, below time of day and wind:

- **Cloud coverage** (slider 0–1, step 0.01): drives `layer.cloud_coverage` of the one SunshineClouds3
  layer, the same key as F7 "Clouds: layer / coverage" (`VolumetricClouds3.CoverageKey`). Default the
  addon's 0.581 (today's look); the addon's global `coverage` multiplier (0.611) is left alone.
- **Cloud seed** (integer 0–9999 field + "Random"): `meadow.seed` (`VolumetricClouds3.Seed`, also in F7
  "Clouds: layer"). Seed 0 = the addon's pattern; other seeds offset every cloud noise by a splitmix64
  hash of the seed, whole metres in [0, 100 km) on x and z (past the 68 km coverage tile), riding on the
  driver's `origin_offset`. A change calls the addon's `reset_history()` (Meadow patch, VENDOR.md): history
  dropped and the meadow shadow map redrawn, so nothing smears; cloud shadows follow the same layers.

Both apply live, persist in `user://settings.cfg` (`[world] cloud_coverage`, `cloud_seed`), and are on the
command line: `--cloud-coverage=0.8`, `--cloud-seed=2`.

## Screenshots (default pose, `--screenshot`, 1600x900)

`coverage-0.2.png`, `coverage-default.png`, `coverage-0.8.png`, `seed-1.png`, `seed-2.png`,
`menu.png` (`--menu`); montage `cloud-controls-montage.jpg`. Pixels differing from coverage-default (AE):
coverage-0.8 21 %, seed-1 11 %, seed-2 15 %. 0.2 is a clear sky, 0.8 near overcast (dark sky dome under
the deck; the sun's disc dims).

## Cost

No rendering change. `--bench=5 --bench-quick`: with grass 1.651 ms, without 1.177; grass budget OK (≤ 0.52 ms).
