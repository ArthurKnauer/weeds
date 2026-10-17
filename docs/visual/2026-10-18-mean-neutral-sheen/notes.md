# Gust sheen: saturating, around its mean

## What changed

The gust sheen was `1 + clamp(strength × gust², 0, 1.5) × wind_sheen`, a
factor of at least 1, on blades, flower cards and far ground. Two problems:

- **Wind brightened the whole field.** Swaying grass shows lighter and
  darker sides in turn, so the average shouldn't change with the wind.
- **Stronger wind only meant more contrast.** Real grass saturates: once
  the plants lie flat, more wind shows no more of their lighter sides. Light
  air bends nothing and a gale flattens everything, so gust patches stand
  out most in between.

Now (`wind.gdshaderinc`):

- `wind_sheen_lightness(bend) = 1 − exp(−bend / saturation)`, with bend =
  strength × gust²: how much of their lighter sides the plants show, 0
  upright to 1 flat.
- `wind_sheen_term = lightness − the field's mean lightness at this
  strength`, so the average brightness stays put in any wind.
- `wind_sheen` (per material) is how much lighter plants lying flat look.
- The saturation is `WindController.SheenSaturation` (0.4, F7 → Wind →
  Blades, "sheen saturates at bend"). Contrast peaks around strength =
  saturation / the typical gust² (0.3), so about 1.3.

**The mean** depends on the strength, so it is worked out each frame:
`WindField.GustHistogram` samples the field's gust² once per noise or wave
strength (128 bins, a 128² grid over 2 km), and `WindField.MeanSheen`
averages the lightness over it at the current strength (128 `exp`s).
`WindController` publishes the global `wind_sheen_shape` (saturation, mean
without waves, mean with waves); the blades mix the two means by the
waves' distance fade, the far ground uses the one without.

**Defaults:** first `wind_sheen` was set to keep the contrast (standard
deviation of the sheen) at strength 1 as it was: grass 0.45 → 0.42, far
ground 0.45 → 0.38 (gusts only), flowers 0.1 → 0.09. Then tuned by eye in
the game: grass 0.5, far ground 0.7 (flowers stay 0.09). Measured on the real noise at
strength 1: gust² mean 0.312, std 0.190 (with waves; 0.269 / 0.165
without); lightness mean 0.494, std 0.203 (0.449 / 0.197).

**Limit:** the field's lulls go down to still air, whose plants stay up in
any wind. So in a gale the contrast only drops (by about 40 % at strength
8 against 1.3 on the test noise) rather than vanishing. Real lulls in a
gale still carry wind; making them do so would change the bend too.

The blades' turn into the wind still uses the raw strength × gust².

Tests: "Gust sheen averages to zero in any wind, whatever the scales,
offsets and wave strength", "Gust patches contrast most at a middle
strength", and "GPU wind_sheen_lightness matches WindField.SheenLightness"
(max |gpu − cpu| 0.003).

Editor: `wind_sheen_shape` is a new shader global; restart the editor before
it saves `main.tscn`.

## Bench

`--fixed-fps 60 --disable-vsync -- --bench=5`, RX 6800.

| | grass (ms) | grass compute (ms) | frame with grass (ms) |
|---|---|---|---|
| before (02dd857) | 0.678 / 0.676 | 0.072 / 0.073 | 2.116 / 2.121 |
| after | 0.678 / 0.673 | 0.073 / 0.073 | 2.120 / 2.117 |

Within the noise. Two earlier after-runs drifted within themselves
(2.120 → 2.072 and 2.088 → 2.074 ms) and are left out. No shader errors;
budget OK.

## Image diff

`meadow-before` against `meadow-after`, default pose, strength about 1.03
at the 4 s screenshot. Intended change: the default look lost the average
lift it had at strength 1.

| region (grey mean) | before | after |
|---|---|---|
| grass (rows 400–1020) | 0.403 | 0.390 (−3 %) |
| far grass (rows 510–550) | 0.460 | 0.445 (−3 %) |
| far hills (rows 478–508) | 0.583 | 0.578 (−1 %) |

(`meadow-after` with the tuned 0.5 / 0.7.)

Lulls are now darker than the base colour and gusts lighter than it.
How the contrast changes with the strength is for judging in the game.
