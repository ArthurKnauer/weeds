# Cloud shapes: undulating bases, no repeating pattern, octave warp (2026-12-23)

sky-todo section 3, "Clouds: next steps", items 7 and 8, after Tailfin's ideas. RX 6800, 1600x900, `--fixed-fps 60 -- --windowed
--background`. Every one is a layer setting (F7, or `--volumetric3=layer.<name>=<value>`); all density goes through one function
(`sample_layer_density()`), so the view, the sun march, the light grid, the shadow map and the shafts read the same clouds.

Poses: noon `13,6,48` pitch 20; golden, sun at the side, `19.3,6,52` pitch 15; backlit `19.5,6,52` yaw 70; up, pitch 88; h1500,
`17,6,52` from 1500 m; `above`, from 14 km; `top`, straight down from 70 km; `…542`: coverage 0.65, seed 542; `…496`: 0.67, seed 496.

## 1. Bases that undulate (`base_undulation`, m, on at 400)

The evolution's lift cells (~6.5 km) now also lift the bases by 0 to 400 m, fading out to the tops, instead of one flat plane; a
third wave (4.3 km) that the cells bend keeps them from lying in even rows toward the horizon. No new texture read. Two things came with it:
- The ambient's ground light counted the cloud below a sample down to the flat floor, so lifted bases first turned dark blue. It
  now starts at the lifted base.
- The cells rode on the base noise's offset, which wraps to the noise's tile (every 43 min at 8 m/s) though the cells are no
  fraction of it: there the clouds' lift would jump. Found by reading, not seen in a recording; they now ride on an offset that
  does not wrap (unit test).

**0 is the old image:** 0 px differ (noon, golden, above542, h1500).

Undersides (mean 8-bit luminance of a fixed rectangle, before -> after): noon 101.2 -> 103.8, golden 55.1 -> 64.8, backlit
71.9 -> 81.3, up 94.6 -> 96.3, h1500 69.0 -> 71.7, noon542 117.4 -> 117.6, golden496 87.5 -> 104.7, h1500s542 141.8 -> 143.2.
None darker; evening light reaches the lifted parts from the side.

Share of the sky covered (numeric model of the density on the real noises, 3 x 200 km squares; coverage 0.45 / 0.581 / 0.65):
0.161 / 0.479 / 0.667 -> 0.169 / 0.494 / 0.681. A little more, as the lifted bases take their bumps along.

Cost (`--bench=5 --bench-quick --clouds=on`, GPU ms, two runs):

| | frame without grass | with grass | grass (budget 0.52) |
|---|---|---|---|
| before | 3.282, 3.277 | 3.788, 3.780 | 0.506, 0.503 |
| 0 (one run) | 3.300 | 3.805 | 0.505 |
| 400 m | 3.340, 3.340 | 3.848, 3.847 | 0.507, 0.507 |

**+0.06 ms**, +0.02 when off (noise 0.005). Tried and dropped: swells of their own from three sines (+0.18 ms, +0.07 off), and from the
difference of the two coverage reads (+0.27, +0.17 off: the profile read then waits for the coverage's).

`base-undulation-before-after.jpg`: golden, from 1500 m, golden with seed 496.

## 2. No repeating pattern (`repeat_break`, 0 to 1, off)

What repeats today: the base noise that shapes the clouds every **16.6 km** (its tile), the coverage's first read every 68.1 km, its
second (evolution) every 56.5 km along its own axes, so the coverage as a whole never quite. From the ground a tile is hardly ever
seen twice; from high up it is. At 1:
- the base noise is read tilted (one matrix instead of a scale), its axes at odd angles to the ground: a level layer then cuts a
  plane through it that does not come back to within 1 km of the same place for 62 km (searched over 20 000 turns), and then only once;
- both coverage reads and the cells are bent by up to 5 km by two slow waves (71 and 74 km), so a tile away they read elsewhere.
  Both ride on the shapes' unwrapped offset: seed, drift and origin shift move the whole field rigidly (unit test).

| correlation of the cloud pattern with itself (model, 332 km square, coverage 0.65) | before | after |
|---|---|---|
| puffs (under ~5 km), mean over ten shifts by whole 16.6 km tiles | 0.166 | -0.001 |
| puffs, other shifts (chance) | -0.001 | -0.003 |
| coverage, 68.1 km / 56.5 km | 0.50 / 0.51 | 0.10 / 0.05 |

**Same amount of cloud.** An upright layer cuts the noise where it runs above its mean, so the tilt alone covered 4 points less sky;
a bias of 0.0133 on the noise makes up for it. Share of sky at coverage 0.30 / 0.45 / 0.581 / 0.65 / 0.80 (3 x 200 km squares):
0.019 / 0.161 / 0.480 / 0.668 / 0.933 -> 0.021 / 0.167 / 0.479 / 0.667 / 0.929.

**0 is the old image:** 0 px differ (noon, golden, h1500). At 1 every seed is another sky, so single poses can't be compared.
Undersides over 8 seeds (noon, pitch 35, coverage 0.65), cloud pixels: mean 164.7 -> 176.9, darkest 5 % 109.1 -> 116.0,
darkest quarter 134.5 -> 141.6. Not darker.

| cost, two runs | frame without grass | with grass | grass |
|---|---|---|---|
| 0 | 3.345, 3.335 | 3.847, 3.839 | 0.502, 0.504 |
| 1 | 3.522, 3.524 | 4.026, 4.025 | 0.504, 0.500 |

**+0.18 ms** on this pose, partly the other clouds in view; none when off (the view march leaves the code out by a
specialization constant; as a runtime branch it cost 0.04 ms).

**Off by default:** it shows only from high up, costs more than the 0.15 ms set for all three, and changes the sky of every seed
picked so far.

`no-repeat-before-after.jpg`: from 70 km down, from 14 km with seed 542, golden with seed 496.
