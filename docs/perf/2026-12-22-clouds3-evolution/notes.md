# Clouds3 evolution (sky-todo 1b item 7)

Clouds now form, fade and deform as they drift (plan: `docs/clouds3-evolution.md`, options 1 + 2).

- **Coverage evolution**: a second coverage read (rotated 37°, tile 0.83×, drifting at 0.6× the base
  speed 40° off the wind) adds to the first's deviation, normalised so the coverage's mean and spread
  stay those of one read. Checked on the noise texture (40 000 samples): mean coverage after the
  cut 0.110 → 0.115, 0.380 → 0.383, 0.577 → 0.581, 0.773 → 0.777 at coverage 0.30 / 0.45 / 0.55 / 0.65,
  so the menu's coverage slider means the same.
- **Tailfin flow**: shear ∝ h² downwind (600 m at the ceiling, breathing ±25 % over 9.6 km of drift),
  lift ∝ 4h(1-h) in ~6.5 km cells (300 m, 0.2-1.0× on two periods), no texture read.
- Settings: `meadow.evolution` (on), `layer.evolution_strength` 1, `_wind_speed` 600, `_angle` 40,
  `_shear` 600 m, `_lift` 300 m. The seed offsets the second read as every other (origin offset).
- New flags: `--cloud-time=<s>` (start s seconds of drift later), `--cloud-time-aligned` (move the
  field back by the drift, so only change besides drift shows).

## Cost (RX 6800, `--bench=5 --bench-quick --clouds=on`, frame without grass, GPU median ms)

| | run 1 | run 2 |
|---|---|---|
| before (HEAD 6a6b584) | 3.141 | 3.135 |
| after | 3.246 | 3.251 |
| after, coverage evolution only | 3.232 | |
| after, flow only | 3.202 | |
| clear sky (`--clouds=off`) | 1.178 | |

Clouds 1.96 → 2.07 ms: **+0.11 ms** (noise 0.006 ms). Partly content: at t = 0 the new sky has
more cloud in view. Grass 0.51 ms unchanged. No shader errors.

## Images (1600x900, sky crop rows 0-380 for the diffs)

- `default-before.png` / `default-after.png`: AE 176 414 px (12 %) differ. The t = 0 layout changes (the
  second read moves which clouds sit where; here a cloud covers the sun); same cumulus character.
  `meadow.evolution=false` matches `default-before.png` pixel for pixel (AE 0).
- Time series `t{0,300,600,1200}-{before,after}.png`, `--cloud-time-aligned` (drift removed),
  before = `meadow.evolution=false`. Sky-crop diff against t0 of the same series:

| t (s) | before RMSE | before px >10 % | after RMSE | after px >10 % |
|---|---|---|---|---|
| 300 | 0.034 | 0.16 % | 0.139 | 5.3 % |
| 600 | 0.032 | 0.16 % | 0.188 | 9.4 % |
| 1200 | 0.035 | 0.19 % | 0.268 | 18.5 % |

Before only the detail churns (flat, ~0.2 %); after whole clouds appear and go, growing with time.
`evolution-montage.jpg` (committed): left before, right after, rows t = 0 / 300 / 600 / 1200 s.

Tailfin's "erosion slower than the bulk": the detail noise still slides 6 m/s against the base (unchanged
upstream speed); the bulk deformation (cells ~4 m/s, lift ~3 m/s) is now of the same order. Not tuned
further.
