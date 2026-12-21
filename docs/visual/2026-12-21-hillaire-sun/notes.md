# Hillaire sky steps 2-3: the sun from the atmosphere

`scripts/Atmosphere.cs` (sebh's air, transmittance by integration, white balance `W`,
energy scale `K`) drives the sun's colour and energy with `-- --sky=hillaire`
(`SceneSettings.SkyModel`). The sky, haze and clouds' ambient are still the
hand-tuned ones (steps 4-7), so only the direct sun changes here.

Poses as in docs/hillaire-sky-plan.md (`--clouds=on`, 1600x900, `--windowed --background`).
`<pose>-old.png` / `<pose>-hillaire.png` (local, gitignored), side by side in
`<pose>-old-vs-hillaire.jpg` (committed).

## Old mode is unchanged

`--sky=old` against HEAD e4b8094 before the change: 0 differing pixels in all five poses.

## The sun, old vs hillaire (golden-hour preset, June, 48 N)

| pose | sun elevation | old colour (sRGB) x energy | hillaire colour (sRGB) x energy |
|---|---|---|---|
| noon (13 h) | 62.6 deg | (1, 0.84, 0.64) x 1.70 | (1, 1, 1) x 1.91 |
| golden (19 h) | 7.8 deg | (1, 0.84, 0.64) x 1.70 | (1, 0.82, 0.58) x 1.28 |
| sunset (19.7 h) | 1.7 deg | (1, 0.84, 0.64) x 1.26 (fade) | (1, 0.54, 0.14) x 0.51 |

`W = (0.918, 1.007, 1.170)`, `K = 2.24` (from the default look's air: turbidity 2, humidity 0.3).

Mean absolute difference hillaire vs old (normalised): noon 0.021, golden 0.019,
sunset 0.034, horizon-golden 0.020, height150-golden 0.021.

- **noon:** the sun is white instead of the golden preset's warm colour: clouds
  white, the grass cooler green. Expected: the old run uses the golden-hour colour at
  every time of day.
- **golden / horizon-golden / height150-golden:** nearly today's hue (the hand-picked
  colour was close to the physics at 8 deg), but 25 % less energy: grass and the lit
  cloud edges a little darker.
- **sunset:** a deep orange-red sun at half today's energy: the clouds' lit sides turn
  pink/orange, the meadow darker. The sky gradient is still the old one, so the
  sky and the sun don't agree yet (step 5).

## Bench

CPU-only change (ApplySun runs on sun changes, not per frame). `--bench=5 --bench-quick`
(old mode, the default): with grass 1.556 ms, without 1.095, grass 0.461 ms,
budget 0.53 OK.
